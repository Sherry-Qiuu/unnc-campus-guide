using System;
using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Campus.Editor
{
    public static class CampusPhotoRefinement
    {
        public static void InspectMaterials()
        {
            EditorSceneManager.OpenScene("Assets/Campus/Scenes/CampusWalk.unity");
            var lines = new System.Collections.Generic.List<string>();
            foreach (Transform node in Object.FindObjectsOfType<Transform>())
            {
                if (node.name != "Building_01") continue;
                foreach (MeshRenderer renderer in node.GetComponentsInChildren<MeshRenderer>())
                {
                    Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Material material = renderer.sharedMaterial;
                    lines.Add($"{renderer.name}: vertices={mesh.vertexCount} bounds={renderer.bounds} material={material.name} shader={material.shader.name}");
                    int horizontal = 0, vertical = 0;
                    Vector3[] vertices = mesh.vertices;
                    int[] indices = mesh.triangles;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        Vector3 normal = Vector3.Cross(vertices[indices[i + 1]] - vertices[indices[i]], vertices[indices[i + 2]] - vertices[indices[i]]).normalized;
                        if (Mathf.Abs(normal.y) > 0.9f) horizontal++; else vertical++;
                    }
                    lines.Add($"triangles={indices.Length / 3} horizontal={horizontal} vertical={vertical}");
                    Vector2[] uv = mesh.uv;
                    if (uv.Length > 0) lines.Add($"uv0={uv[0]} uvLast={uv[uv.Length - 1]}");
                    foreach (string property in material.GetTexturePropertyNames())
                    {
                        Texture texture = material.GetTexture(property);
                        if (texture) lines.Add($"  {property}: {texture.name} {texture.width}x{texture.height} wrap={texture.wrapMode} scale={material.GetTextureScale(property)} offset={material.GetTextureOffset(property)}");
                    }
                }
            }
            File.WriteAllLines("Evidence/photo-refinement/material-diagnostics.txt", lines);
            foreach (Transform node in Object.FindObjectsOfType<Transform>())
                if (node.name == "Building_01")
                    foreach (MeshRenderer renderer in node.GetComponentsInChildren<MeshRenderer>())
                        if (!renderer.sharedMaterial.GetTexture("baseColorTexture") && renderer.bounds.size.y > 10 && renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount > 500)
                            renderer.enabled = false;
            RenderSettings.fog = false;
            Capture("unity-trent-no-caps.png", new Vector3(265, 52, -350), new Vector3(152, 19, -259));
        }

        [Serializable] private class Metadata
        {
            public Vector3 sourceCenter;
            public Vector3 sourceAxis;
            public Vector3 sourceNormal;
        }

        public static void RebuildAndPreview()
        {
            CampusProjectBuilder.ConfigureAndCreate();
            CampusLighting.Bake();
            VerifyPassage();
            VerifyFacadeRanges();
            CaptureDetails();
            CampusProjectBuilder.BuildDesktop();
        }

        public static void VerifyPassage()
        {
            Metadata data = JsonUtility.FromJson<Metadata>(File.ReadAllText("Assets/Campus/Data/photo-refinement.json"));
            Vector3 center = ConvertSource(data.sourceCenter);
            Vector3 normal = ConvertSource(data.sourceNormal).normalized;
            Vector3 axis = ConvertSource(data.sourceAxis).normalized;
            Physics.SyncTransforms();
            Vector3 start = center + normal * 18 + Vector3.up * 1.8f;
            bool blocked = Physics.Raycast(start, -normal, 86, 1 << 9, QueryTriggerInteraction.Ignore);
            bool flank = Physics.Raycast(start + axis * 13, -normal, 86, 1 << 9, QueryTriggerInteraction.Ignore);
            string evidence = "{\"centralPassageClear\":" + (!blocked).ToString().ToLowerInvariant() +
                ",\"adjacentWallBlocks\":" + flank.ToString().ToLowerInvariant() + ",\"headsetTested\":false}";
            File.WriteAllText("Evidence/photo-refinement/unity-collision.json", evidence);
            if (blocked || !flank) throw new InvalidOperationException("Trent passage or adjacent wall collision failed.");
            Debug.Log("CAMPUS_PHOTO_COLLISION_PASS");
        }

        private static Vector3 ConvertSource(Vector3 point) => new Vector3(-point.x, point.y, point.z);

        public static void VerifyFacadeRanges()
        {
            int vertical = 0, horizontal = 0;
            foreach (Transform node in Object.FindObjectsOfType<Transform>())
            {
                if (node.name != "Building_01") continue;
                foreach (MeshRenderer renderer in node.GetComponentsInChildren<MeshRenderer>())
                {
                    Texture texture = renderer.sharedMaterial.GetTexture("baseColorTexture");
                    if (!texture || texture.width != 294 || texture.height != 307) continue;
                    Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Vector3[] vertices = mesh.vertices;
                    int[] indices = mesh.triangles;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        Vector3 normal = Vector3.Cross(vertices[indices[i + 1]] - vertices[indices[i]], vertices[indices[i + 2]] - vertices[indices[i]]).normalized;
                        if (Mathf.Abs(normal.y) > 0.9f) horizontal++; else vertical++;
                    }
                }
            }
            File.WriteAllText("Evidence/photo-refinement/material-validation.json",
                $"{{\"facadeVerticalTriangles\":{vertical},\"facadeHorizontalTriangles\":{horizontal},\"headsetTested\":false}}");
            if (vertical == 0 || horizontal != 0)
                throw new InvalidOperationException("The Trent facade still contains cap triangles.");
            Debug.Log("CAMPUS_FACADE_RANGES_PASS");
        }

        public static void CaptureDetails()
        {
            CampusProjectBuilder.CaptureOverview();
            RenderSettings.fog = false;
            foreach (LODGroup lod in Object.FindObjectsOfType<LODGroup>()) lod.ForceLOD(0);
            Capture("unity-trent-park.png", new Vector3(105, 7, -195), new Vector3(150, 13, -245));
            Capture("unity-ieb.png", new Vector3(290, 27, 240), new Vector3(186, 9, 177));
            EditorSceneManager.OpenScene("Assets/Campus/Scenes/CampusWalk.unity");
        }

        private static void Capture(string filename, Vector3 position, Vector3 targetPoint)
        {
            GameObject obj = new GameObject("Photo review camera");
            Camera camera = obj.AddComponent<Camera>();
            camera.transform.position = position;
            camera.transform.LookAt(targetPoint);
            camera.farClipPlane = 1400;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.65f, 0.75f, 0.81f);
            RenderTexture target = new RenderTexture(1440, 900, 24);
            target.Create();
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            Texture2D capture = new Texture2D(1440, 900, TextureFormat.RGB24, false);
            capture.ReadPixels(new Rect(0, 0, 1440, 900), 0, 0);
            capture.Apply();
            File.WriteAllBytes("Evidence/photo-refinement/" + filename, capture.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(capture);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(obj);
        }
    }
}
