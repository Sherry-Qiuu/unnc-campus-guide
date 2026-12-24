using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Campus
{
    public class CampusGuideSmokeTest : MonoBehaviour
    {
        [Serializable] private class Report
        {
            public bool passed;
            public bool headsetTested;
            public int runtimeErrors;
            public int simulatedPhysicalStrokes;
            public List<string> checks = new List<string>();
            public List<string> failures = new List<string>();
        }
        private readonly Report report = new Report();
        private CampusGuideStory story;
        private string directory;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-campusStorySmoke") < 0) return;
            GameObject obj = new GameObject("Campus guide acceptance check");
            DontDestroyOnLoad(obj); obj.AddComponent<CampusGuideSmokeTest>();
        }

        private void Awake() {Application.logMessageReceived += CountErrors;}
        private void CountErrors(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) report.runtimeErrors++;
        }

        private IEnumerator Start()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, "-evidence");
            directory = index >= 0 ? arguments[index + 1] : Application.dataPath;
            Directory.CreateDirectory(directory);
            IEnumerator flow = Flow();
            while (true)
            {
                object instruction;
                try {if (!flow.MoveNext()) break; instruction = flow.Current;}
                catch (Exception error) {report.failures.Add(error.Message); break;}
                yield return instruction;
            }
            report.passed = report.failures.Count == 0 && report.runtimeErrors == 0;
            File.WriteAllText(Path.Combine(directory, "story-smoke.json"), JsonUtility.ToJson(report, true));
            Debug.Log("CAMPUS_GUIDE_SMOKE_" + (report.passed ? "PASS" : "FAIL"));
            Application.Quit(report.passed ? 0 : 1);
        }

        private void Require(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            report.checks.Add(name);
        }

        private void Click(string label)
        {
            Button button = FindObjectsOfType<Button>().FirstOrDefault(item => item.gameObject.name == label && item.gameObject.activeInHierarchy);
            if (!button) throw new InvalidOperationException("Missing visible button: " + label);
            button.onClick.Invoke();
        }

        private IEnumerator Flow()
        {
            yield return new WaitForSeconds(2);
            story = FindObjectOfType<CampusGuideStory>();
            Require(story && story.View && story.IsOpen, "Guide opens in the prototype scene");
            Require(story.Progress.Stage == CampusGuideStage.Invitation, "Fresh save starts at the invitation");
            Require(!story.Progress.IdentifyStar() && !story.Progress.LinkTime("afternoon"), "Chapter gates reject out-of-order actions");
            Capture("01-invitation.png");
            story.ShowWelcome(); yield return null;
            foreach (string page in new[] {"letter", "front", "back"})
            {
                story.ReadWelcomePage(page); yield return null;
                Click("记录这一页"); yield return null;
            }
            Click("球场线索"); yield return null;
            Click("在指南中标记体育馆"); yield return null;
            Require(story.Progress.InvitationComplete, "Letter, both photo sides, and court clue are recorded");
            Click("前往体育馆"); yield return null;
            Click("记录：星号属于陈羽"); yield return null;
            Require(story.Progress.Stage == CampusGuideStage.Tutorial && story.AtCourt, "Star identity leads to the Sports Centre activity");
            Require(story.courtSign.canvas.transform.localPosition.z > 6.7f, "The activity board is behind the court, away from the shuttle path");
            Click("进入球场"); yield return new WaitForSeconds(0.4f);
            CampusBadminton game = story.badminton;
            game.RequestFeed();
            Require(game.Flying, "The partner feeds a real flying shuttle");
            Vector3 ball = game.ShuttlePosition;
            Require(!game.TryStroke(ball, ball, 0.02f), "A stationary racket does not automatically score");
            Require(!game.TryStroke(ball + Vector3.right * 8, ball + Vector3.right * 9, 0.02f), "A distant stroke cannot score");
            story.ShowJournal(); yield return null;
            Vector3 pausedPosition = game.ShuttlePosition;
            yield return new WaitForSeconds(0.25f);
            Require(Vector3.Distance(game.ShuttlePosition, pausedPosition) < 0.001f, "Opening the guide pauses shuttle flight");
            story.Close(); yield return new WaitForSeconds(0.15f);
            Capture("02-badminton.png");
            float deadline = Time.time + 30;
            while (story.Progress.Stage == CampusGuideStage.Tutorial && Time.time < deadline)
            {
                StrokeNearIncomingShuttle();
                if (!game.Flying) game.RequestFeed();
                yield return null;
            }
            Require(story.Progress.tutorialReturns == 3, "Three effective player returns complete the teaching checkpoint");
            CampusGuideProgress loaded = CampusGuideStore.Load(out _);
            Require(loaded.tutorialReturns == 3 && loaded.Stage == CampusGuideStage.Rally, "Teaching checkpoint survives save and reload");
            Click("开始搭档体验"); yield return new WaitForSeconds(0.4f);
            game.RequestFeed();
            deadline = Time.time + 6;
            while (game.Flying && Time.time < deadline) yield return null;
            Require(story.Progress.failedAttempts > 0 && story.Progress.tutorialReturns == 3 && story.Progress.currentRally == 0,
                "A missed return resets only the rally, not completed teaching");
            while (story.Progress.failedAttempts < 3)
            {
                yield return new WaitForSeconds(0.6f);
                game.RequestFeed(); deadline = Time.time + 6;
                while (game.Flying && Time.time < deadline) yield return null;
                if (Time.time >= deadline) throw new InvalidOperationException("Miss checkpoint did not return to the ready state.");
            }
            story.ShowCourt(); yield return null;
            Click("慢速：关 → 开启"); yield return null;
            Click("落点提示：开 → 关闭"); yield return null;
            Click("协助：关 → 开启"); yield return null;
            Require(story.Progress.slowMode && story.Progress.assistance && !story.Progress.landingHelp,
                "Slow mode, assistance, and landing cue controls are connected");
            Click("协助：开 → 关闭"); yield return null;
            Click("进入球场"); yield return new WaitForSeconds(0.4f);
            yield return new WaitForSeconds(0.6f);
            game.RequestFeed();
            deadline = Time.time + 30;
            while (!story.Progress.rallyComplete && Time.time < deadline)
            {
                StrokeNearIncomingShuttle();
                if (!game.Flying) game.RequestFeed();
                yield return null;
            }
            Require(story.Progress.rallyComplete && story.Progress.bestRally >= 6, "Player and partner complete six valid returns");
            Capture("03-training-record.png");
            Click("记录 E01"); yield return null;
            Click("早晨"); yield return null;
            Require(!story.Progress.ChapterComplete && story.Progress.rallyComplete && story.Progress.trainingRecordRead,
                "A wrong deduction preserves the activity result and evidence");
            Click("重新关联"); yield return null;
            Click("下午"); yield return null;
            Require(story.Progress.ChapterComplete && story.Destination == story.kitchenDock,
                "E00 and E01 update the guide and point to the Student Canteen");
            Capture("04-guide-complete.png");
            Click("再与阿岚打球"); yield return null;
            Click("自由练习"); yield return new WaitForSeconds(0.4f);
            game.RequestFeed(); deadline = Time.time + 10;
            while (game.PracticeReturns == 0 && Time.time < deadline)
            {
                StrokeNearIncomingShuttle(); yield return null;
            }
            Require(game.PracticeReturns > 0 && story.Progress.ChapterComplete, "Free practice preserves completed story progress");
            story.ShowJournal(); yield return null;
            Click("离开球场"); yield return null;
            Require(!game.IsPlaying && !story.MovementLocked && story.Progress.ChapterComplete, "Leaving the court restores campus roaming");
            loaded = CampusGuideStore.Load(out _);
            Require(loaded.ChapterComplete && loaded.trainingRecordRead && loaded.tutorialReturns == 3,
                "Completed evidence and chapter survive reload");
            string file = Path.Combine(CampusGuideStore.DirectoryPath, "guide.json");
            File.WriteAllText(file, "unreadable test data");
            loaded = CampusGuideStore.Load(out string recovery);
            Require(loaded.ChapterComplete && !string.IsNullOrEmpty(recovery), "A damaged primary save recovers from the previous checkpoint");
            CampusGuideStore.Save(story.Progress, out _);
            TestAssistance();
            TestChapterRules();
            IEnumerator chapters = ChaptersFlow();
            while (chapters.MoveNext()) yield return chapters.Current;
            Require(report.runtimeErrors == 0, "No runtime errors during the playable chapters");
        }

        private IEnumerator Press(params string[] labels)
        {
            foreach (string label in labels) {Click(label); yield return null;}
        }

        private IEnumerator ChaptersFlow()
        {
            CampusGuideChapters chapters = story.chapters;
            CampusGuideProgress p = story.Progress;
            Require(chapters && story.Destination == story.kitchenDock, "Q20 is wired to the Student Canteen");
            chapters.Travel(); yield return null;
            Require(chapters.AtKitchen, "Travelling places the player at the kitchen activity");
            IEnumerator step = Press("阅读配方卡", "记录 E02A", "去台面操作");
            while (step.MoveNext()) yield return step.Current;
            yield return new WaitForSeconds(0.2f);
            Capture("06-kitchen.png");
            Vector3 eye = story.player.view.transform.position;
            Vector3 tomato = chapters.ingredientProps[0].transform.position;
            Require(Physics.Raycast(eye, tomato - eye, out RaycastHit hit, 12, ~0, QueryTriggerInteraction.Collide) &&
                hit.collider.GetComponentInParent<CampusInteractable>() == chapters.ingredientProps[0], "The pointer ray reaches a kitchen prop from the activity position");
            foreach (int item in new[] {0, 3, 2}) Require(chapters.UseProp(chapters.ingredientProps[item]), "Ingredient prop " + item + " can be used");
            Require(p.HasIngredient(0) && p.HasIngredient(3), "Used ingredients go into the pot");
            chapters.UseProp(chapters.stationProps[2]);
            Require(p.cookStep == 0, "Using the stove before washing keeps the current step");
            for (int station = 0; station < 4; station++) chapters.UseProp(chapters.stationProps[station]);
            yield return null;
            step = Press("试吃", "回到台面");
            while (step.MoveNext()) yield return step.Current;
            Require(!p.recipeRestored && p.ingredients == 0 && p.recipeNotesRead, "A chili dish gets recipe feedback and the ingredients return to the counter");
            foreach (int item in new[] {0, 1, 2, 5}) chapters.UseProp(chapters.ingredientProps[item]);
            for (int station = 0; station < 4; station++) chapters.UseProp(chapters.stationProps[station]);
            yield return null;
            step = Press("试吃", "记录 E02B 并翻看卡背", "记录 E02C", "标记为待确认推测");
            while (step.MoveNext()) yield return step.Current;
            Require(p.KitchenComplete && p.eggAdded && p.Stage == CampusGuideStage.Classroom && story.Destination == chapters.classroomDock,
                "Q20 is completed with counter props and points to the classroom");
            Require(CampusGuideStore.Load(out _).KitchenComplete, "Kitchen chapter survives reload");

            Click("前往新教学楼"); yield return null;
            Require(chapters.AtClassroom, "Classroom destination is reachable");
            step = Press("查看作者名单", "记录 E03A", "对照两张地图", "记录 E03B 与 E03C", "开始举手");
            while (step.MoveNext()) yield return step.Current;
            Require(chapters.HandTimerActive && !story.IsOpen && chapters.handRingMarker.gameObject.activeSelf, "The hand-raise ring runs above the board with the page closed");
            yield return new WaitForSecondsRealtime(0.4f);
            Capture("07-classroom.png");
            float deadline = Time.unscaledTime + 4;
            while (!p.handRaised && Time.unscaledTime < deadline)
            {
                story.Interact(); yield return new WaitForSecondsRealtime(0.2f);
            }
            Require(p.handRaised && p.handMisses > 0, "Hand raise fails outside the zone and succeeds inside it");
            step = Press("其中一人一定说谎", "重新回答", "不同年份的导览图", "E00 旧合照", "提交依据");
            while (step.MoveNext()) yield return step.Current;
            Require(!p.mapQuestionSolved, "Wrong evidence does not solve the map question");
            step = Press("重新放入", "E00 旧合照", "E03B 旧地图", "E03C 现代地图", "提交依据");
            while (step.MoveNext()) yield return step.Current;
            Require(p.mapQuestionSolved && chapters.mapOverlay.activeInHierarchy, "The correct answer projects the overlaid maps on the board");
            step = Press("阅读许言的感想", "记录感想", "继续", "为什么不直接告诉我地点？", "继续", "记录 E03D");
            while (step.MoveNext()) yield return step.Current;
            Require(p.ClassComplete && p.Stage == CampusGuideStage.Lab, "Q30 confirms authors, maps and Zhixia's account");

            Click("前往理工楼"); yield return null;
            story.Close();
            Require(chapters.UseProp(chapters.projectorSwitch) && p.projectorOn, "The light table switch turns on the projector");
            Require(!p.MoveLayer(1, 0.01f, 0, 0) && !p.MoveLayer(2, 0.01f, 0, 0), "Layers B and C wait for the earlier calibration");
            yield return new WaitForSeconds(0.2f);
            Capture("08-lab.png");
            for (int layer = 0; layer < 3; layer++)
            {
                CampusInteractable sheet = chapters.layerVisuals[layer].GetComponent<CampusInteractable>();
                Require(sheet && sheet.Available && sheet.draggable, "Layer " + "ABC"[layer] + " can be dragged");
                // Drag halfway and let go: it must stay unaligned.
                sheet.onDrag(new Vector2(-p.layerX[layer] * 0.5f, -p.layerZ[layer] * 0.5f), -p.layerAngle[layer] * 0.5f);
                sheet.onRelease();
                Require(!p.layersAligned[layer], "A half-aligned layer " + "ABC"[layer] + " does not snap");
                for (int move = 0; move < 6; move++)
                {
                    sheet.onDrag(new Vector2(-p.layerX[layer] * 0.6f, -p.layerZ[layer] * 0.6f), -p.layerAngle[layer] * 0.6f);
                    yield return null;
                }
                sheet.onRelease(); yield return null;
                Require(p.layersAligned[layer], "Layer " + "ABC"[layer] + " snaps when released close to the base plate");
            }
            step = Press("记录 E04", "记录路线缺口");
            while (step.MoveNext()) yield return step.Current;
            Require(p.LabComplete && p.Stage == CampusGuideStage.Shop, "Q40 records E04 and the modern route gap");

            Click("前往商业街"); yield return null;
            step = Press("查看旧预订单", "记录 E05A", "询问现在怎么走", "记录 E05B", "接受新清单", "去货架挑选");
            while (step.MoveNext()) yield return step.Current;
            yield return new WaitForSeconds(0.2f);
            Capture("09-shop.png");
            chapters.UseProp(chapters.shopProps[1]); chapters.UseProp(chapters.shopProps[1]);
            chapters.UseProp(chapters.registerProp); yield return null;
            Require(!p.purchaseComplete && p.BasketTotal == 4 && story.IsOpen, "An incomplete basket gets checkout feedback without charging");
            story.Close();
            foreach (int item in new[] {0, 3, 4, 5, 6}) chapters.UseProp(chapters.shopProps[item]);
            Require(p.BasketTotal == 27 && chapters.basketProp.transform.childCount >= 7, "Shelf items appear in the basket");
            chapters.UseProp(chapters.basketProp);
            chapters.UseProp(chapters.registerProp); yield return null;
            Click("邀请阿岚"); yield return null;
            Require(p.ShopComplete && p.BasketTotal == 23 && p.alanInvited, "Q50 accepts a valid 23-coin basket bought from the shelves");

            Click("打开推理页"); yield return null;
            step = Press("范围在哪里？", "校园中心绿地", "重新回答", "临水活动范围", "E04 叠图", "提交依据",
                "具体哪一处？", "候选 B TRENT 临湖区域", "E00 旧合照", "提交依据",
                "今天怎样抵达？", "公园一侧推荐公共步道", "E03C 现代地图", "E05B 通路说明", "提交依据", "去现场找机位");
            while (step.MoveNext()) yield return step.Current;
            Require(p.ReasoningComplete && chapters.AtFinale, "Q60 reasoning accepts E04, E00, E03C and E05B");
            Require(chapters.oldPhoto && chapters.oldPhoto.width > 0, "The old photo is a rendered image from the photo view");
            step = Press("站到 B1", "举起相机比对");
            while (step.MoveNext()) yield return step.Current;
            Require(chapters.CameraMode, "Raising the camera overlays the old photo");
            story.Interact(); yield return null;
            Require(!p.cameraConfirmed, "The camera does not confirm from B1");
            float photoYaw = Quaternion.LookRotation(chapters.photoForward).eulerAngles.y;
            story.player.MoveTo(chapters.standpoints[1].position, photoYaw + 70); yield return null;
            chapters.EnterCameraMode(); yield return null;
            story.Interact(); yield return null;
            Require(!p.cameraConfirmed, "Standing at B2 but facing away does not confirm the camera");
            story.Close();
            story.player.MoveTo(chapters.standpoints[1].position, photoYaw); yield return null;
            chapters.EnterCameraMode(); yield return new WaitForSeconds(0.2f);
            Capture("10-camera-at-B2.png");
            story.Interact(); yield return null;
            Require(p.cameraConfirmed, "Standing at B2 and facing the photo direction confirms the camera");
            step = Press("继续", "继续");
            while (step.MoveNext()) yield return step.Current;
            story.Close();
            for (int item = 0; item < 5; item++) chapters.UseProp(chapters.partyProps[item]);
            yield return null;
            Require(p.prepared == CampusGuideProgress.AllPrepared && chapters.partyItems.All(item => item.activeSelf), "Party supplies are placed on the table from the props");
            step = Press("听留言", "下一段", "跳过留言", "先拍吧，面要凉了。", "去拍照", "我在镜头后", "确认倒数");
            while (step.MoveNext()) yield return step.Current;
            Require(chapters.NewPhoto && File.Exists(Path.Combine(CampusGuideStore.DirectoryPath, "photos", "new-photo.png")), "The timer camera renders and saves a new photo beside the save");
            File.WriteAllBytes(Path.Combine(directory, "11-new-photo.png"), chapters.NewPhoto.EncodeToPNG());
            step = Press("重拍", "只拍桌面", "确认倒数", "用这张", "最后一站，也是第一站", "不写留言", "一个新同学", "装订这一页");
            while (step.MoveNext()) yield return step.Current;
            Require(p.bound && p.Stage == CampusGuideStage.FreeCampus && p.photoFraming == 2 && p.messageChoice == -1,
                "The guide is bound without typing text and opens free campus");
            Capture("05-guide-bound.png");
            Click("继续逛校园"); yield return null;
            CampusGuideProgress loaded = CampusGuideStore.Load(out _);
            Require(loaded.bound && loaded.LaterChaptersValid() && loaded.ChapterComplete, "Completed guide survives reload");
        }

        private void TestChapterRules()
        {
            int[] teaOnly = {3, 0, 0, 1, 1, 1, 0};
            int[] overBudget = {1, 0, 2, 1, 1, 1, 1};
            int[] noTea = {0, 3, 0, 1, 1, 1, 0};
            Require(CampusGuideProgress.CheckBasket(teaOnly).Length == 0 && CampusGuideProgress.CheckBasket(overBudget).Length > 0 &&
                CampusGuideProgress.CheckBasket(noTea).Length > 0, "Shop rules accept 27-coin tea basket and reject over-budget or no-tea baskets");
            Require(CampusGuideProgress.HandTiming(1.6f) == 2 && CampusGuideProgress.HandTiming(1.0f) == 1 && CampusGuideProgress.HandTiming(0.2f) == 0,
                "Hand-raise timing has a wide and a precise zone");
            var fresh = new CampusGuideProgress();
            Require(!fresh.ReadRecipeNotes() && !fresh.TurnOnProjector() && !fresh.AcceptList() && !fresh.CompareCamera(1, 0f, 0f) && !fresh.Bind(0, -1, 1),
                "Later chapter actions are rejected before their unlock");
            var ahead = new CampusGuideProgress {recipeRestored = true};
            Require(!ahead.LaterChaptersValid(), "Saves ahead of their evidence are rejected");
        }

        private void StrokeNearIncomingShuttle()
        {
            CampusBadminton game = story.badminton;
            if (!game.WaitingForPlayer || game.court.InverseTransformPoint(game.ShuttlePosition).z > -4.15f) return;
            Vector3 ball = game.ShuttlePosition;
            if (game.TryStroke(ball - game.court.right * 0.25f, ball + game.court.right * 0.25f, 1 / 60f))
                report.simulatedPhysicalStrokes++;
        }

        private void TestAssistance()
        {
            CampusGuideProgress progress = new CampusGuideProgress
            {
                letterRead = true, photoFrontRead = true, photoBackRead = true, courtMarked = true,
                starIdentified = true, tutorialReturns = 3, assistance = true
            };
            progress.RegisterReturn(true); progress.RegisterReturn(false); progress.Miss();
            Require(progress.assistedContacts == 2 && progress.currentRally == 0, "Assistance keeps accumulated returns after a miss");
            for (int i = 0; i < 4; i++) progress.RegisterReturn(i % 2 == 0);
            Require(progress.rallyComplete && progress.bestRally < 6, "Assistance completes the goal without requiring six consecutive returns");
        }

        private void Capture(string name)
        {
            Camera camera = story.player.view;
            List<Canvas> overlays = FindObjectsOfType<Canvas>().Where(item => item.renderMode == RenderMode.ScreenSpaceOverlay).ToList();
            RenderTexture target = new RenderTexture(1440, 900, 24); target.Create();
            camera.targetTexture = target;
            foreach (Canvas canvas in overlays)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 0.5f;
            }
            Canvas.ForceUpdateCanvases();
            var request = new UniversalRenderPipeline.SingleCameraRequest {destination = target};
            if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
            else camera.Render();
            RenderTexture.active = target;
            Texture2D capture = new Texture2D(1440, 900, TextureFormat.RGB24, false);
            capture.ReadPixels(new Rect(0, 0, 1440, 900), 0, 0); capture.Apply();
            File.WriteAllBytes(Path.Combine(directory, name), capture.EncodeToPNG());
            RenderTexture.active = null; camera.targetTexture = null;
            foreach (Canvas canvas in overlays) {canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;}
            Destroy(capture); Destroy(target);
        }
    }
}
