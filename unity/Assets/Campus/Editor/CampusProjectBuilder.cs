using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Campus;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;
using Unity.XR.CoreUtils;
using Object = UnityEngine.Object;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

namespace Campus.Editor
{
    public static class CampusProjectBuilder
    {
        private const string Base = "Assets/Campus";
        private const string ScenePath = Base + "/Scenes/CampusWalk.unity";

        [Serializable] private class SourceGate { public float x; public float z; }
        [Serializable] private class SourceWorld
        {
            public float w; public float h;
            public CampusLandmark[] marks;
            public SourceGate[] gates;
        }
        [Serializable] private class ExportInfo { public SourceWorld world; public int meshes; public float triangles; }

        [MenuItem("Campus/1. Configure and create campus scene")]
        public static void ConfigureAndCreate()
        {
            Directory.CreateDirectory(Base + "/Scenes");
            Directory.CreateDirectory(Base + "/Generated");
            Directory.CreateDirectory(Base + "/Generated/Meshes");
            ConfigurePlayer();
            ConfigureXr();
            ConfigurePipeline();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureTextures();
            typeof(GLTFast.Materials.MaterialGenerator).GetField("s_DefaultMaterialGenerator", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, null);
            FieldInfo pipelineCache = typeof(GLTFast.RenderPipelineUtils).GetField("s_RenderPipeline", BindingFlags.NonPublic | BindingFlags.Static);
            pipelineCache?.SetValue(null, Enum.Parse(pipelineCache.FieldType, "Unknown"));
            AssetDatabase.ImportAsset(Base + "/Models/campus.glb", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(Base + "/Models/campus.glb");
            if (!asset) throw new InvalidOperationException("The campus GLB did not import.");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject campus = Object.Instantiate(asset);
            campus.name = "UNNC Campus - converted from Three.js";
            int before = campus.GetComponentsInChildren<Renderer>().Length;
            AssetDatabase.StartAssetEditing();
            try { MergeGroups(campus); }
            finally { AssetDatabase.StopAssetEditing(); }
            int after = campus.GetComponentsInChildren<Renderer>().Length;
            CampusWorldData world = CreateWorldData();
            AddGroundSkirt(campus, world);
            AddBridgeColliders(campus, world);
            AddLighting();
            BuildRig(world);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] {new EditorBuildSettingsScene(ScenePath, true)};
            AssetDatabase.SaveAssets();
            VerifyScene();
            Directory.CreateDirectory("Evidence");
            File.WriteAllText("Evidence/migration-summary.json", JsonUtility.ToJson(new MigrationSummary
            {
                sourceRenderers = before, optimizedRenderers = after,
                landmarkCount = world.landmarks.Length,
                headsetTested = false, scene = ScenePath
            }, true));
            Debug.Log($"CAMPUS_READY sourceRenderers={before} optimizedRenderers={after} landmarks={world.landmarks.Length}");
        }

        [Serializable] private class MigrationSummary
        {
            public int sourceRenderers; public int optimizedRenderers; public int landmarkCount;
            public bool headsetTested; public string scene;
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Campus Prototype";
            PlayerSettings.productName = "UNNC Campus Walk";
            PlayerSettings.bundleVersion = "0.2.0";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "edu.unnc.campusguide");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.bundleVersionCode = 2;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] {GraphicsDeviceType.Vulkan});
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            SerializedObject settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            SerializedProperty input = settings.FindProperty("activeInputHandler");
            if (input != null) input.intValue = 1;
            settings.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
            QualitySettings.pixelLightCount = 1;
            QualitySettings.globalTextureMipmapLimit = 0;
            SerializedObject tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            layers.GetArrayElementAtIndex(8).stringValue = "CampusGround";
            layers.GetArrayElementAtIndex(9).stringValue = "CampusObstacles";
            tags.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureXr()
        {
            const string configPath = Base + "/Generated/XRGeneralSettings.asset";
            XRGeneralSettingsPerBuildTarget container = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(configPath);
            if (!container)
            {
                container = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(container, configPath);
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, container, true);
            if (!container.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                container.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            XRGeneralSettings android = container.SettingsForBuildTarget(BuildTargetGroup.Android);
            android.InitManagerOnStart = true;
            if (!XRPackageMetadataStore.AssignLoader(android.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android))
                throw new InvalidOperationException("OpenXR loader assignment failed.");
            // Desktop preview deliberately does not initialize a headset runtime.
            if (!container.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone))
                container.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
            container.SettingsForBuildTarget(BuildTargetGroup.Standalone).InitManagerOnStart = false;
            Type packageType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings")).First(t => t != null);
            packageType.GetMethod("GetOrCreateInstance", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            OpenXRSettings xr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            xr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            xr.GetFeature<OculusTouchControllerProfile>().enabled = true;
            MetaQuestFeature quest = xr.GetFeature<MetaQuestFeature>();
            quest.enabled = true;
            SerializedObject feature = new SerializedObject(quest);
            SerializedProperty devices = feature.FindProperty("targetDevices");
            for (int i = 0; i < devices.arraySize; i++)
            {
                SerializedProperty item = devices.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("enabled").boolValue = item.FindPropertyRelative("manifestName").stringValue == "quest2";
            }
            feature.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(xr);
            EditorUtility.SetDirty(container);
        }

        private static void ConfigurePipeline()
        {
            string assetPath = Base + "/Generated/QuestPipeline.asset";
            UniversalRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (!pipeline)
            {
                UniversalRendererData renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                ResourceReloader.ReloadAllNullIn(renderer, "Packages/com.unity.render-pipelines.universal");
                AssetDatabase.CreateAsset(renderer, Base + "/Generated/QuestRenderer.asset");
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, assetPath);
            }
            pipeline.supportsHDR = false;
            UniversalRendererData existingRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Base + "/Generated/QuestRenderer.asset");
            ResourceReloader.ReloadAllNullIn(existingRenderer, "Packages/com.unity.render-pipelines.universal");
            EditorUtility.SetDirty(existingRenderer);
            pipeline.msaaSampleCount = 2;
            pipeline.renderScale = 1;
            pipeline.shadowDistance = 0;
            SerializedObject pipelineSettings = new SerializedObject(pipeline);
            pipelineSettings.FindProperty("m_MainLightShadowsSupported").boolValue = false;
            pipelineSettings.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
            pipelineSettings.FindProperty("m_AdditionalLightsRenderingMode").intValue = 0;
            pipelineSettings.ApplyModifiedPropertiesWithoutUndo();
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            EditorUtility.SetDirty(pipeline);
        }

        private static void ConfigureTextures()
        {
            TextureImporter water = (TextureImporter)AssetImporter.GetAtPath(Base + "/Textures/water-mask.png");
            water.isReadable = true;
            water.sRGBTexture = false;
            water.textureCompression = TextureImporterCompression.Uncompressed;
            water.mipmapEnabled = false;
            water.SaveAndReimport();
        }

        private static CampusWorldData CreateWorldData()
        {
            ExportInfo info = JsonUtility.FromJson<ExportInfo>(File.ReadAllText(Base + "/Data/export-info.json"));
            string assetPath = Base + "/Generated/WorldData.asset";
            CampusWorldData world = AssetDatabase.LoadAssetAtPath<CampusWorldData>(assetPath);
            if (!world) {world = ScriptableObject.CreateInstance<CampusWorldData>(); AssetDatabase.CreateAsset(world, assetPath);}
            world.width = info.world.w;
            world.depth = info.world.h;
            world.landmarks = info.world.marks;
            // The legacy HTML spawn intersects the water mask. Use the dry Gate 1 approach from the map.
            world.spawn = new Vector3(280, 0.12f, -270);
            world.map = AssetDatabase.LoadAssetAtPath<Texture2D>(Base + "/Textures/campus-map.jpg");
            world.waterMask = AssetDatabase.LoadAssetAtPath<Texture2D>(Base + "/Textures/water-mask.png");
            BridgeList bridgeData = JsonUtility.FromJson<BridgeList>(File.ReadAllText(Base + "/Data/bridges.json"));
            world.bridges = bridgeData.bridges;
            EditorUtility.SetDirty(world);
            return world;
        }

        [Serializable] private class BridgeList {public CampusPolygon[] bridges;}

        private static void MergeGroups(GameObject campus)
        {
            Transform[] groups = campus.GetComponentsInChildren<Transform>()
                .Where(t => !t.GetComponent<MeshFilter>() && (t.name.StartsWith("Building_") || t.name.StartsWith("Vegetation_") || t.name.StartsWith("Props_"))).ToArray();
            int assetIndex = 0;
            foreach (Transform group in groups)
            {
                Dictionary<Material, List<CombineInstance>> batches = new Dictionary<Material, List<CombineInstance>>();
                MeshRenderer[] renderers = group.GetComponentsInChildren<MeshRenderer>();
                Bounds bounds = new Bounds(group.position, Vector3.zero);
                bool first = true;
                foreach (MeshRenderer renderer in renderers)
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                    if (first) {bounds = renderer.bounds; first = false;} else bounds.Encapsulate(renderer.bounds);
                    for (int i = 0; i < renderer.sharedMaterials.Length; i++)
                    {
                        Material material = renderer.sharedMaterials[i];
                        if (!material || i >= filter.sharedMesh.subMeshCount) continue;
                        material.enableInstancing = true;
                        if (!batches.ContainsKey(material)) batches.Add(material, new List<CombineInstance>());
                        batches[material].Add(new CombineInstance {mesh = filter.sharedMesh, subMeshIndex = i,
                            transform = group.worldToLocalMatrix * renderer.localToWorldMatrix});
                    }
                }
                List<GameObject> old = new List<GameObject>();
                foreach (Transform child in group) old.Add(child.gameObject);
                foreach (var batch in batches)
                {
                    Mesh combined = new Mesh {indexFormat = IndexFormat.UInt32, name = group.name + " merged"};
                    combined.CombineMeshes(batch.Value.ToArray(), true, true, false);
                    combined.RecalculateBounds();
                    string path = Base + "/Generated/Meshes/mesh_" + assetIndex++ + ".asset";
                    AssetDatabase.DeleteAsset(path);
                    AssetDatabase.CreateAsset(combined, path);
                    GameObject node = new GameObject("Material batch");
                    node.transform.SetParent(group, false);
                    node.AddComponent<MeshFilter>().sharedMesh = combined;
                    MeshRenderer mr = node.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = batch.Key;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    if (group.name.StartsWith("Building_"))
                    {
                        node.layer = 9;
                        node.AddComponent<MeshCollider>().sharedMesh = combined;
                    }
                }
                foreach (GameObject item in old) Object.DestroyImmediate(item);
                CampusVisibility visibility = group.gameObject.AddComponent<CampusVisibility>();
                visibility.bounds = bounds;
                visibility.maximumDistance = group.name.StartsWith("Vegetation_") ? 105 : 260;
                if (group.name.StartsWith("Building_") && group.name != "Building_01" && group.name != "Building_30")
                    AddBuildingLod(group, bounds);
            }
            foreach (MeshFilter filter in campus.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.name == "Terrain")
                {
                    filter.gameObject.layer = 8;
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                }
                else if (filter.name == "Water") filter.gameObject.layer = 4;
            }
        }

        private static void AddBuildingLod(Transform group, Bounds bounds)
        {
            Renderer[] detailed = group.GetComponentsInChildren<Renderer>();
            GameObject proxy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(proxy.GetComponent<Collider>());
            proxy.name = "Far distance massing only";
            proxy.transform.SetParent(group, false);
            proxy.transform.position = bounds.center;
            proxy.transform.localScale = bounds.size;
            string path = Base + "/Generated/FarBuilding.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) {color = new Color(0.66f, 0.65f, 0.60f)};
                AssetDatabase.CreateAsset(mat, path);
            }
            Renderer renderer = proxy.GetComponent<Renderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            LODGroup lod = group.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] {new LOD(0.15f, detailed), new LOD(0.01f, new[] {renderer})});
            lod.RecalculateBounds();
        }

        private static void AddGroundSkirt(GameObject campus, CampusWorldData world)
        {
            // The original ground crop excludes small portions of the eastern dormitory footprints.
            // Keep source coordinates and add a neutral base beneath the imported campus extent.
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (Renderer renderer in campus.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) {color = new Color(0.32f, 0.39f, 0.23f)};
            AssetDatabase.CreateAsset(mat, AssetDatabase.GenerateUniqueAssetPath(Base + "/Generated/BaseGround.mat"));
            float x0 = Mathf.Min(bounds.min.x - 10, -world.width / 2);
            float x1 = Mathf.Max(bounds.max.x + 10, world.width / 2);
            float z0 = Mathf.Min(bounds.min.z - 10, -world.depth / 2);
            float z1 = Mathf.Max(bounds.max.z + 10, world.depth / 2);
            AddBaseStrip(campus.transform, mat, x0, -world.width / 2, z0, z1);
            AddBaseStrip(campus.transform, mat, world.width / 2, x1, z0, z1);
            AddBaseStrip(campus.transform, mat, -world.width / 2, world.width / 2, z0, -world.depth / 2);
            AddBaseStrip(campus.transform, mat, -world.width / 2, world.width / 2, world.depth / 2, z1);
        }

        private static void AddBaseStrip(Transform parent, Material material, float x0, float x1, float z0, float z1)
        {
            if (x1 - x0 < 0.01f || z1 - z0 < 0.01f) return;
            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = "Extended terrain border";
            strip.transform.SetParent(parent, false);
            strip.transform.position = new Vector3((x0 + x1) / 2, -0.15f, (z0 + z1) / 2);
            strip.transform.localScale = new Vector3(x1 - x0, 0.3f, z1 - z0);
            strip.layer = 8;
            strip.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void AddBridgeColliders(GameObject campus, CampusWorldData world)
        {
            foreach (CampusPolygon bridge in world.bridges)
            {
                Vector3[] vertices = bridge.points.Select(p => new Vector3(p.x, 0.1f, p.y)).ToArray();
                List<int> triangles = new List<int>();
                for (int i = 1; i < vertices.Length - 1; i++)
                {
                    triangles.Add(0);
                    bool upward = Vector3.Cross(vertices[i] - vertices[0], vertices[i + 1] - vertices[0]).y > 0;
                    triangles.Add(upward ? i : i + 1);
                    triangles.Add(upward ? i + 1 : i);
                }
                Mesh mesh = new Mesh {vertices = vertices, triangles = triangles.ToArray()};
                mesh.RecalculateNormals();
                AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath(Base + "/Generated/Meshes/bridge.asset"));
                GameObject obj = new GameObject("Bridge walkable surface");
                obj.transform.SetParent(campus.transform, false);
                obj.layer = 8;
                obj.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        private static void AddLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.67f, 0.72f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.65f, 0.75f, 0.81f);
            RenderSettings.fogStartDistance = 170;
            RenderSettings.fogEndDistance = 290;
            GameObject light = new GameObject("Daylight");
            Light sun = light.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.9f;
            sun.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(48, -35, 0);
            RenderSettings.sun = sun;
        }

        private static void BuildRig(CampusWorldData world)
        {
            GameObject manager = new GameObject("XR Interaction Manager");
            manager.AddComponent<XRInteractionManager>();
            GameObject events = new GameObject("Event System");
            events.AddComponent<EventSystem>();
            events.AddComponent<XRUIInputModule>();
            GameObject root = new GameObject("Campus XR Origin");
            XROrigin origin = root.AddComponent<XROrigin>();
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            CharacterController body = root.AddComponent<CharacterController>();
            body.radius = 0.22f;
            body.height = 1.7f;
            body.center = new Vector3(0, 0.9f, 0);
            body.stepOffset = 0.25f;
            GameObject offset = new GameObject("Camera Offset");
            offset.transform.SetParent(root.transform, false);
            origin.CameraFloorOffsetObject = offset;
            GameObject head = new GameObject("Main Camera");
            head.tag = "MainCamera";
            head.transform.SetParent(offset.transform, false);
            Camera view = head.AddComponent<Camera>();
            view.nearClipPlane = 0.06f;
            view.farClipPlane = 310;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.65f, 0.75f, 0.81f);
            head.AddComponent<AudioListener>();
            origin.Camera = view;
            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(Base + "/Input/XRI Default Input Actions.inputactions");
            TrackedPoseDriver pose = head.AddComponent<TrackedPoseDriver>();
            pose.positionInput = Action(actions, "XRI Head/Position");
            pose.rotationInput = Action(actions, "XRI Head/Rotation");
            pose.trackingStateInput = Action(actions, "XRI Head/Tracking State");
            pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            pose.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            InputActionManager input = root.AddComponent<InputActionManager>();
            input.actionAssets = new List<InputActionAsset> {actions};
            Transform left = BuildHand(offset.transform, actions, "Left");
            Transform right = BuildHand(offset.transform, actions, "Right");
            right.gameObject.AddComponent<XRRayInteractor>().enableUIInteraction = true;
            CampusPlayer player = root.AddComponent<CampusPlayer>();
            player.world = world;
            player.origin = origin;
            player.view = view;
            player.leftHand = left;
            player.rightHand = right;
            player.inputActions = actions;
            player.groundMask = 1 << 8;
            CampusMenu menu = root.AddComponent<CampusMenu>();
            menu.player = player;
            menu.world = world;
            menu.font = AssetDatabase.LoadAssetAtPath<Font>(Base + "/Fonts/CampusSans.ttf");
            if (!menu.font) menu.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            player.menu = menu;
            PatchPlayerMaterials(player);
#if UNITY_EDITOR
            GameObject simulatorAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Base + "/Input/Simulator/XR Device Simulator.prefab");
            if (simulatorAsset)
            {
                GameObject simulator = Object.Instantiate(simulatorAsset);
                simulator.name = "Editor XR Device Simulator - F2";
                simulator.tag = "EditorOnly";
                simulator.SetActive(false);
                player.editorSimulator = simulator;
            }
#endif
            root.transform.position = world.spawn;
            root.transform.rotation = Quaternion.Euler(0, 90, 0);
        }

        private static Transform BuildHand(Transform parent, InputActionAsset actions, string side)
        {
            GameObject hand = new GameObject(side + " Controller");
            hand.transform.SetParent(parent, false);
            ActionBasedController controller = hand.AddComponent<ActionBasedController>();
            string prefix = "XRI " + side + "Hand/";
            controller.positionAction = Action(actions, prefix + "Position");
            controller.rotationAction = Action(actions, prefix + "Rotation");
            controller.trackingStateAction = Action(actions, prefix + "Tracking State");
            controller.selectAction = Action(actions, "XRI " + side + "Hand Interaction/Select");
            controller.activateAction = Action(actions, "XRI " + side + "Hand Interaction/Activate");
            controller.uiPressAction = Action(actions, "XRI " + side + "Hand Interaction/UI Press");
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.name = "Controller proxy";
            visual.transform.SetParent(hand.transform, false);
            visual.transform.localScale = new Vector3(0.045f, 0.07f, 0.045f);
            string materialPath = Base + "/Generated/Controller_" + side + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                    {color = side == "Left" ? new Color(0.2f, 0.65f, 0.6f) : new Color(0.9f, 0.55f, 0.25f)};
                AssetDatabase.CreateAsset(material, materialPath);
            }
            visual.GetComponent<Renderer>().sharedMaterial = material;
            return hand.transform;
        }

        private static InputActionProperty Action(InputActionAsset asset, string name)
        {
            InputAction action = asset.FindAction(name, true);
            string path = Base + "/Input/action_" + action.id.ToString("N") + ".asset";
            InputActionReference reference = AssetDatabase.LoadAssetAtPath<InputActionReference>(path);
            if (!reference)
            {
                reference = InputActionReference.Create(action);
                AssetDatabase.CreateAsset(reference, path);
            }
            return new InputActionProperty(reference);
        }

        [MenuItem("Campus/2. Verify scene")]
        public static void VerifyScene()
        {
            CampusPlayer player = Object.FindObjectOfType<CampusPlayer>();
            if (!player || !player.world || !player.view || !player.menu) throw new InvalidOperationException("Incomplete player rig.");
            if (player.world.landmarks.Length != 30) throw new InvalidOperationException("Expected 30 calibrated landmarks.");
            if (!player.world.IsDryOrBridge(player.world.spawn)) throw new InvalidOperationException("Spawn is in water.");
            Physics.SyncTransforms();
            if (!Physics.Raycast(player.world.spawn + Vector3.up * 5, Vector3.down, out RaycastHit hit, 12, 1 << 8))
                throw new InvalidOperationException("No ground collider beneath spawn.");
            if (!Object.FindObjectOfType<XRInteractionManager>()) throw new InvalidOperationException("No XR interaction manager.");
            Debug.Log("CAMPUS_VERIFY_PASS: source landmarks, ground collision, dry spawn, player rig.");
        }

        [MenuItem("Campus/3. Build Quest 2 APK")]
        public static void BuildAndroid()
        {
            AssetDatabase.SaveAssets();
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = Path.GetFullPath("_work/keys/campus-debug.keystore");
            PlayerSettings.Android.keystorePass = "android";
            PlayerSettings.Android.keyaliasName = "campusdebug";
            PlayerSettings.Android.keyaliasPass = "android";
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] {ScenePath}, target = BuildTarget.Android,
                locationPathName = "Builds/Android/UNNC-Campus-Quest2.apk", options = BuildOptions.None
            });
            File.WriteAllText("Evidence/android-build.txt", report.summary.result + "\n" + report.summary.totalSize);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Android build failed.");
            Debug.Log("CAMPUS_ANDROID_BUILD_SUCCEEDED");
        }

        [MenuItem("Campus/4. Build desktop preview")]
        public static void BuildDesktop()
        {
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] {ScenePath}, target = BuildTarget.StandaloneWindows64,
                locationPathName = "Builds/Desktop/UNNC-Campus-Preview.exe", options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Desktop preview build failed.");
            Debug.Log("CAMPUS_DESKTOP_BUILD_SUCCEEDED");
        }

        public static void FinalizeAndBuildDesktop()
        {
            ConfigureXr();
            ConfigurePipeline();
            EditorSceneManager.OpenScene(ScenePath);
            CampusWorldData world = CreateWorldData();
            CampusPlayer player = Object.FindObjectOfType<CampusPlayer>();
            player.transform.position = world.spawn;
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
            VerifyScene();
            AssetDatabase.SaveAssets();
            File.WriteAllText("Evidence/migration-summary.json", JsonUtility.ToJson(new MigrationSummary
            {
                sourceRenderers = 12293,
                optimizedRenderers = Object.FindObjectsOfType<MeshRenderer>().Length,
                landmarkCount = world.landmarks.Length,
                headsetTested = false,
                scene = ScenePath
            }, true));
            BuildDesktop();
        }

        public static void BakeAndBuildDesktop()
        {
            ConfigureXr();
            ConfigurePipeline();
            CampusLighting.Bake();
            PatchPlayerMaterials(Object.FindObjectOfType<CampusPlayer>());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            VerifyScene();
            BuildDesktop();
        }

        private static void PatchPlayerMaterials(CampusPlayer player)
        {
            XRInteractorLineVisual uiLine = player.rightHand.GetComponent<XRInteractorLineVisual>();
            if (!uiLine) uiLine = player.rightHand.gameObject.AddComponent<XRInteractorLineVisual>();
            uiLine.enabled = false;
            player.uiLine = uiLine;
            const string path = Base + "/Generated/TeleportMarker.mat";
            Material marker = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!marker)
            {
                marker = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(marker, path);
            }
            player.teleportMaterial = marker;
            foreach (Transform hand in new[] {player.leftHand, player.rightHand})
            {
                Renderer proxy = hand.GetComponentInChildren<Renderer>();
                Material material = AssetDatabase.LoadAssetAtPath<Material>(Base + "/Generated/ControllerProxy.mat");
                if (!material)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Lit")) {color = new Color(0.18f, 0.6f, 0.57f)};
                    AssetDatabase.CreateAsset(material, Base + "/Generated/ControllerProxy.mat");
                }
                if (proxy) proxy.sharedMaterial = material;
            }
            EditorUtility.SetDirty(player);
        }

        public static void CaptureOverview()
        {
            EditorSceneManager.OpenScene(ScenePath);
            RenderSettings.fog = false;
            foreach (LODGroup lod in Object.FindObjectsOfType<LODGroup>()) lod.ForceLOD(0);
            var details = new List<string>();
            foreach (MeshRenderer renderer in Object.FindObjectsOfType<MeshRenderer>())
                if (renderer.name.Contains("Batch") || renderer.name.Contains("Terrain"))
                    details.Add($"{renderer.name} bounds={renderer.bounds} enabled={renderer.enabled} active={renderer.gameObject.activeInHierarchy} shader={renderer.sharedMaterial?.shader?.name}");
            File.WriteAllLines("Evidence/render-diagnostics.txt", details);
            GameObject obj = new GameObject("Review camera");
            Camera camera = obj.AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 620, 500);
            camera.transform.LookAt(new Vector3(0, 0, -50));
            camera.farClipPlane = 1600;
            camera.backgroundColor = new Color(0.65f, 0.75f, 0.81f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            RenderTexture target = new RenderTexture(1600, 1000, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
            image.Apply();
            File.WriteAllBytes("Evidence/unity-campus-overview.png", image.EncodeToPNG());
            RenderTexture.active = null;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(obj);
            Debug.Log("CAMPUS_CAPTURE_READY");
        }

        public static void BuildDesktopAndCapture()
        {
            CaptureOverview();
            BuildDesktop();
        }
    }
}
