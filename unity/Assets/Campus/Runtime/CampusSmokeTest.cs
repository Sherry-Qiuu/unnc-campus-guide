using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Campus
{
    public class CampusSmokeTest : MonoBehaviour
    {
        [Serializable] private class Result
        {
            public bool playerFound;
            public bool mapOpened;
            public bool mapClosed;
            public bool menuOpened;
            public bool menuClosed;
            public bool spawnIsDry;
            public bool groundCollision;
            public bool buildingCollision;
            public int landmarks;
            public int totalRenderers;
            public int enabledRenderersInView;
            public string screenshot;
            public bool headsetTested;
            public int runtimeErrors;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-campusSmoke") >= 0)
            {
                GameObject check = new GameObject("Campus automated preview check");
                DontDestroyOnLoad(check);
                check.AddComponent<CampusSmokeTest>();
            }
        }

        private int runtimeErrors;

        private void Awake()
        {
            Application.logMessageReceived += CountErrors;
        }

        private void CountErrors(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) runtimeErrors++;
        }

        private IEnumerator Start()
        {
            yield return new WaitForSeconds(2);
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, "-evidence");
            string directory = index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : Application.dataPath;
            Directory.CreateDirectory(directory);
            CampusPlayer player = FindObjectOfType<CampusPlayer>();
            Result result = new Result {playerFound = player != null, headsetTested = false};
            if (!player) {File.WriteAllText(Path.Combine(directory, "desktop-smoke.json"), JsonUtility.ToJson(result, true)); Application.Quit(1); yield break;}
            result.landmarks = player.world.landmarks.Length;
            result.spawnIsDry = player.world.IsDryOrBridge(player.world.spawn);
            result.groundCollision = Physics.Raycast(player.world.spawn + Vector3.up * 2, Vector3.down, 5, 1 << 8);
            result.buildingCollision = FindObjectsOfType<MeshCollider>().Length > 30;
            player.menu.ToggleMap(); result.mapOpened = player.menu.IsOpen;
            player.menu.ToggleMap(); result.mapClosed = !player.menu.IsOpen;
            player.menu.ToggleMenu(); result.menuOpened = player.menu.IsOpen;
            player.menu.Close(); result.menuClosed = !player.menu.IsOpen;
            player.ResetSpawn();
            result.totalRenderers = FindObjectsOfType<MeshRenderer>().Length;
            // Capture the delivered runtime near the main landmark, not an editor-only scene view.
            CharacterController body = player.GetComponent<CharacterController>();
            body.enabled = false;
            player.enabled = false;
            player.view.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>().enabled = false;
            player.transform.position = new Vector3(265, 52, -350);
            player.transform.rotation = Quaternion.identity;
            player.view.transform.localPosition = Vector3.zero;
            player.view.transform.LookAt(new Vector3(152, 19, -259));
            RenderTexture target = new RenderTexture(1440, 900, 24);
            target.Create();
            player.view.targetTexture = target;
            yield return new WaitForSeconds(2);
            Debug.Log($"CAMPUS_REVIEW_CAMERA position={player.view.transform.position} forward={player.view.transform.forward}");
            Plane[] frustum = GeometryUtility.CalculateFrustumPlanes(player.view);
            foreach (MeshRenderer renderer in FindObjectsOfType<MeshRenderer>())
                if (renderer.enabled && GeometryUtility.TestPlanesAABB(frustum, renderer.bounds))
                    result.enabledRenderersInView++;
            result.screenshot = Path.Combine(directory, "desktop-runtime.png");
            var request = new UniversalRenderPipeline.SingleCameraRequest {destination = target};
            if (RenderPipeline.SupportsRenderRequest(player.view, request))
                RenderPipeline.SubmitRenderRequest(player.view, request);
            else
                player.view.Render();
            RenderTexture.active = target;
            Texture2D capture = new Texture2D(1440, 900, TextureFormat.RGB24, false);
            capture.ReadPixels(new Rect(0, 0, 1440, 900), 0, 0);
            capture.Apply();
            File.WriteAllBytes(result.screenshot, capture.EncodeToPNG());
            RenderTexture.active = null;
            player.view.targetTexture = null;
            Destroy(capture);
            Destroy(target);
            yield return new WaitForSeconds(2);
            result.runtimeErrors = runtimeErrors;
            File.WriteAllText(Path.Combine(directory, "desktop-smoke.json"), JsonUtility.ToJson(result, true));
            bool passed = result.mapOpened && result.mapClosed && result.menuOpened && result.menuClosed &&
                result.spawnIsDry && result.groundCollision && result.buildingCollision && result.landmarks == 30 && runtimeErrors == 0;
            Debug.Log("CAMPUS_RUNTIME_SMOKE_" + (passed ? "PASS" : "FAIL"));
            Application.Quit(passed ? 0 : 1);
        }
    }
}
