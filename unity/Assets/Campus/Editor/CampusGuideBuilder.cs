using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Campus.Editor
{
    public static partial class CampusGuideBuilder
    {
        public const string StoryScene = "Assets/Campus/Scenes/CampusStoryPrototype.unity";
        private const string Generated = "Assets/Campus/Generated/Guide";
        private static Font font;
        private static Vector4[] trees;
        private static CampusPolygon[] buildings;
        private static Bounds[] roofProjections;
        [Serializable] private class TreePlacement {public Vector4[] trees; public CampusPolygon[] buildings;}

        [MenuItem("Campus/Guide/Create playable prototype with Q20-Q60 greybox")]
        public static void CreatePrototype()
        {
            Directory.CreateDirectory(Generated);
            Directory.CreateDirectory("Evidence/first-loop");
            EditorSceneManager.OpenScene("Assets/Campus/Scenes/CampusWalk.unity");
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), StoryScene, true);
            EditorSceneManager.OpenScene(StoryScene);
            font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Campus/Fonts/CampusSans.ttf");
            TreePlacement placement = JsonUtility.FromJson<TreePlacement>(File.ReadAllText("Assets/Campus/Data/guide-placement.json"));
            if (placement == null || placement.trees == null || placement.buildings == null)
                throw new InvalidOperationException("Run Tools/prepare-guide-assets.py to prepare outdoor placement metadata.");
            trees = placement.trees; buildings = placement.buildings; claimed.Clear();
            roofProjections = Object.FindObjectsOfType<MeshCollider>().Where(item => item.gameObject.layer == 9).Select(item => item.bounds).ToArray();
            CampusPlayer player = Object.FindObjectOfType<CampusPlayer>();
            CampusGuideStory story = player.gameObject.AddComponent<CampusGuideStory>();
            player.guide = story; story.player = player; story.font = font;
            story.scriptAsset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Campus/Data/guide-story.json");
            Physics.SyncTransforms();
            Vector3 hub = FindArea(player.world, 15, new Vector3(3.5f, 2, 4));
            Vector3 sport = FindArea(player.world, 21, new Vector3(3.7f, 2, 7.8f));
            Vector3 kitchen = FindArea(player.world, 8, new Vector3(3.5f, 2, 4));
            GameObject welcome = new GameObject("Residential Hub E - temporary welcome activity");
            welcome.transform.position = hub;
            story.welcomeDock = Dock("Welcome reading position", hub + Vector3.back * 2.8f);
            story.kitchenDock = Dock("Kitchen chapter destination", kitchen + Vector3.back * 2.8f);
            BuildWelcome(welcome.transform);
            story.welcomeSign = Label(welcome.transform, "Welcome board", "未完成的校园指南", new Vector3(0, 2.0f, 0.3f), 3.0f);
            GameObject court = new GameObject("Sports Centre 21 - prototype welcome badminton court");
            court.transform.position = sport;
            BuildCourt(court.transform);
            story.courtDock = Dock("Player court position", sport + Vector3.back * 5.15f);
            story.courtSign = Label(court.transform, "Activity status", "球场上的第六拍", new Vector3(0, 3.5f, 6.9f), 5.2f);
            CampusBadminton activity = court.AddComponent<CampusBadminton>();
            activity.story = story; activity.court = court.transform; story.badminton = activity;
            activity.racket = BuildRacket("Player racket", court.transform, new Color(0.2f, 0.8f, 0.65f));
            activity.racket.gameObject.SetActive(false);
            activity.shuttle = BuildShuttle(court.transform);
            activity.shuttle.gameObject.SetActive(false);
            activity.partner = BuildPartner(court.transform, out Transform partnerRacket);
            activity.partnerRacket = partnerRacket;
            GameObject cue = Primitive("Suggested receiving position", PrimitiveType.Cylinder, court.transform,
                new Vector3(0.28f, 0.04f, -4.35f), new Vector3(0.4f, 0.01f, 0.4f), Material("Cue", new Color(0.95f, 0.77f, 0.28f)));
            activity.landingCue = cue.transform; cue.SetActive(false);
            ChapterPlacement chapterPlacement = BuildChapters(story, kitchen);
            ApplyVersion();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Verify();
            File.WriteAllText("Evidence/first-loop/chapters-placement.json", JsonUtility.ToJson(chapterPlacement, true));
            File.WriteAllText("Evidence/first-loop/placement.json", JsonUtility.ToJson(new Placement
            {
                welcome = hub, sports = sport, kitchen = kitchen,
                originalCampusScenePreserved = true, surveyedInterior = false, headsetTested = false
            }, true));
            Debug.Log("CAMPUS_GUIDE_SCENE_READY");
        }

        [Serializable] private class Placement
        {
            public Vector3 welcome; public Vector3 sports; public Vector3 kitchen;
            public bool originalCampusScenePreserved; public bool surveyedInterior; public bool headsetTested;
        }

        private static void ApplyVersion()
        {
            PlayerSettings.productName = "The Unfinished Campus Guide";
            PlayerSettings.bundleVersion = "0.4.0";
            PlayerSettings.Android.bundleVersionCode = 4;
            EditorBuildSettings.scenes = new[] {new EditorBuildSettingsScene(StoryScene, true)};
        }

        public static void Verify()
        {
            CampusGuideStory story = Object.FindObjectOfType<CampusGuideStory>();
            if (!story || !story.player || !story.scriptAsset || !story.badminton || !story.font)
                throw new InvalidOperationException("The guide prototype is incomplete.");
            CampusGuideChapters chapters = story.chapters;
            if (!chapters || !chapters.scriptAsset || chapters.standpoints.Any(item => !item))
                throw new InvalidOperationException("The Q20-Q60 greybox is incomplete.");
            JsonUtility.FromJson<CampusChapterScript>(chapters.scriptAsset.text);
            foreach (Transform dock in new[] {story.welcomeDock, story.courtDock, story.kitchenDock, chapters.classroomDock,
                chapters.labDock, chapters.shopDock, chapters.finaleDock}.Concat(chapters.standpoints))
            {
                if (!story.player.world.IsDryOrBridge(dock.position) ||
                    !Physics.Raycast(dock.position + Vector3.up * 3, Vector3.down, 6, 1 << 8))
                    throw new InvalidOperationException("Guide waypoint has no safe ground.");
            }
            if (!chapters.oldPhoto || !story.player.GetComponent<CampusInteractor>() || chapters.ingredientProps.Any(item => !item) ||
                chapters.stationProps.Any(item => !item) || chapters.shopProps.Any(item => !item) || chapters.layerVisuals.Any(item => !item) ||
                chapters.partyProps.Any(item => !item) || !chapters.newPhotoCamera || !chapters.blackboard)
                throw new InvalidOperationException("Chapter props or photos are missing.");
            foreach (string action in new[] {"XRI LeftHand Interaction/Select", "XRI LeftHand Interaction/Activate",
                "XRI RightHand Interaction/Select", "XRI RightHand Interaction/Activate"})
                story.player.inputActions.FindAction(action, true);
            Debug.Log("CAMPUS_GUIDE_VERIFY_PASS");
        }

        public static void CreateAndBuildDesktop()
        {
            CreatePrototype();
            // This is a separate scene, so its lightmaps must not overwrite the roaming scene.
            Lightmapping.Clear();
            if (!Lightmapping.Bake()) throw new InvalidOperationException("Guide scene lighting bake failed.");
            // Render the old photo again with baked lighting so it matches what the player sees.
            RenderFinalePhotos(Object.FindObjectOfType<CampusGuideChapters>());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            BuildDesktop();
        }

        [MenuItem("Campus/Guide/Build desktop prototype")]
        public static void BuildDesktop()
        {
            ApplyVersion();
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] {StoryScene}, target = BuildTarget.StandaloneWindows64,
                locationPathName = "Builds/StoryPrototype/Desktop/UNNC-Guide-Preview.exe", options = BuildOptions.Development
            });
            File.WriteAllText("Evidence/first-loop/desktop-build.txt", report.summary.result.ToString());
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Guide desktop build failed.");
            Debug.Log("CAMPUS_GUIDE_DESKTOP_SUCCEEDED");
        }

        public static void FinishBoardAndBuildDesktop()
        {
            EditorSceneManager.OpenScene(StoryScene);
            CampusGuideStory story = Object.FindObjectOfType<CampusGuideStory>();
            story.courtSign.canvas.transform.localPosition = new Vector3(0, 3.5f, 6.9f);
            Material notice = AssetDatabase.LoadAssetAtPath<Material>(Generated + "/Notice.mat");
            foreach (MeshRenderer renderer in story.badminton.court.GetComponentsInChildren<MeshRenderer>())
                if (renderer.sharedMaterial == notice)
                    renderer.transform.localPosition = new Vector3(0, 3.5f, 6.95f) - renderer.GetComponent<MeshFilter>().sharedMesh.bounds.center;
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Verify();
            BuildDesktop();
        }

        [MenuItem("Campus/Guide/Build Quest 2 prototype")]
        public static void BuildAndroid()
        {
            ApplyVersion();
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = Path.GetFullPath("_work/keys/campus-debug.keystore");
            PlayerSettings.Android.keystorePass = "android";
            PlayerSettings.Android.keyaliasName = "campusdebug";
            PlayerSettings.Android.keyaliasPass = "android";
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            AssetDatabase.SaveAssets();
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] {StoryScene}, target = BuildTarget.Android,
                locationPathName = "Builds/StoryPrototype/Android/UNNC-Guide-Quest2.apk", options = BuildOptions.None
            });
            File.WriteAllText("Evidence/first-loop/android-build.txt", report.summary.result + "\n" + report.summary.totalSize);
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Guide Quest build failed.");
            Debug.Log("CAMPUS_GUIDE_ANDROID_SUCCEEDED");
        }

        private static Vector3 FindArea(CampusWorldData world, int number, Vector3 halfSize) => FindArea(world, number, halfSize, null);

        /// <summary>Finds a clear, level, dry spot near a landmark. With a preference, the first clear spot that meets it wins.</summary>
        private static Vector3 FindArea(CampusWorldData world, int number, Vector3 halfSize, Func<Vector3, bool> prefer)
        {
            Vector3? fallback = null;
            CampusLandmark mark = world.landmarks.First(item => item.id == number);
            Vector3 landmark = new Vector3(-mark.x, 0, mark.z);
            foreach (float radius in new[] {22f, 32f, 44f, 58f, 74f, 94f, 118f})
                for (int angle = 0; angle < 360; angle += 15)
                {
                    float radians = angle * Mathf.Deg2Rad;
                    Vector3 candidate = landmark + new Vector3(Mathf.Sin(radians), 0, Mathf.Cos(radians)) * radius;
                    float min = float.PositiveInfinity, max = float.NegativeInfinity;
                    bool valid = true;
                    foreach (float x in new[] {-halfSize.x, 0, halfSize.x}) foreach (float z in new[] {-halfSize.z, 0, halfSize.z})
                    {
                        Vector3 sample = candidate + new Vector3(x, 0, z);
                        if (Mathf.Abs(sample.x) > world.width / 2 - 1 || Mathf.Abs(sample.z) > world.depth / 2 - 1)
                        {valid = false; break;}
                        if (buildings.Any(building => CampusWorldData.Contains(new Vector2(sample.x, sample.z), building.points)))
                        {valid = false; break;}
                        if (!world.IsDryOrBridge(sample) || !Physics.Raycast(sample + Vector3.up * 8, Vector3.down, out RaycastHit hit, 20, 1 << 8)) {valid = false; break;}
                        min = Mathf.Min(min, hit.point.y); max = Mathf.Max(max, hit.point.y);
                    }
                    if (!valid || max - min > 0.18f) continue;
                    if (roofProjections.Any(bounds => Mathf.Abs(bounds.center.x - candidate.x) < bounds.extents.x + halfSize.x + 0.5f &&
                        Mathf.Abs(bounds.center.z - candidate.z) < bounds.extents.z + halfSize.z + 0.5f)) continue;
                    if (trees.Any(tree => Mathf.Abs(tree.x - candidate.x) < halfSize.x + tree.w &&
                        Mathf.Abs(tree.z - candidate.z) < halfSize.z + tree.w)) continue;
                    candidate.y = max + 0.10f;
                    if (Physics.CheckBox(candidate + Vector3.up * halfSize.y, halfSize, Quaternion.identity, 1 << 9)) continue;
                    if (Taken(candidate, halfSize)) continue;
                    if (prefer == null || prefer(candidate)) {Claim(candidate, halfSize); return candidate;}
                    if (fallback == null) fallback = candidate;
                }
            if (fallback.HasValue)
            {
                Debug.LogWarning("Greybox area near building " + number + " does not meet its preference; using the nearest clear spot.");
                Claim(fallback.Value, halfSize); return fallback.Value;
            }
            throw new InvalidOperationException("No clear prototype activity space near building " + number);
        }

        private static readonly List<Bounds> claimed = new List<Bounds>();
        private static bool Taken(Vector3 point, Vector3 halfSize) => claimed.Any(item => item.Intersects(new Bounds(point, halfSize * 2)));
        private static void Claim(Vector3 point, Vector3 halfSize) => claimed.Add(new Bounds(point, halfSize * 2));

        private static Transform Dock(string name, Vector3 ground)
        {
            GameObject obj = new GameObject(name); obj.transform.position = ground;
            return obj.transform;
        }

        private static Material Material(string name, Color color)
        {
            string path = Generated + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color; material.enableInstancing = true;
            return material;
        }

        private static GameObject Primitive(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, bool collision = false)
        {
            GameObject obj = GameObject.CreatePrimitive(type); obj.name = name;
            obj.transform.SetParent(parent, false); obj.transform.localPosition = position; obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            obj.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            if (!collision) Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }

        private static Text Label(Transform parent, string name, string text, Vector3 position, float width)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            obj.transform.SetParent(parent, false); obj.transform.localPosition = position;
            obj.transform.localScale = Vector3.one * width / 900;
            obj.GetComponent<RectTransform>().sizeDelta = new Vector2(900, 260);
            obj.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            GameObject textObject = new GameObject("Caption", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(obj.transform, false);
            textObject.GetComponent<RectTransform>().sizeDelta = new Vector2(900, 260);
            Text label = textObject.GetComponent<Text>(); label.text = text; label.font = font; label.fontSize = 48;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 24; label.resizeTextMaxSize = 48;
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            label.color = new Color(0.95f, 0.96f, 0.86f);
            return label;
        }

        private static void BuildWelcome(Transform root)
        {
            Material wood = Material("WelcomeWood", new Color(0.36f, 0.22f, 0.12f));
            Material paper = Material("Paper", new Color(0.87f, 0.83f, 0.66f));
            Primitive("Shared reading table", PrimitiveType.Cube, root, new Vector3(0, 0.82f, 0), new Vector3(2.2f, 0.10f, 0.85f), wood);
            foreach (float x in new[] {-0.9f, 0.9f}) foreach (float z in new[] {-0.30f, 0.30f})
                Primitive("Table leg", PrimitiveType.Cube, root, new Vector3(x, 0.4f, z), new Vector3(0.08f, 0.8f, 0.08f), wood);
            Primitive("Guidebook", PrimitiveType.Cube, root, new Vector3(-0.25f, 0.90f, 0), new Vector3(0.32f, 0.045f, 0.42f), Material("GuideCover", new Color(0.18f, 0.43f, 0.39f)));
            Primitive("Letter", PrimitiveType.Cube, root, new Vector3(0.38f, 0.89f, 0), new Vector3(0.30f, 0.01f, 0.21f), paper);
            Primitive("Activity notice", PrimitiveType.Cube, root, new Vector3(0, 2, 0.35f), new Vector3(3.3f, 1.15f, 0.08f), Material("Notice", new Color(0.05f, 0.12f, 0.14f)));
            CombineVisuals(root, "Welcome");
        }

        private static void BuildCourt(Transform root)
        {
            Material white = Material("CourtWhite", new Color(0.94f, 0.94f, 0.84f));
            GameObject pad = Primitive("Temporary activity floor", PrimitiveType.Cube, root, new Vector3(0, -0.06f, 0),
                new Vector3(6.10f, 0.12f, 13.4f), Material("CourtGreen", new Color(0.12f, 0.34f, 0.29f)), true);
            pad.layer = 8;
            foreach (float x in new[] {-3.03f, -2.59f, 2.59f, 3.03f})
                Primitive("Court sideline", PrimitiveType.Cube, root, new Vector3(x, 0.005f, 0), new Vector3(0.04f, 0.01f, 13.4f), white);
            foreach (float z in new[] {-6.68f, -5.94f, -1.98f, 1.98f, 5.94f, 6.68f})
                Primitive("Court crossline", PrimitiveType.Cube, root, new Vector3(0, 0.006f, z), new Vector3(6.10f, 0.012f, 0.04f), white);
            foreach (float z in new[] {-4.32f, 4.32f})
                Primitive("Service centerline", PrimitiveType.Cube, root, new Vector3(0, 0.005f, z), new Vector3(0.04f, 0.01f, 4.7f), white);
            Material mesh = Material("Net", new Color(0.35f, 0.44f, 0.43f));
            for (float x = -3; x <= 3; x += 0.3f)
                Primitive("Net vertical", PrimitiveType.Cube, root, new Vector3(x, 1.2f, 0), new Vector3(0.01f, 0.68f, 0.01f), mesh);
            for (float y = 0.9f; y < 1.55f; y += 0.13f)
                Primitive("Net horizontal", PrimitiveType.Cube, root, new Vector3(0, y, 0), new Vector3(6.1f, 0.01f, 0.01f), mesh);
            Primitive("Net tape", PrimitiveType.Cube, root, new Vector3(0, 1.55f, 0), new Vector3(6.2f, 0.04f, 0.04f), white);
            foreach (float x in new[] {-3.10f, 3.10f})
                Primitive("Net post", PrimitiveType.Cylinder, root, new Vector3(x, 0.78f, 0), new Vector3(0.06f, 0.78f, 0.06f), white);
            Primitive("Activity status background", PrimitiveType.Cube, root, new Vector3(0, 3.5f, 6.95f), new Vector3(5.5f, 1.45f, 0.08f), Material("Notice", new Color(0.05f, 0.12f, 0.14f)));
            CombineVisuals(root, "Court");
        }

        private static Transform BuildRacket(string name, Transform parent, Color color)
        {
            GameObject obj = new GameObject(name); obj.transform.SetParent(parent, false);
            Material metal = Material(name.StartsWith("Player") ? "PlayerRacketFrame" : "ArlanRacketFrame", color);
            Primitive("Grip", PrimitiveType.Cube, obj.transform, new Vector3(0, 0, 0.075f), new Vector3(0.025f, 0.025f, 0.15f), Material("Grip", new Color(0.12f, 0.13f, 0.15f)));
            Primitive("Shaft", PrimitiveType.Cube, obj.transform, new Vector3(0, 0, 0.21f), new Vector3(0.01f, 0.01f, 0.15f), metal);
            Vector3 previous = new Vector3(0.11f, 0, 0.33f);
            for (int i = 1; i <= 24; i++)
            {
                float angle = i * Mathf.PI * 2 / 24;
                Vector3 next = new Vector3(Mathf.Cos(angle) * 0.11f, 0, 0.33f + Mathf.Sin(angle) * 0.14f);
                GameObject frame = Primitive("Racket rim", PrimitiveType.Cube, obj.transform, (previous + next) / 2,
                    new Vector3(0.009f, 0.009f, Vector3.Distance(previous, next)), metal);
                frame.transform.localRotation = Quaternion.LookRotation(next - previous);
                previous = next;
            }
            Material strings = Material("RacketStrings", new Color(0.87f, 0.90f, 0.85f));
            for (float value = -0.08f; value <= 0.08f; value += 0.04f)
            {
                float length = Mathf.Sqrt(1 - value * value / (0.11f * 0.11f)) * 0.27f;
                Primitive("Racket string", PrimitiveType.Cube, obj.transform, new Vector3(value, 0, 0.33f), new Vector3(0.002f, 0.002f, length), strings);
                Primitive("Racket cross string", PrimitiveType.Cube, obj.transform, new Vector3(0, 0, 0.33f + value), new Vector3(0.18f, 0.002f, 0.002f), strings);
            }
            CombineVisuals(obj.transform, name.Replace(" ", "_"));
            return obj.transform;
        }

        private static Transform BuildShuttle(Transform parent)
        {
            GameObject obj = new GameObject("Shuttlecock"); obj.transform.SetParent(parent, false);
            Material white = Material("ShuttleWhite", new Color(0.98f, 0.96f, 0.84f));
            Primitive("Cork", PrimitiveType.Sphere, obj.transform, Vector3.zero, Vector3.one * 0.045f, white);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 2 / 8;
                Primitive("Feather", PrimitiveType.Cube, obj.transform, new Vector3(Mathf.Cos(angle) * 0.025f, Mathf.Sin(angle) * 0.025f, -0.04f), new Vector3(0.012f, 0.012f, 0.065f), white);
            }
            CombineVisuals(obj.transform, "Shuttle");
            return obj.transform;
        }

        private static Transform BuildPartner(Transform parent, out Transform racket)
        {
            GameObject obj = new GameObject("Arlan - fictional welcome partner"); obj.transform.SetParent(parent, false); obj.transform.localPosition = new Vector3(0, 0, 4.3f);
            Material shirt = Material("ArlanShirt", new Color(0.24f, 0.55f, 0.72f));
            Primitive("Partner torso", PrimitiveType.Capsule, obj.transform, new Vector3(0, 0.95f, 0), new Vector3(0.35f, 0.43f, 0.28f), shirt);
            Primitive("Partner head", PrimitiveType.Sphere, obj.transform, new Vector3(0, 1.55f, 0), new Vector3(0.27f, 0.30f, 0.27f), Material("ArlanSkin", new Color(0.7f, 0.53f, 0.39f)));
            foreach (float x in new[] {-0.09f, 0.09f})
                Primitive("Partner leg", PrimitiveType.Cube, obj.transform, new Vector3(x, 0.35f, 0), new Vector3(0.10f, 0.65f, 0.13f), Material("ArlanTrousers", new Color(0.13f, 0.19f, 0.24f)));
            CombineVisuals(obj.transform, "ArlanBody");
            racket = BuildRacket("Arlan racket", obj.transform, new Color(0.82f, 0.53f, 0.25f));
            racket.localPosition = new Vector3(-0.25f, 1.2f, -0.25f);
            Label(obj.transform, "Partner name", "阿岚", new Vector3(0, 1.95f, 0), 1.2f);
            return obj.transform;
        }

        private static void CombineVisuals(Transform root, string prefix)
        {
            var batches = new Dictionary<Material, List<CombineInstance>>();
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>();
            foreach (MeshRenderer renderer in renderers)
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                Material material = renderer.sharedMaterial;
                if (!batches.ContainsKey(material)) batches.Add(material, new List<CombineInstance>());
                batches[material].Add(new CombineInstance {mesh = filter.sharedMesh,
                    transform = root.worldToLocalMatrix * renderer.localToWorldMatrix, subMeshIndex = 0});
            }
            int index = 0;
            foreach (var batch in batches)
            {
                Mesh mesh = new Mesh {indexFormat = IndexFormat.UInt32};
                mesh.CombineMeshes(batch.Value.ToArray(), true, true);
                string path = Generated + "/" + prefix + "_" + index++ + ".asset";
                AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
                GameObject obj = new GameObject(prefix + " visual batch"); obj.transform.SetParent(root, false);
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = obj.AddComponent<MeshRenderer>(); renderer.sharedMaterial = batch.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (MeshRenderer renderer in renderers)
            {
                if (!renderer.GetComponent<MeshFilter>()) continue;
                if (renderer.GetComponent<Collider>()) renderer.enabled = false;
                else Object.DestroyImmediate(renderer.gameObject);
            }
        }
    }
}
