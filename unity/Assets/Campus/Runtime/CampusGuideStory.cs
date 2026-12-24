using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Campus
{
    [Serializable]
    public class CampusGuideScript
    {
        public string letterTitle;
        public string letter;
        public string photoFront;
        public string photoBack;
        public string reply;
        public string star;
        public string training;
        public string kitchenLead;
    }

    public class CampusGuideStory : MonoBehaviour
    {
        public CampusPlayer player;
        public Font font;
        public TextAsset scriptAsset;
        public Transform welcomeDock;
        public Transform courtDock;
        public Transform kitchenDock;
        public UnityEngine.UI.Text welcomeSign;
        public UnityEngine.UI.Text courtSign;
        public CampusBadminton badminton;
        public CampusGuideChapters chapters;
        public CampusGuideProgress Progress { get; private set; }
        public CampusGuideView View { get; private set; }
        public bool IsOpen => View && View.IsOpen;
        public bool MovementLocked => badminton && badminton.IsPlaying;
        public Transform Destination => Progress == null || !Progress.InvitationComplete ? welcomeDock :
            Progress.ChapterComplete ? (chapters ? chapters.Destination : kitchenDock) : courtDock;
        public string DestinationName => Progress == null || !Progress.InvitationComplete ? "生活驿站 E · 迎新桌" :
            Progress.ChapterComplete ? (chapters ? chapters.DestinationName : "学生餐厅 · 8") : "体育馆 · 21";
        public bool AtWelcome => Near(welcomeDock);
        public bool AtCourt => Near(courtDock);
        private CampusGuideScript script;
        private InputAction interact;
        private string saveMessage;
        private string feedback;
        private float feedbackUntil;
        private float nextSignUpdate;
        private bool ready;

        private void Awake()
        {
            Progress = CampusGuideStore.Load(out saveMessage);
            script = JsonUtility.FromJson<CampusGuideScript>(scriptAsset.text);
            interact = new InputAction("Read campus guide", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
            interact.Enable();
        }

        private IEnumerator Start()
        {
            yield return null;
            View = gameObject.AddComponent<CampusGuideView>();
            View.story = this; View.font = font; View.Initialize();
            badminton.story = this;
            if (chapters) chapters.story = this;
            ready = true;
            Transform resume = !Progress.InvitationComplete ? welcomeDock : Progress.ChapterComplete && chapters && chapters.Destination ? chapters.Destination : courtDock;
            player.MoveTo(resume.position, resume.eulerAngles.y);
            ShowJournal();
        }

        private bool Near(Transform dock)
        {
            return dock && player && player.view && Vector3.Distance(player.view.transform.position, dock.position) < 6.0f;
        }

        private void Update()
        {
            if (!ready) return;
            if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
            {
                if (IsOpen) Close(); else ShowJournal();
            }
            bool read = interact.WasPressedThisFrame() || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame);
            CampusInteractor pointer = player.GetComponent<CampusInteractor>();
            if (read && !IsOpen && !player.menu.IsOpen && !badminton.IsPlaying && !(pointer && pointer.Dragging)) Interact();
            if (Time.unscaledTime < nextSignUpdate) return;
            nextSignUpdate = Time.unscaledTime + 0.15f;
            if (welcomeSign) welcomeSign.text = "生活驿站 E 附近 · 迎新桌\n交换书架：可自由取阅\n" + (AtWelcome ? "右手 A / 电脑 E：翻开指南" : "未完成的校园指南");
            if (courtSign) courtSign.text = "体育馆 · 21 · 迎新体验区\n" + GoalText() + "\n" +
                (Time.unscaledTime < feedbackUntil ? feedback : badminton.IsPlaying ? badminton.Status :
                AtCourt ? "右手 A / 电脑 E：与阿岚交流" : "球场上的第六拍");
        }

        public string GoalText()
        {
            switch (Progress.Stage)
            {
                case CampusGuideStage.Invitation: return "取阅邀请、查看照片两面、标记球场";
                case CampusGuideStage.Star: return "在体育馆的纪念墙确认星号的主人";
                case CampusGuideStage.Tutorial: return "击球教学 " + Progress.tutorialReturns + "/3";
                case CampusGuideStage.Rally: return Progress.assistance ? "协助：累计有效回球 " + Progress.assistedContacts + "/6" : "与阿岚连续配合 " + Progress.currentRally + "/6";
                case CampusGuideStage.Record: return "查看同日训练记录 E01";
                case CampusGuideStage.Deduction: return "结合 E00 与 E01，确认相聚的时间";
                default: return chapters ? chapters.GoalText() : "球场篇完成 · 下一站学生餐厅 8";
            }
        }

        public void Interact()
        {
            if (chapters && Progress.ChapterComplete && chapters.TryPriorityInteract(player.GetComponent<CampusInteractor>())) return;
            if (AtWelcome) ShowWelcome();
            else if (AtCourt)
            {
                if (!Progress.InvitationComplete)
                    View.Page("阿岚", "欢迎来体验。你手里的指南还没有读完，可以先回迎新桌看看邀请与照片。", ("查看指南", ShowJournal), ("先逛校园", Close));
                else if (!Progress.starIdentified)
                    View.Page("星号的主人", script.star, ("记录：星号属于陈羽", () => {Progress.IdentifyStar(); Save(); ShowCourt();}), ("稍后再来", Close));
                else if (Progress.rallyComplete && !Progress.trainingRecordRead) ShowTrainingRecord();
                else if (Progress.trainingRecordRead && !Progress.ChapterComplete) ShowDeduction();
                else ShowCourt();
            }
            else if (chapters && chapters.TryInteract()) return;
            else ShowJournal();
        }

        public void ShowJournal()
        {
            if (!ready) return;
            if (chapters) chapters.ExitCameraMode();
            string summary = "保管人：新同学\n\n" + GoalText() + "\n目的地：" + DestinationName;
            if (Progress.InvitationComplete) summary += "\n\n已记录：E00 旧合照、E00B 邀请信";
            if (Progress.trainingRecordRead) summary += "\n已记录：E01 同日训练记录";
            if (chapters && chapters.EvidenceSummary().Length > 0) summary += "\n" + chapters.EvidenceSummary();
            if (!string.IsNullOrEmpty(saveMessage)) summary += "\n\n" + saveMessage;
            View.Page("未完成的校园指南", summary,
                (MovementLocked ? "离开球场" : "前往当前目的地", () => {if (MovementLocked) {LeaveCourt(); Close();} else TravelCurrent();}), ("阅读与调查", InteractFromJournal),
                ("重读已得证据", ShowEvidence), ("先逛校园", Close));
        }

        private void InteractFromJournal()
        {
            if (AtWelcome || AtCourt || (chapters && chapters.AtAny)) Interact();
            else View.Page("沿着指南走一走", "先到" + DestinationName + "。已经得到的记录可以随时重读。", ("前往目的地", TravelCurrent), ("返回指南", ShowJournal));
        }

        public void ShowWelcome()
        {
            if (!AtWelcome) {ShowJournal(); return;}
            string text = "交换书架上有一本旧指南和一封信。它们允许自由取阅。\n\n" +
                (Progress.letterRead ? "✓ 已读邀请信" : "□ 阅读邀请信") + "\n" +
                (Progress.photoFrontRead ? "✓ 已查看照片正面" : "□ 查看照片正面") + "\n" +
                (Progress.photoBackRead ? "✓ 已查看照片背面" : "□ 查看照片背面") + "\n" +
                (Progress.courtMarked ? "✓ 已标记球场线索" : "□ 查看星号与体育区");
            View.Page("给下一位住户", text,
                ("邀请信", () => ReadWelcomePage("letter")), ("照片正面", () => ReadWelcomePage("front")),
                ("照片背面", () => ReadWelcomePage("back")), ("球场线索", MarkCourt),
                (Progress.InvitationComplete ? "查看下一步" : "返回指南", ShowJournal), ("先逛校园", Close));
        }

        public void ReadWelcomePage(string page)
        {
            if (!AtWelcome && !Known(page)) {ShowJournal(); return;}
            string heading = page == "letter" ? script.letterTitle : "旧合照 · E00";
            string text = page == "letter" ? script.letter : page == "front" ? script.photoFront : script.photoBack;
            Texture picture = page == "front" && chapters ? chapters.oldPhoto : null;
            View.PageWithPicture(heading, text, picture, ("记录这一页", () =>
            {
                if (page == "letter") Progress.letterRead = true;
                else if (page == "front") Progress.photoFrontRead = true;
                else Progress.photoBackRead = true;
                Save();
                if (AtWelcome) ShowWelcome(); else ShowEvidence();
            }), ("返回指南", ShowJournal));
        }

        private bool Known(string page) => page == "letter" ? Progress.letterRead : page == "front" ? Progress.photoFrontRead : Progress.photoBackRead;

        private void MarkCourt()
        {
            if (!AtWelcome || !Progress.letterRead || !Progress.photoFrontRead || !Progress.photoBackRead)
            {
                View.Page("星号旁的那一页", "先读完邀请，并查看旧合照的正反面，再确认去球场的理由。", ("回到迎新桌", ShowWelcome));
                return;
            }
            View.Page("球场篇 · 星号", "照片上的星号与球场篇的图案相同。校园总图把体育馆标为 21 号。\n\n先去那里看看星号是谁留下的。", ("在指南中标记体育馆", () =>
            {
                Progress.courtMarked = true; Save();
                View.Page("指南已打开", "你接受了续写邀请，记下旧合照与球场线索。\n\n可以从体育馆开始，也可以先逛校园。", ("给知夏留一句话", () => View.Page("书签上的留言", script.reply, ("前往体育馆", TravelCurrent), ("先逛校园", Close))),
                    ("前往体育馆", TravelCurrent), ("先逛校园", Close));
            }), ("返回", ShowWelcome));
        }

        public void ShowCourt()
        {
            if (!Progress.starIdentified) {Interact(); return;}
            if (Progress.rallyComplete && !Progress.ChapterComplete)
            {
                if (!Progress.trainingRecordRead) ShowTrainingRecord(); else ShowDeduction();
                return;
            }
            string text = Progress.ChapterComplete ? "阿岚：“欢迎回来。今天想再接几拍？”\n\n自由练习不会改变已经完成的故事与证据。" :
                "阿岚：“先学会轻轻回球，再试着把球接下去。”\n\n" + GoalText() +
                "\n\n右手挥拍。左手握持侧键拿起球，松开发球；也可按左手扳机，请阿岚发球。\n电脑：F 请阿岚发球，空格挥拍。";
            if (Progress.failedAttempts >= 3 && !Progress.slowMode) text += "\n\n可以开启慢速模式。";
            View.Page("球场上的第六拍", text,
                (Progress.ChapterComplete ? "自由练习" : "进入球场", StartCourt),
                (Progress.assistance ? "协助：开 → 关闭" : "协助：关 → 开启", () => {Progress.assistance = !Progress.assistance; Save(); ShowCourt();}),
                (Progress.failedAttempts >= 3 ? (Progress.slowMode ? "慢速：开 → 关闭" : "慢速：关 → 开启") : "查看操作", () =>
                {
                    if (Progress.failedAttempts >= 3) {Progress.slowMode = !Progress.slowMode; Save(); ShowCourt();}
                    else View.Page("轻轻挥拍", "右手的球拍会跟随控制器。球接近拍面时挥动手腕或前臂。左手可以托球发球。\n\n电脑预览用空格做一次挥拍，仍需把握来球时机。", ("返回球场页", ShowCourt));
                }), (Progress.landingHelp ? "落点提示：开 → 关闭" : "落点提示：关 → 开启", () => {Progress.landingHelp = !Progress.landingHelp; Save(); ShowCourt();}),
                ("返回指南", ShowJournal), ("先逛校园", Close));
        }

        private void StartCourt()
        {
            if (!Progress.InvitationComplete || !Progress.starIdentified) return;
            player.MoveTo(courtDock.position, courtDock.eulerAngles.y);
            Close(); badminton.Begin(Progress.ChapterComplete);
        }

        public bool RecordReturn(bool playerHit)
        {
            CampusGuideStage previous = Progress.Stage;
            bool changed = Progress.RegisterReturn(playerHit);
            if (changed) Save();
            if (previous == CampusGuideStage.Tutorial && Progress.Stage == CampusGuideStage.Rally)
            {
                badminton.End();
                View.Page("击球教学完成 · 3/3", "教学记录已保存。\n\n接下来和阿岚完成六次有效回球；你与阿岚的击球分别计数。中断只重置本次连击。协助模式改为累计六次。", ("开始搭档体验", StartCourt), ("调整协助设置", ShowCourt), ("先逛校园", Close));
            }
            else if (previous == CampusGuideStage.Rally && Progress.Stage == CampusGuideStage.Record)
            {
                badminton.End(); ShowTrainingRecord();
            }
            return changed;
        }

        public void RecordMiss()
        {
            Progress.Miss(); Save();
            Feedback(Progress.failedAttempts >= 3 ? "可打开指南，选择慢速或协助模式。" : "这次没接上。教学与调查记录仍在。", 4);
        }

        private void ShowTrainingRecord()
        {
            if (!Progress.rallyComplete) return;
            View.Page("一起翻开纪念册", script.training, ("记录 E01", () => {Progress.ReadTrainingRecord(); Save(); ShowDeduction();}), ("稍后再读", Close));
        }

        public void ShowDeduction()
        {
            if (!Progress.trainingRecordRead) return;
            View.Page("照片里的相聚发生在什么时候？", "E00 背面：“春日，下午。”\nE01 同日记录：“下午练完球，去老地方吃周禾的面。”\n\n选择两份记录共同支持的时间。", ("早晨", () => Answer("morning")), ("下午", () => Answer("afternoon")), ("午夜", () => Answer("midnight")));
        }

        public void Answer(string answer)
        {
            if (Progress.LinkTime(answer))
            {
                Save(); View.Page("指南更新 · 球场篇", script.kitchenLead, ("查看下一站地图", () => {Close(); player.menu.ToggleMap();}), ("再与阿岚打球", () => {player.MoveTo(courtDock.position, courtDock.eulerAngles.y); ShowCourt();}), ("自由逛校园", Close));
            }
            else View.Page("再看看两份记录", "它们都写到了下午。选错不会丢失证据，也不会重置已经完成的击球。", ("重新关联", ShowDeduction), ("返回指南", ShowJournal));
        }

        private void ShowEvidence()
        {
            string text = (Progress.letterRead ? "E00B · 知夏的续写邀请\n" : "") +
                (Progress.photoFrontRead || Progress.photoBackRead ? "E00 · 五人旧合照与背面约定\n" : "") +
                (Progress.trainingRecordRead ? "E01 · 陈羽的同日训练记录\n" : "") +
                (Progress.ChapterComplete ? "\n已关联：同一天下午的相聚\n下一站：学生餐厅 8，周禾的面。" : "\n没有获得的证据，需要到对应地点调查。");
            View.Page("指南中的证据", text,
                ("邀请信", () => {if (Progress.letterRead) ReadWelcomePage("letter"); else ShowJournal();}),
                ("照片正面", () => {if (Progress.photoFrontRead) ReadWelcomePage("front"); else ShowJournal();}),
                ("照片背面", () => {if (Progress.photoBackRead) ReadWelcomePage("back"); else ShowJournal();}),
                ("训练记录", () => {if (Progress.trainingRecordRead) View.Page("E01", script.training, ("返回证据", ShowEvidence)); else ShowJournal();}),
                ("返回指南", ShowJournal), chapters && Progress.ChapterComplete ? ("后续章节证据", (Action)chapters.ShowEvidence) : ("继续漫游", (Action)Close));
        }

        private void TravelCurrent()
        {
            if (Progress.ChapterComplete && chapters) {chapters.Travel(); return;}
            LeaveCourt();
            player.MoveTo(Destination.position, Destination.eulerAngles.y);
            Close();
            if (!Progress.ChapterComplete) Interact();
            else View.Page("下一站 · 学生餐厅 8", "你已完成本次原型的球场篇。厨房篇将在后续章节继续。\n\n现在可以自由逛校园，或回体育馆练习。", ("回到球场练习", () => {player.MoveTo(courtDock.position, courtDock.eulerAngles.y); ShowCourt();}), ("继续漫游", Close));
        }

        public void Feedback(string message, float duration = 2)
        {
            feedback = message; feedbackUntil = Time.unscaledTime + duration;
        }

        public void Close() {if (View) View.Close();}
        public void LeaveCourt()
        {
            if (badminton && badminton.IsPlaying) {badminton.End(); Progress.currentRally = 0; Save();}
        }

        public void Save()
        {
            if (Progress != null && !CampusGuideStore.Save(Progress, out string message)) saveMessage = message;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!ready || !paused) return;
            LeaveCourt(); Save();
        }
        private void OnApplicationQuit() {if (ready) Save();}
        private void OnDestroy() {interact?.Dispose();}
    }
}
