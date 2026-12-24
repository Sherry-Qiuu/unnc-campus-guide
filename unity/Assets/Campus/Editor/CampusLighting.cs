using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Campus.Editor
{
    public static class CampusLighting
    {
        [MenuItem("Campus/Bake lightweight static lighting")]
        public static void Bake()
        {
            EditorSceneManager.OpenScene("Assets/Campus/Scenes/CampusWalk.unity");
            LightingSettings settings = new LightingSettings
            {
                bakedGI = true,
                realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                lightmapResolution = 1f,
                lightmapMaxSize = 1024,
                lightmapPadding = 2,
                directSampleCount = 16,
                indirectSampleCount = 16,
                environmentSampleCount = 16,
                maxBounces = 1,
                mixedBakeMode = MixedLightingMode.Subtractive
            };
            const string path = "Assets/Campus/Generated/CampusLighting.lighting";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(settings, path);
            Lightmapping.lightingSettings = settings;
            Lightmapping.giWorkflowMode = Lightmapping.GIWorkflowMode.OnDemand;
            var contributors = Object.FindObjectsOfType<Transform>()
                .Where(t => t.name.StartsWith("Building_") && !t.GetComponent<MeshFilter>())
                .SelectMany(t => t.GetComponentsInChildren<MeshRenderer>()
                    .Where(r => r.name == "Material batch")
                    .OrderByDescending(r => r.GetComponent<MeshFilter>().sharedMesh.vertexCount).Take(2))
                .ToHashSet();
            int count = 0;
            foreach (MeshRenderer renderer in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (!renderer.GetComponentsInParent<Transform>().Any(t => t.name.StartsWith("Building_"))) continue;
                if (renderer.name != "Material batch") continue;
                if (!contributors.Contains(renderer))
                {
                    GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, 0);
                    renderer.receiveGI = ReceiveGI.LightProbes;
                    renderer.lightmapIndex = -1;
                    continue;
                }
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                if (!filter.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                    Unwrapping.GenerateSecondaryUVSet(filter.sharedMesh);
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.ContributeGI);
                renderer.receiveGI = ReceiveGI.Lightmaps;
                renderer.scaleInLightmap = 1f;
                EditorUtility.SetDirty(filter.sharedMesh);
                count++;
            }
            foreach (Light light in Object.FindObjectsOfType<Light>())
            {
                light.lightmapBakeType = LightmapBakeType.Mixed;
                light.shadows = LightShadows.Soft;
            }
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            bool success = Lightmapping.Bake();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            File.WriteAllText("Evidence/lighting-bake.txt", $"success={success}\nstaticRenderers={count}\nlightmaps={LightmapSettings.lightmaps.Length}\n");
            if (!success || LightmapSettings.lightmaps.Length == 0)
                throw new System.InvalidOperationException("Static lighting bake did not produce lightmaps.");
            Debug.Log($"CAMPUS_LIGHTING_BAKED renderers={count} maps={LightmapSettings.lightmaps.Length}");
        }
    }
}
