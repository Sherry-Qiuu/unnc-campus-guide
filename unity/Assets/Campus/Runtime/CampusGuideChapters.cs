using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Campus
{
    [Serializable]
    public class CampusChapterScript
    {
        public string kitchenIntro, recipeNotes, recipeSuccess, draftList, coAuthor, kitchenOutro;
        public string classIntro, authors, maps, handIntro, mapQuestion, mapWrongLie, mapWrongSchool, mapEvidence, mapCorrect,
            xuYanNote, truth1, truth2, truth3, truthWhy, classOutro;
        public string labIntro, layerA, layerB, layerC, overlay, modernGap, labOutro;
        public string shopIntro, oldOrder, route, newList, shopOutro;
        public string finaleIntro, q1, q2, q3, earlyVisit, standHint, standWrong, cameraOk, zhixiaArrive, prepIntro,
            voiceChen, voiceZhou, voiceXu, voiceLu, zhixiaFive, lineReply0, lineReply1, lineReply2, photoIntro, bindDone, ending, endingNoAlan;
        public string[] hintsKitchen, hintsClass, hintsLab, hintsShop, hintsFinale;
    }

    /// <summary>
    /// Q20-Q60. Each chapter is played with props in the scene (pointer + trigger in VR, mouse or E on desktop);
    /// the guide pages keep the story text, evidence and a menu fallback for assisted play.
    /// </summary>
    public class CampusGuideChapters : MonoBehaviour
    {
        public CampusGuideStory story;
        public TextAsset scriptAsset;
        public Transform classroomDock, labDock, shopDock, finaleDock, candidateADock, candidateCDock;
        public Transform[] standpoints = new Transform[3];
        public Text kitchenSign, classroomSign, labSign, shopSign, finaleSign;
        [Header("Kitchen")]
        public CampusInteractable recipeCard;
        public CampusInteractable[] ingredientProps = new CampusInteractable[6];
        public CampusInteractable[] stationProps = new CampusInteractable[4];
        public Transform pot;
        public Renderer stoveGlow;
        [Header("Classroom")]
        public CampusInteractable blackboard;
        public Transform handRingMarker;
        public Transform handRingCenter;
        public GameObject mapOverlay;
        [Header("Lab")]
        public CampusInteractable projectorSwitch;
        public Transform[] layerVisuals = new Transform[3];
        public GameObject projectorLight;
        [Header("Shop")]
        public CampusInteractable[] shopProps = new CampusInteractable[7];
        public CampusInteractable basketProp;
        public CampusInteractable registerProp;
        public CampusInteractable orderBook;
        [Header("Finale")]
        public Texture2D oldPhoto;
        public Vector3 photoPosition;
        public Vector3 photoForward = Vector3.forward;
        public float photoFieldOfView = 50;
        public bool photoViewVerified;
        public Transform newPhotoCamera;
        public CampusInteractable[] partyProps = new CampusInteractable[5];
        public GameObject[] partyItems = new GameObject[5];
        public GameObject zhixia, alanAtParty, playerStandIn;

        private CampusChapterScript script;
        private readonly HashSet<string> selected = new HashSet<string>();
        private readonly Stack<int> basketHistory = new Stack<int>();
        private readonly List<GameObject> basketCopies = new List<GameObject>();
        private readonly int[] hintLevels = new int[5];
        private Vector3[] ingredientHomes;
        private bool handTimerActive;
        private float handTimerStart;
        private string handFeedback;
        private string propFeedback;
        private float propFeedbackUntil;
        private float nextSignUpdate;
        private int pendingTitle, pendingMessage;
        private bool cameraMode;
        private GameObject overlayRoot;
        private Texture2D newPhoto;

        private CampusGuideProgress P => story.Progress;
        private CampusGuideView V => story.View;
        public bool CameraMode => cameraMode;
        public bool HandTimerActive => handTimerActive;
        public Texture2D NewPhoto => newPhoto;

        private void Awake() {script = JsonUtility.FromJson<CampusChapterScript>(scriptAsset.text);}

        private void Start()
        {
            ingredientHomes = ingredientProps.Select(item => item ? item.transform.localPosition : Vector3.zero).ToArray();
            WireProps();
        }

        private bool Near(Transform dock, float range = 6f) =>
            dock && story.player && story.player.view && Vector3.Distance(story.player.view.transform.position, dock.position) < range;
        public bool AtKitchen => Near(story.kitchenDock);
        public bool AtClassroom => Near(classroomDock, 8f);
        public bool AtLab => Near(labDock);
        public bool AtShop => Near(shopDock);
        public bool AtFinale => Near(finaleDock, 14f) || standpoints.Any(item => Near(item, 3f));

        public Transform Destination
        {
            get
            {
                switch (P.Stage)
                {
                    case CampusGuideStage.KitchenLead: return story.kitchenDock;
                    case CampusGuideStage.Classroom: return classroomDock;
                    case CampusGuideStage.Lab: return labDock;
                    case CampusGuideStage.Shop: return shopDock;
                    default: return finaleDock;
                }
            }
        }

        public string DestinationName
        {
            get
            {
                switch (P.Stage)
                {
                    case CampusGuideStage.KitchenLead: return "学生餐厅 · 8";
                    case CampusGuideStage.Classroom: return "新教学楼 DB · 24";
                    case CampusGuideStage.Lab: return "理工楼 PMB · 2";
                    case CampusGuideStage.Shop: return "商业街 · 校园便利店";
                    case CampusGuideStage.Finale: return P.ReasoningComplete ? "行政楼 TRENT 临湖区域" : "指南推理页 · 最后一站";
                    default: return "自由校园";
                }
            }
        }

        public string GoalText()
        {
            switch (P.Stage)
            {
                case CampusGuideStage.KitchenLead:
                    return !P.recipeNotesRead ? "在学生餐厅阅读周禾的配方卡" : !P.recipeRestored ? "在台面上复原番茄蔬菜面" :
                        !P.draftListRead ? "翻看配方卡背面" : "判断五种笔迹意味着什么";
                case CampusGuideStage.Classroom:
                    return !P.authorsConfirmed ? "在沈老师的课上确认作者表" : !P.mapsRead ? "看黑板上的新旧两张地图" :
                        !P.handRaised ? "举手回答地图问题" : !P.mapQuestionSolved ? "用证据解释路线为什么不同" :
                        !P.xuYanNoteRead ? "阅读许言的课程感想" : "联系知夏，问问聚会的结局";
                case CampusGuideStage.Lab:
                    return !P.projectorOn ? "打开灯箱上的投影开关" : !P.overlayRecorded ?
                        "在灯箱上对齐透明片 " + P.layersAligned.Count(item => item) + "/3" : "用现代地图对照旧路线";
                case CampusGuideStage.Shop:
                    return !P.orderRead ? "请方叔核对旧预订单" : !P.routeRead ? "问清楚现在怎么走" :
                        !P.listAccepted ? "接收知夏的新清单" : "从货架挑选 · 已花 " + P.BasketTotal + "/" + CampusGuideProgress.ShopBudget;
                case CampusGuideStage.Finale:
                    return !P.ReasoningComplete ? "回答最后一站的三个问题" : !P.cameraConfirmed ? "举起相机，找到旧照片的机位" :
                        P.prepared != CampusGuideProgress.AllPrepared ? "把物品摆上聚会桌" : !P.voicesHeard ? "听四位作者的留言" :
                        !P.photoChosen ? "拍下新的合照" : "完成最后一页并装订";
                default: return "指南已完成 · 自由逛校园";
            }
        }

        public string EvidenceSummary()
        {
            var lines = new List<string>();
            if (P.recipeNotesRead) lines.Add("E02A 五条配方批注");
            if (P.recipeRestored) lines.Add("E02B 复原的配方");
            if (P.draftListRead) lines.Add("E02C 毕业聚会草单");
            if (P.authorsConfirmed) lines.Add("E03A 作者名单");
            if (P.mapsRead) lines.Add("E03B 旧地图、E03C 现代地图");
            if (P.zhixiaExplained) lines.Add("E03D 知夏的说明与授权");
            if (P.overlayRecorded) lines.Add("E04 校准后的叠图");
            if (P.orderRead) lines.Add("E05A 旧预订单");
            if (P.routeRead) lines.Add("E05B 当前通路说明");
            if (P.listAccepted) lines.Add("E05C 新聚会清单");
            if (P.cameraConfirmed) lines.Add("E06 现场构图确认");
            return lines.Count == 0 ? "" : "已记录：" + string.Join("、", lines);
        }

        private void Save() => story.Save();
        private void Tell(string message, float seconds = 3f) {propFeedback = message; propFeedbackUntil = Time.unscaledTime + seconds;}

        // ---------- scene props ----------

        private void WireProps()
        {
            bool Kitchen() => P.Stage == CampusGuideStage.KitchenLead;
            bool Cooking() => Kitchen() && P.recipeNotesRead && !P.recipeRestored;
            Wire(recipeCard, () => Kitchen() || P.KitchenComplete, ShowKitchen);
            for (int i = 0; i < ingredientProps.Length; i++)
            {
                int index = i;
                Wire(ingredientProps[i], Cooking, () => UseIngredient(index));
            }
            for (int i = 0; i < stationProps.Length; i++)
            {
                int index = i;
                Wire(stationProps[i], Cooking, () => UseStation(index));
            }
            Wire(blackboard, () => P.Stage == CampusGuideStage.Classroom || P.ClassComplete, ShowClassroom);
            Wire(projectorSwitch, () => P.Stage == CampusGuideStage.Lab, () =>
            {
                if (!P.projectorOn) {P.TurnOnProjector(); Save(); Tell("低亮度投影已开启。按住透明片拖到底板上，转动对齐。");}
                else ShowLab();
            });
            for (int i = 0; i < layerVisuals.Length; i++)
            {
                if (!layerVisuals[i]) continue;
                int layer = i;
                CampusInteractable prop = layerVisuals[i].GetComponent<CampusInteractable>();
                if (!prop) continue;
                prop.available = () => P.Stage == CampusGuideStage.Lab && P.CanMoveLayer(layer);
                prop.draggable = true;
                prop.onUse = () => ShowLayer(layer);
                prop.onDrag = (shift, turn) => P.MoveLayer(layer, shift.x, shift.y, turn);
                prop.onRelease = () => ReleaseLayer(layer);
            }
            bool Shopping() => P.Stage == CampusGuideStage.Shop && P.listAccepted && !P.purchaseComplete;
            for (int i = 0; i < shopProps.Length; i++)
            {
                int index = i;
                Wire(shopProps[i], Shopping, () => AddToBasket(index));
            }
            Wire(basketProp, Shopping, () => {if (RemoveLastFromBasket()) Tell("放回了一件。");});
            Wire(registerProp, Shopping, Checkout);
            Wire(orderBook, () => P.Stage == CampusGuideStage.Shop || P.ShopComplete, ShowShop);
            for (int i = 0; i < partyProps.Length; i++)
            {
                int index = i;
                Wire(partyProps[i], () => P.Stage == CampusGuideStage.Finale && P.cameraConfirmed && P.ReasoningComplete && !P.photoTaken, () =>
                {
                    P.TogglePrepared(index); Save(); UpdateProps();
                    Tell(((P.prepared & (1 << index)) != 0 ? "已完成：" : "已撤下：") + CampusGuideProgress.PartyItems[index]);
                    if (P.prepared == CampusGuideProgress.AllPrepared) ShowPreparation();
                });
            }
        }

        private static void Wire(CampusInteractable prop, Func<bool> available, Action use)
        {
            if (!prop) return;
            prop.available = available; prop.onUse = use;
        }

        /// <summary>Uses a scene prop as the player would. Used by the acceptance test.</summary>
        public bool UseProp(CampusInteractable prop)
        {
            if (!prop || !prop.Available || prop.onUse == null) return false;
            prop.onUse(); return true;
        }

        /// <summary>Handles the interact key before location pages: camera shutter, hand raise, or the prop under the pointer.</summary>
        public bool TryPriorityInteract(CampusInteractor interactor)
        {
            if (cameraMode) {Shutter(); return true;}
            if (handTimerActive) {RaiseHandNow(); return true;}
            return interactor && interactor.UseHovered();
        }

        private void Update()
        {
            if (story == null || story.Progress == null) return;
            if (handTimerActive) UpdateHandTimer();
            if (cameraMode) UpdateCameraOverlay();
            if (Time.unscaledTime < nextSignUpdate) return;
            nextSignUpdate = Time.unscaledTime + 0.1f;
            CampusInteractor pointer = story.player.GetComponent<CampusInteractor>();
            string hover = pointer ? pointer.HoverText : "";
            string live = Time.unscaledTime < propFeedbackUntil ? propFeedback : hover.Length > 0 ? hover : null;
            SetSign(kitchenSign, "学生餐厅 · 8 · 开放周烹饪体验", P.Stage == CampusGuideStage.KitchenLead, P.KitchenComplete, AtKitchen,
                AtKitchen ? live ?? (P.recipeNotesRead && !P.recipeRestored ? CookStatus() : null) : null);
            SetSign(classroomSign, "新教学楼 DB · 24 · 校园观察课", P.Stage == CampusGuideStage.Classroom, P.ClassComplete, AtClassroom,
                handTimerActive ? HandRing() : AtClassroom ? live : null);
            SetSign(labSign, "理工楼 PMB · 2 · 实验室开放日", P.Stage == CampusGuideStage.Lab, P.LabComplete, AtLab, AtLab ? live ?? LayerStatus() : null);
            SetSign(shopSign, "商业街 · 校园便利店", P.Stage == CampusGuideStage.Shop, P.ShopComplete, AtShop,
                AtShop ? live ?? (P.listAccepted && !P.purchaseComplete ? BasketText() : null) : null);
            SetSign(finaleSign, "行政楼 TRENT · 临 Nottingham Lake", P.Stage == CampusGuideStage.Finale, P.FinaleComplete, AtFinale, AtFinale ? live : null);
            UpdateProps();
        }

        private void UpdateProps()
        {
            for (int i = 0; i < layerVisuals.Length; i++)
            {
                if (!layerVisuals[i]) continue;
                layerVisuals[i].localPosition = new Vector3(P.layerX[i], 0.9f + i * 0.012f, P.layerZ[i]);
                layerVisuals[i].localRotation = Quaternion.Euler(0, P.layerAngle[i], 0);
            }
            if (projectorLight) projectorLight.SetActive(P.projectorOn);
            for (int i = 0; i < ingredientProps.Length && ingredientHomes != null; i++)
            {
                if (!ingredientProps[i] || !pot) continue;
                bool inPot = i < 5 ? P.HasIngredient(i) : P.eggAdded;
                Vector3 potLocal = ingredientProps[i].transform.parent.InverseTransformPoint(pot.position) +
                    new Vector3((i % 3 - 1) * 0.07f, 0.06f + i * 0.01f, (i / 3 - 0.5f) * 0.07f);
                ingredientProps[i].transform.localPosition = inPot ? potLocal : ingredientHomes[i];
                ingredientProps[i].gameObject.SetActive(!P.recipeRestored || inPot);
            }
            if (stoveGlow) stoveGlow.enabled = P.cookStep >= 3 && !P.recipeRestored;
            if (mapOverlay) mapOverlay.SetActive(P.mapQuestionSolved);
            for (int i = 0; i < partyItems.Length; i++)
                if (partyItems[i]) partyItems[i].SetActive((P.prepared & (1 << i)) != 0 || P.bound);
            if (zhixia) zhixia.SetActive(P.cameraConfirmed);
            if (alanAtParty) alanAtParty.SetActive(P.cameraConfirmed && P.alanInvited);
        }

        private void SetSign(Text sign, string heading, bool current, bool done, bool near, string live = null)
        {
            if (!sign) return;
            sign.text = heading + "\n" + (live ?? (done ? "本章已完成" : current ? GoalText() : "活动筹备中")) +
                (near && live == null ? "\n右手 A / 电脑 E：调查" : "");
        }

        // ---------- routing ----------

        public bool TryInteract()
        {
            if (AtKitchen) {Gate(CampusGuideStage.KitchenLead, ShowKitchen); return true;}
            if (AtClassroom) {Gate(CampusGuideStage.Classroom, ShowClassroom); return true;}
            if (AtLab) {Gate(CampusGuideStage.Lab, ShowLab); return true;}
            if (AtShop) {Gate(CampusGuideStage.Shop, ShowShop); return true;}
            if (AtFinale) {ShowFinaleSite(); return true;}
            if (Near(candidateADock)) {Page("候选 A · 图书馆临河步道", "这里临 Nottingham River，近景的主体是图书馆（6），不是 TRENT。", ("返回指南", story.ShowJournal), ("继续漫游", story.Close)); return true;}
            if (Near(candidateCDock)) {Page("候选 C · PB 附近的公园（38）", "这里是校园中心的绿地，附近没有湖面或河面。", ("返回指南", story.ShowJournal), ("继续漫游", story.Close)); return true;}
            return false;
        }

        public bool AtAny => AtKitchen || AtClassroom || AtLab || AtShop || AtFinale || Near(candidateADock) || Near(candidateCDock);

        private void Gate(CampusGuideStage stage, Action show)
        {
            if (!P.ChapterComplete || P.Stage < stage)
                Page("活动筹备中", "这里的开放周活动还在准备。\n\n指南建议先去：" + (P.ChapterComplete ? DestinationName : story.DestinationName) + "。",
                    ("前往当前目的地", Travel), ("返回指南", story.ShowJournal), ("继续漫游", story.Close));
            else show();
        }

        public void Travel()
        {
            story.LeaveCourt(); ExitCameraMode(); propFeedbackUntil = 0;
            Transform target = P.Stage == CampusGuideStage.Finale && !P.ReasoningComplete ? null : Destination;
            if (target) story.player.MoveTo(target.position, target.eulerAngles.y);
            story.Close();
            switch (P.Stage)
            {
                case CampusGuideStage.KitchenLead: ShowKitchen(); break;
                case CampusGuideStage.Classroom: ShowClassroom(); break;
                case CampusGuideStage.Lab: ShowLab(); break;
                case CampusGuideStage.Shop: ShowShop(); break;
                case CampusGuideStage.Finale: if (P.ReasoningComplete) ShowFinaleSite(); else ShowReasoning(); break;
                default: ShowFreeCampus(); break;
            }
        }

        private void Page(string heading, string text, params (string, Action)[] actions) => V.Page(heading, text, actions);

        private void Hint(int chapter, string[] hints, Action back)
        {
            int level = Mathf.Min(hintLevels[chapter], hints.Length - 1);
            hintLevels[chapter] = Mathf.Min(level + 1, hints.Length - 1);
            P.hintsUsed++; Save();
            Page("提示 · " + (level + 1) + " 级", hints[level] + "\n\n使用提示不改变结局。", ("返回", back),
                (level + 1 < hints.Length ? "更明确的提示" : "再看一遍", () => Hint(chapter, hints, back)));
        }

        private void SelectEvidence(string heading, string prompt, string[] options, Action<string[]> submit, Action back)
        {
            string chosen = selected.Count == 0 ? "（尚未放入证据）" : string.Join("、", options.Where(item => selected.Contains(Id(item))));
            var actions = options.Select(item => (item, (Action)(() =>
            {
                if (!selected.Remove(Id(item))) selected.Add(Id(item));
                SelectEvidence(heading, prompt, options, submit, back);
            }))).ToList();
            actions.Add(("提交依据", () => submit(options.Select(Id).Where(selected.Contains).ToArray())));
            actions.Add(("返回", back));
            Page(heading, prompt + "\n\n已放入：" + chosen, actions.ToArray());
        }

        private static string Id(string option) => option.Split(' ')[0];

        // ---------- Q20 kitchen ----------

        private static readonly string[] PropNames = {"番茄", "绿叶菜", "面条", "辣椒", "糖", "鸡蛋"};
        private static readonly string[] StationNames = {"水槽", "砧板", "灶台", "汤碗"};

        private string CookStatus()
        {
            string[] status = {"把食材放进锅里，然后到水槽清洗", "食材已洗净，到砧板配料", "配料已备好，打开灶台加热", "汤底已热，蔬菜已软；用汤碗出锅"};
            string inPot = string.Join("、", PropNames.Where((name, index) => index < 5 ? P.HasIngredient(index) : P.eggAdded));
            return "锅里：" + (inPot.Length == 0 ? "空" : inPot) + "\n" + status[Mathf.Min(P.cookStep, 3)];
        }

        private void UseIngredient(int index)
        {
            if (index == 5) P.eggAdded = !P.eggAdded; else P.ToggleIngredient(index);
            Save();
            bool inPot = index == 5 ? P.eggAdded : P.HasIngredient(index);
            Tell((inPot ? "放进锅里：" : "拿出来：") + PropNames[index]);
        }

        private void UseStation(int station)
        {
            if (P.Cook(station))
            {
                Save();
                if (P.cookStep >= CampusGuideProgress.CookSteps.Length) ShowTaste();
                else Tell(StationNames[station] + "：" + CampusGuideProgress.CookSteps[station] + "完成。");
            }
            else Tell("这一步可以退回，我们从“" + CampusGuideProgress.CookSteps[Mathf.Min(P.cookStep, 3)] + "”重新来。看看" + StationNames[Mathf.Min(P.cookStep, 3)] + "。", 4);
        }

        public void ShowKitchen()
        {
            if (P.KitchenComplete) {Page("学生餐厅 · 厨房活动", "梅老师：“配方你已经学会了。聚会那天我按这版准备，用保温盒交给你。”\n\n厨房自由活动会在后续版本开放。", ("返回指南", story.ShowJournal), ("继续漫游", story.Close)); return;}
            if (!P.recipeNotesRead)
                Page("每个人都能吃的一锅面", script.kitchenIntro, ("阅读配方卡", () => Page("配方卡", script.recipeNotes,
                    ("记录 E02A", () => {P.ReadRecipeNotes(); Save(); ShowKitchen();}), ("返回", ShowKitchen))), ("返回指南", story.ShowJournal), ("先逛校园", story.Close));
            else if (!P.recipeRestored)
                Page("复原番茄蔬菜面", script.recipeNotes + "\n\n台面上：指向食材使用，放进锅里或拿出来；再依次使用水槽、砧板、灶台和汤碗。",
                    ("去台面操作", story.Close), ("用菜单操作（辅助）", ShowIngredients), ("提示", () => Hint(0, script.hintsKitchen, ShowKitchen)),
                    ("返回指南", story.ShowJournal));
            else if (!P.draftListRead)
                Page("复原成功", script.recipeSuccess, ("记录 E02B 并翻看卡背", () => Page("配方卡背面", script.draftList,
                    ("记录 E02C", () => {P.ReadDraftList(); Save(); ShowKitchen();}))), ("返回指南", story.ShowJournal));
            else
                Page("五种笔迹", script.coAuthor, ("标记为待确认推测", () =>
                {
                    P.MarkCoAuthors(); Save();
                    Page("指南更新 · 厨房篇", script.kitchenOutro, ("前往新教学楼", Travel), ("查看地图", () => {story.Close(); story.player.menu.ToggleMap();}), ("先逛校园", story.Close));
                }), ("返回指南", story.ShowJournal));
        }

        private void ShowIngredients()
        {
            string state = string.Join("　", CampusGuideProgress.Ingredients.Select((name, index) => (P.HasIngredient(index) ? "[√] " : "[ ] ") + name));
            var actions = CampusGuideProgress.Ingredients.Select((name, index) => (name, (Action)(() => {P.ToggleIngredient(index); Save(); ShowIngredients();}))).ToList();
            actions.Add(("下一步", () => Page("确认配料", "已选：" + state + "\n\n蛋可加可不加，不影响通关。", ("加一个蛋", () => {P.eggAdded = true; ShowSteps();}),
                ("不加蛋", () => {P.eggAdded = false; ShowSteps();}), ("返回调整", ShowIngredients))));
            Page("选择食材", "点一次放入，再点一次取出。\n\n" + state, actions.ToArray());
        }

        private void ShowSteps(string feedback = null)
        {
            Save();
            if (P.cookStep >= CampusGuideProgress.CookSteps.Length) {ShowTaste(); return;}
            var actions = CampusGuideProgress.CookSteps.Select((name, index) => (name, (Action)(() =>
            {
                if (P.Cook(index)) ShowSteps(); else ShowSteps("这一步可以退回，我们从“" + CampusGuideProgress.CookSteps[P.cookStep] + "”重新来。");
            }))).ToList();
            actions.Add(("重新选择食材", ShowIngredients));
            Page("烹饪 · " + P.cookStep + "/4", CookStatus() + (feedback == null ? "" : "\n\n" + feedback) +
                (P.assistance ? "\n\n协助：下一步是“" + CampusGuideProgress.CookSteps[P.cookStep] + "”。" : ""), actions.ToArray());
        }

        private void ShowTaste()
        {
            Page("出锅", "面已经盛进汤碗。尝一口吧。", ("试吃", () =>
            {
                string problem = P.Taste(); Save();
                if (problem == null) ShowKitchen();
                else Page("梅老师的反馈", problem + "\n\n活动食材已回到台面，不产生费用。", ("回到台面", story.Close), ("重新选择食材", ShowIngredients), ("再读批注", ShowKitchen));
            }));
        }

        // ---------- Q30 classroom ----------

        public void ShowClassroom()
        {
            if (P.ClassComplete) {Page("新教学楼 DB · 校园观察课", "沈老师：“欢迎回来。课堂推理题会在自由模式开放。”", ("返回指南", story.ShowJournal), ("继续漫游", story.Close)); return;}
            if (!P.authorsConfirmed)
                Page("先把手举起来", script.classIntro, ("查看作者名单", () => Page("作者名单与摄影批注", script.authors,
                    ("记录 E03A", () => {P.ConfirmAuthors(); Save(); ShowClassroom();}))), ("返回指南", story.ShowJournal), ("先逛校园", story.Close));
            else if (!P.mapsRead)
                Page("两张地图", "沈老师把两份导览图贴在黑板两侧：左边是旧学生导览图，右边是本次开放周地图。", ("对照两张地图", () => Page("新旧地图", script.maps,
                    ("记录 E03B 与 E03C", () => {P.ReadMaps(); Save(); ShowClassroom();}))), ("返回指南", story.ShowJournal));
            else if (!P.handRaised)
                Page("举手", script.handIntro + (handFeedback == null ? "" : "\n\n" + handFeedback), ("开始举手", StartHandTimer),
                    ("无计时举手", () => {P.untimedHand = true; P.RaiseHand(0); Save(); ShowMapQuestion();}), ("返回指南", story.ShowJournal));
            else if (!P.mapQuestionSolved) ShowMapQuestion();
            else if (!P.xuYanNoteRead)
                Page("课后", script.mapCorrect, ("阅读许言的感想", () => Page("许言", script.xuYanNote,
                    ("记录感想", () => {P.ReadXuYanNote(); Save(); ShowClassroom();}))));
            else ShowTruth();
        }

        private void StartHandTimer()
        {
            story.Close(); handTimerActive = true; handTimerStart = Time.unscaledTime; handFeedback = null;
        }

        private void UpdateHandTimer()
        {
            CampusPlayer player = story.player;
            float phase = Mathf.Repeat(Time.unscaledTime - handTimerStart, 3f);
            if (handRingMarker && handRingCenter)
            {
                float angle = phase / 3f * Mathf.PI * 2;
                handRingMarker.position = handRingCenter.TransformPoint(new Vector3(Mathf.Sin(angle) * 0.55f, Mathf.Cos(angle) * 0.55f, -0.05f));
                handRingMarker.gameObject.SetActive(true);
            }
            if (player.IsVr && player.rightHand && player.view && player.rightHand.position.y > player.view.transform.position.y + 0.08f)
                RaiseHandNow();
            else if (Time.unscaledTime - handTimerStart > 12f)
            {
                StopHandTimer(); handFeedback = "沈老师：“还有同学想补充吗？”随时可以再试，或改用无计时举手。";
                ShowClassroom();
            }
        }

        private void StopHandTimer()
        {
            handTimerActive = false;
            if (handRingMarker) handRingMarker.gameObject.SetActive(false);
        }

        private string HandRing() => "黑板上方的提示环在转。转到黄色区时举手：E / 右手 A，或把右手举过头顶。" + (handFeedback == null ? "" : "\n" + handFeedback);

        private void RaiseHandNow()
        {
            if (!handTimerActive) return;
            int timing = CampusGuideProgress.HandTiming(Time.unscaledTime - handTimerStart);
            if (P.RaiseHand(timing))
            {
                StopHandTimer(); handFeedback = null; Save();
                ShowMapQuestion();
            }
            else handFeedback = "还差一点。等提示环进入黄色区再举手。";
        }

        private void ShowMapQuestion()
        {
            Page("课堂题目", (P.untimedHand ? "" : "沈老师看到了你的手。\n\n") + script.mapQuestion,
                ("其中一人一定说谎", () => Page("沈老师", script.mapWrongLie, ("重新回答", ShowMapQuestion))),
                ("不同年份的导览图", () => {selected.Clear(); ShowMapEvidence();}),
                ("两人去的是不同学校", () => Page("沈老师", script.mapWrongSchool, ("重新回答", ShowMapQuestion))),
                ("提示", () => Hint(1, script.hintsClass, ShowMapQuestion)));
        }

        private void ShowMapEvidence()
        {
            SelectEvidence("放入证据", script.mapEvidence, new[] {"E00 旧合照", "E02C 聚会草单", "E03B 旧地图", "E03C 现代地图"}, evidence =>
            {
                if (P.SolveMapQuestion("years", evidence)) {Save(); UpdateProps(); ShowClassroom();}
                else Page("证据还不够准确", "需要能同时显示年份、推荐线标注和同一建筑编号的材料。", ("重新放入", ShowMapEvidence), ("提示", () => Hint(1, script.hintsClass, ShowMapEvidence)));
            }, ShowMapQuestion);
        }

        private void ShowTruth()
        {
            Page("和知夏的通话", script.truth1, ("继续", () => Page("和知夏的通话", script.truth2,
                ("那这一页应该由你们完成。", () => Page("知夏的说明", script.truth3, ("记录 E03D", FinishClass))),
                ("为什么不直接告诉我地点？", () => Page("知夏", script.truthWhy, ("继续", () => Page("知夏的说明", script.truth3, ("记录 E03D", FinishClass))))))));
        }

        private void FinishClass()
        {
            P.HearZhixia(); Save();
            Page("指南更新 · 课堂篇", script.classOutro, ("前往理工楼", Travel), ("查看地图", () => {story.Close(); story.player.menu.ToggleMap();}), ("先逛校园", story.Close));
        }

        // ---------- Q40 lab ----------

        private string LayerStatus()
        {
            if (!P.projectorOn || P.overlayRecorded) return null;
            return string.Join("\n", new[] {"A", "B", "C"}.Select((name, index) => name + " 层：" + (P.layersAligned[index] ? "已吸附" :
                !P.CanMoveLayer(index) ? "等待上一层" : "差 " + Mathf.RoundToInt(P.LayerDistance(index) * 100) + " 厘米，" + Mathf.RoundToInt(Mathf.Abs(P.layerAngle[index])) + "°")));
        }

        private void ReleaseLayer(int layer)
        {
            if (P.TrySnapLayer(layer))
            {
                Save(); Tell("轻轻一声，" + "ABC"[layer] + " 层吸附到位。");
                if (P.layersAligned.All(item => item)) ShowLab();
            }
            else {Save(); Tell("还没对上：差 " + Mathf.RoundToInt(P.LayerDistance(layer) * 100) + " 厘米，" + Mathf.RoundToInt(Mathf.Abs(P.layerAngle[layer])) + "°。");}
        }

        public void ShowLab()
        {
            if (P.LabComplete) {Page("理工楼 PMB · 实验室", "唐老师：“光学叠图的变体会在自由模式开放。”", ("返回指南", story.ShowJournal), ("继续漫游", story.Close)); return;}
            if (!P.projectorOn)
                Page("让三张地图重叠", script.labIntro + "\n\n灯箱侧面有投影开关。", ("开启低亮度投影", () => {P.TurnOnProjector(); Save(); ShowLab();}), ("返回指南", story.ShowJournal), ("先逛校园", story.Close));
            else if (!P.overlayRecorded)
            {
                if (P.layersAligned.All(item => item))
                    Page("三层已经对齐", script.overlay, ("记录 E04", () => {P.RecordOverlay(); Save(); ShowLab();}));
                else
                    Page("透明图层", "按住透明片拖到底板上，转动让校准点重合，松手时接近就会吸附。\n顺序：A → B → C。\n\n" + LayerStatus(),
                        ("去灯箱操作", story.Close), ("精细调整 A 层", () => ShowLayer(0)), ("精细调整 B 层", () => ShowLayer(1)), ("精细调整 C 层", () => ShowLayer(2)),
                        ("恢复到初始托盘", () => {P.ResetLayers(); Save(); ShowLab();}), ("提示", () => Hint(2, script.hintsLab, ShowLab)));
            }
            else
                Page("对照现代地图", script.modernGap, ("记录路线缺口", () =>
                {
                    P.NoteModernGap(); Save();
                    Page("指南更新 · 实验篇", script.labOutro, ("前往商业街", Travel), ("查看地图", () => {story.Close(); story.player.menu.ToggleMap();}), ("先逛校园", story.Close));
                }));
        }

        public void ShowLayer(int layer)
        {
            string[] text = {script.layerA, script.layerB, script.layerC};
            if (!P.CanMoveLayer(layer))
            {
                Page("先校准下一层", P.layersAligned[layer] ? "这一层已经吸附到位。" : "需要先校准上一层，它是这一层的参照。", ("返回", ShowLab));
                return;
            }
            Page("ABC"[layer] + " 层 · 精细调整", text[layer] + "\n\n左右 " + Mathf.RoundToInt(P.layerX[layer] * 100) + " 厘米，前后 " + Mathf.RoundToInt(P.layerZ[layer] * 100) +
                " 厘米，旋转 " + Mathf.RoundToInt(P.layerAngle[layer]) + "°" + (P.assistance ? "\n\n协助：先把旋转调到 0，再调位置。" : ""),
                ("左移", () => Nudge(layer, -0.05f, 0, 0)), ("右移", () => Nudge(layer, 0.05f, 0, 0)),
                ("前后对齐", () => Nudge(layer, 0, -Mathf.Clamp(P.layerZ[layer], -0.05f, 0.05f), 0)),
                ("逆时针旋转", () => Nudge(layer, 0, 0, -6)), ("顺时针旋转", () => Nudge(layer, 0, 0, 6)), ("返回图层列表", ShowLab));
        }

        private void Nudge(int layer, float x, float z, float turn)
        {
            P.MoveLayer(layer, x, z, turn);
            if (P.TrySnapLayer(layer)) {Save(); Tell("ABC"[layer] + " 层吸附到位。"); ShowLab();}
            else {Save(); ShowLayer(layer);}
        }

        // ---------- Q50 shop ----------

        public void ShowShop()
        {
            if (P.ShopComplete) {Page("商业街 · 校园便利店", "方叔：“拍好了照片，给我看看。”", ("返回指南", story.ShowJournal), ("继续漫游", story.Close)); return;}
            if (!P.orderRead)
                Page("这次把东西带齐", script.shopIntro, ("查看旧预订单", () => Page("旧预订单", script.oldOrder,
                    ("记录 E05A", () => {P.ReadOrder(); Save(); ShowShop();}))), ("返回指南", story.ShowJournal), ("先逛校园", story.Close));
            else if (!P.routeRead)
                Page("怎么走", "你问方叔，现在要怎样去照片里的湖边。", ("询问现在怎么走", () => Page("方叔", script.route,
                    ("记录 E05B", () => {P.ReadRoute(); Save(); ShowShop();}))));
            else if (!P.listAccepted)
                Page("知夏的消息", script.newList, ("接受新清单", () => {P.AcceptList(); Save(); ShowShop();}));
            else
                Page("购物 · " + P.BasketTotal + "/" + CampusGuideProgress.ShopBudget, script.newList + "\n\n指向货架上的商品放进购物篮；使用购物篮放回最后一件；到收银台结账。\n\n" + BasketText(),
                    ("去货架挑选", story.Close), ("用菜单挑选（辅助）", () => ShowBasket()), ("提示", () => Hint(3, script.hintsShop, ShowShop)), ("返回指南", story.ShowJournal));
        }

        private string BasketText()
        {
            string contents = string.Join("　", CampusGuideProgress.ShopItems.Select((name, index) => P.basket[index] == 0 ? null : name + "×" + P.basket[index]).Where(line => line != null));
            return "购物篮：" + (contents.Length == 0 ? "空" : contents) + "\n已花 " + P.BasketTotal + "/" + CampusGuideProgress.ShopBudget;
        }

        private void AddToBasket(int index)
        {
            if (!P.AddItem(index, 1)) return;
            basketHistory.Push(index); Save();
            if (shopProps[index] && basketProp)
            {
                GameObject copy = Instantiate(shopProps[index].gameObject, basketProp.transform);
                foreach (CampusInteractable prop in copy.GetComponentsInChildren<CampusInteractable>()) Destroy(prop);
                foreach (Collider collider in copy.GetComponentsInChildren<Collider>()) Destroy(collider);
                int slot = basketCopies.Count;
                copy.transform.localPosition = new Vector3((slot % 4 - 1.5f) * 0.09f, 0.08f + slot / 4 * 0.07f, 0);
                copy.transform.localRotation = Quaternion.identity;
                copy.transform.localScale = Vector3.one * 0.6f;
                basketCopies.Add(copy);
            }
            Tell("放进购物篮：" + CampusGuideProgress.ShopItems[index] + "　" + CampusGuideProgress.ShopPrices[index] + " 校园币");
        }

        private bool RemoveLastFromBasket()
        {
            if (basketHistory.Count == 0) return false;
            P.AddItem(basketHistory.Pop(), -1); Save();
            if (basketCopies.Count > 0) {Destroy(basketCopies[basketCopies.Count - 1]); basketCopies.RemoveAt(basketCopies.Count - 1);}
            return true;
        }

        public void ShowBasket(string feedback = null)
        {
            Page("购物篮 · " + P.BasketTotal + "/" + CampusGuideProgress.ShopBudget, BasketText() + (feedback == null ? "" : "\n\n" + feedback),
                ("饮品货架", () => ShowShelf(0)), ("用品货架", () => ShowShelf(3)), ("结账", Checkout),
                ("清空篮子", () => {while (RemoveLastFromBasket()) {} for (int i = 0; i < P.basket.Length; i++) P.basket[i] = 0; Save(); ShowBasket();}),
                ("回到货架", story.Close), ("返回指南", story.ShowJournal));
        }

        private void ShowShelf(int first)
        {
            int count = first == 0 ? 3 : 4;
            var actions = Enumerable.Range(first, count).Select(index => (CampusGuideProgress.ShopItems[index], (Action)(() => {AddToBasket(index); ShowShelf(first);}))).ToList();
            actions.Add(("放回最后一件", () => {RemoveLastFromBasket(); ShowShelf(first);}));
            actions.Add(("返回购物篮", () => ShowBasket()));
            string prices = string.Join("\n", Enumerable.Range(first, count).Select(index =>
                CampusGuideProgress.ShopItems[index] + "：" + CampusGuideProgress.ShopPrices[index] + " 校园币，篮中 " + P.basket[index]));
            Page(first == 0 ? "饮品货架" : "用品货架", prices + "\n\n已花 " + P.BasketTotal + "/" + CampusGuideProgress.ShopBudget, actions.ToArray());
        }

        private void Checkout()
        {
            string[] problems = P.Checkout(); Save();
            if (problems.Length > 0) {ShowBasket("收银台核对：\n" + string.Join("\n", problems) + "\n\n不扣钱，可以继续调整。"); return;}
            Page("结账完成 · " + P.BasketTotal + "/" + CampusGuideProgress.ShopBudget, "每一项都满足清单。要邀请阿岚吗？不邀请时，第三份会留给活动工作人员分享。",
                ("邀请阿岚", () => FinishShop(true)), ("不邀请，留作分享份", () => FinishShop(false)));
        }

        private void FinishShop(bool invite)
        {
            P.alanInvited = invite; Save();
            Page("指南更新 · 商店篇", script.shopOutro, ("打开推理页", ShowReasoning), ("先逛校园", story.Close));
        }

        // ---------- Q60 finale ----------

        public void ShowReasoning()
        {
            if (!P.ShopComplete) {story.ShowJournal(); return;}
            string Mark(bool done) => done ? "[√] " : "[ ] ";
            Page("最后一站 · 推理页", script.finaleIntro + "\n\n" + Mark(P.rangeAnswered) + script.q1 + "\n" + Mark(P.spotAnswered) + script.q2 + "\n" + Mark(P.routeAnswered) + script.q3,
                ("范围在哪里？", AskRange), ("具体哪一处？", AskSpot), ("今天怎样抵达？", AskRoute),
                (P.ReasoningComplete ? "去现场找机位" : "直接去现场看看", () => {propFeedbackUntil = 0; story.player.MoveTo(finaleDock.position, finaleDock.eulerAngles.y); ShowFinaleSite();}),
                ("提示", () => Hint(4, script.hintsFinale, ShowReasoning)), ("返回指南", story.ShowJournal));
        }

        private void Wrong(string text, Action retry) => Page("证据有矛盾", text + "\n\n可以反复修改，不会丢失任何证据。", ("重新回答", retry), ("返回推理页", ShowReasoning));

        private void AskRange()
        {
            Page(script.q1, "选择范围。", ("临水活动范围", () => {selected.Clear(); RangeEvidence();}),
                ("校园中心绿地", () => Wrong("E04 的路线末端是临水图标，公园候选 C 不临水。", AskRange)), ("返回推理页", ShowReasoning));
        }

        private void RangeEvidence() => SelectEvidence(script.q1, "放入支持“临水活动范围”的证据。", new[] {"E01 训练记录", "E02C 聚会草单", "E04 叠图"}, evidence =>
        {
            if (P.AnswerRange("water", evidence)) {Save(); ShowReasoning();} else Wrong("需要能说明终点类型的那份证据。", RangeEvidence);
        }, AskRange);

        private void AskSpot()
        {
            Page(script.q2, "选择具体地点。", ("候选 A 图书馆临河步道", () => Wrong("候选 A 临水，但近景主体是图书馆，与 E00 里的 TRENT 立面不符。", AskSpot)),
                ("候选 B TRENT 临湖区域", () => {selected.Clear(); SpotEvidence();}),
                ("候选 C PB 附近公园", () => Wrong("E04 已经排除了不临水的公园。", AskSpot)), ("返回推理页", ShowReasoning));
        }

        private void SpotEvidence() => SelectEvidence(script.q2, "放入能对应 TRENT 立面与湖面的证据。", new[] {"E00 旧合照", "E01 训练记录", "E05A 旧预订单"}, evidence =>
        {
            if (P.AnswerSpot("B", evidence)) {Save(); ShowReasoning();} else Wrong("需要画面里能看到建筑和水面的那份证据。", SpotEvidence);
        }, AskSpot);

        private void AskRoute()
        {
            Page(script.q3, "选择本次怎样抵达。", ("公园一侧推荐公共步道", () => {selected.Clear(); RouteEvidence();}),
                ("沿旧学生导览线走", () => Wrong("旧导览线缺少本次活动推荐的路段，E04 之后已经确认它需要更新。", AskRoute)), ("返回推理页", ShowReasoning));
        }

        private void RouteEvidence() => SelectEvidence(script.q3, "放入说明现在推荐走法的证据。", new[] {"E03B 旧地图", "E03C 现代地图", "E05B 通路说明"}, evidence =>
        {
            if (P.AnswerRoute("park", evidence)) {Save(); ShowReasoning();} else Wrong("需要现代地图和方叔的通路说明一起作证。", RouteEvidence);
        }, AskRoute);

        public void ShowFinaleSite()
        {
            if (P.bound) {ShowFreeCampus(); return;}
            if (!P.ShopComplete)
            {
                bool first = !P.earlyVisit;
                if (P.VisitEarly()) Save();
                Page("TRENT 临湖区域", script.earlyVisit + (first ? "\n\n指南已记下“这里与照片有些相似”。" : ""),
                    ("返回指南", story.ShowJournal), ("继续漫游", story.Close));
                return;
            }
            if (!P.cameraConfirmed) {ShowStandpoints(); return;}
            if (!P.ReasoningComplete)
            {
                Page("机位已确认", "知夏：“很像，我们可以带着这个判断去核对。”\n\n回到推理页，把三个问题的依据补齐，再准备聚会。", ("打开推理页", ShowReasoning));
                return;
            }
            if (P.prepared != CampusGuideProgress.AllPrepared) {ShowPreparation(); return;}
            if (!P.voicesHeard) {ShowVoices(0); return;}
            if (P.closingLine < 0) {ShowFiveLine(); return;}
            ShowPhoto();
        }

        private int NearestStandpoint()
        {
            int best = -1; float distance = float.PositiveInfinity;
            for (int i = 0; i < standpoints.Length; i++)
            {
                if (!standpoints[i]) continue;
                float d = Flat(standpoints[i].position - story.player.view.transform.position).magnitude;
                if (d < distance) {distance = d; best = i;}
            }
            return best;
        }

        private static Vector3 Flat(Vector3 value) {value.y = 0; return value;}
        public float PhotoDistance => Flat(story.player.view.transform.position - photoPosition).magnitude;
        public float PhotoAngle => Vector3.Angle(Flat(story.player.view.transform.forward), Flat(photoForward));

        private void ShowStandpoints(string feedback = null)
        {
            int at = NearestStandpoint();
            Page("现场找机位", script.standHint + "\n\n" + (at >= 0 ? "离你最近：B" + (at + 1) : "") + (feedback == null ? "" : "\n\n" + feedback),
                ("站到 B1", () => Stand(0)), ("站到 B2", () => Stand(1)), ("站到 B3", () => Stand(2)),
                ("举起相机比对", EnterCameraMode), ("提示", () => Hint(4, script.hintsFinale, () => ShowStandpoints())), ("返回推理页", ShowReasoning));
        }

        /// <summary>Moves to a stand marker. Markers face the picnic table, so the player still has to frame the old view.</summary>
        public void Stand(int place)
        {
            Transform spot = standpoints[place];
            if (spot) story.player.MoveTo(spot.position, spot.eulerAngles.y);
            ShowStandpoints();
        }

        public void EnterCameraMode()
        {
            story.Close(); cameraMode = true;
            if (!overlayRoot) BuildOverlay();
            overlayRoot.SetActive(true);
        }

        public void ExitCameraMode()
        {
            cameraMode = false;
            if (overlayRoot) overlayRoot.SetActive(false);
        }

        private void BuildOverlay()
        {
            overlayRoot = new GameObject("Old photo overlay", typeof(RectTransform), typeof(Canvas));
            overlayRoot.transform.SetParent(transform, false);
            Canvas canvas = overlayRoot.GetComponent<Canvas>(); canvas.sortingOrder = 30;
            GameObject image = new GameObject("Photo", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(overlayRoot.transform, false);
            RawImage raw = image.GetComponent<RawImage>(); raw.texture = oldPhoto; raw.color = new Color(1, 1, 1, 0.42f); raw.raycastTarget = false;
            RectTransform photoRect = image.GetComponent<RectTransform>(); photoRect.anchorMin = Vector2.zero; photoRect.anchorMax = Vector2.one;
            photoRect.offsetMin = photoRect.offsetMax = Vector2.zero;
            GameObject label = new GameObject("Status", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(overlayRoot.transform, false);
            Text text = label.GetComponent<Text>(); text.font = story.font; text.fontSize = 26; text.alignment = TextAnchor.LowerCenter;
            text.color = new Color(1, 0.95f, 0.8f); text.raycastTarget = false;
            RectTransform rect = label.GetComponent<RectTransform>(); rect.anchorMin = new Vector2(0, 0); rect.anchorMax = new Vector2(1, 0.25f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void UpdateCameraOverlay()
        {
            if (!overlayRoot) return;
            Canvas canvas = overlayRoot.GetComponent<Canvas>();
            Camera view = story.player.view;
            if (story.player.IsVr)
            {
                canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = view;
                overlayRoot.GetComponent<RectTransform>().sizeDelta = new Vector2(1600, 1000);
                overlayRoot.transform.position = view.transform.position + view.transform.forward * 1.2f;
                overlayRoot.transform.rotation = Quaternion.LookRotation(view.transform.forward, Vector3.up);
                overlayRoot.transform.localScale = Vector3.one * 0.0009f;
            }
            else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Text status = overlayRoot.GetComponentInChildren<Text>();
            bool close = PhotoDistance <= CampusGuideProgress.CameraDistanceTolerance;
            status.text = "旧照片轮廓已叠加。离照片机位" + (close ? "很近" : "约 " + Mathf.RoundToInt(PhotoDistance) + " 米") +
                "，朝向相差 " + Mathf.RoundToInt(PhotoAngle) + "°\n按 E / 右手 A 比对；G 打开指南退出相机";
        }

        /// <summary>Compares the live view with the old photo using the player's real position and heading.</summary>
        public bool Shutter()
        {
            int place = NearestStandpoint();
            bool matched = P.CompareCamera(Mathf.Max(0, place), PhotoDistance, PhotoAngle);
            Save(); ExitCameraMode();
            if (matched)
                V.PageWithPicture("现场构图确认", script.cameraOk, oldPhoto, ("继续", () => Page("知夏", script.zhixiaArrive, ("继续", ShowFinaleSite))));
            else ShowStandpoints(PhotoDistance > CampusGuideProgress.CameraDistanceTolerance ? script.standWrong :
                "站位对了，但朝向还差 " + Mathf.RoundToInt(PhotoAngle) + "°。转一转，让 TRENT 立面和长椅都落在旧照片的轮廓里。");
            return matched;
        }

        private void ShowPreparation()
        {
            string state = string.Join("\n", CampusGuideProgress.PartyItems.Select((name, index) => ((P.prepared & (1 << index)) != 0 ? "[√] " : "[ ] ") + name));
            if (P.prepared == CampusGuideProgress.AllPrepared)
            {
                Page("布置完成", state + "\n\n知夏拿出手机：“另外四个人，给你留了话。”", ("听留言", () => ShowVoices(0)), ("跳过留言", SkipVoices));
                return;
            }
            var actions = CampusGuideProgress.PartyItems.Select((name, index) => (name, (Action)(() => {P.TogglePrepared(index); Save(); ShowPreparation();}))).ToList();
            actions.Add(("从购物袋重新取出", () => {P.RecoverPartyItems(); Save(); ShowPreparation();}));
            Page("准备聚会", script.prepIntro + "\n桌边的购物袋、保温盒、指南和相机都可以直接指向使用；也可以在这里勾选。\n\n" + state +
                "\n\n厨房已按你学会的配方准备好，保温盒由梅老师交接。" + (P.alanInvited ? "" : "\n第三份饮品是留给活动工作人员的分享份。"), actions.ToArray());
        }

        private void ShowVoices(int index)
        {
            string[] voices = {script.voiceChen, script.voiceZhou, script.voiceXu, script.voiceLu};
            if (index >= voices.Length) {P.HearVoices(); Save(); ShowFiveLine(); return;}
            Page("作者留言 " + (index + 1) + "/4", voices[index] + "\n\n留言可以在指南中重听。", ("下一段", () => ShowVoices(index + 1)), ("跳过留言", SkipVoices));
        }

        private void SkipVoices() {P.HearVoices(); Save(); ShowFiveLine();}

        private void ShowFiveLine()
        {
            Page("知夏", script.zhixiaFive, ("那就把今天这几个人也写进去。", () => Line(0)),
                ("旧照片留着，新照片也该有一张。", () => Line(1)), ("先拍吧，面要凉了。", () => Line(2)));
        }

        private void Line(int line)
        {
            P.ChooseLine(line); Save();
            Page("知夏", (new[] {script.lineReply0, script.lineReply1, script.lineReply2})[line], ("去拍照", ShowPhoto));
        }

        private void ShowPhoto()
        {
            if (P.photoTaken && !P.photoChosen)
            {
                if (!newPhoto) newPhoto = LoadSavedPhoto();
                string[] framing = {"你在镜头后，桌边是知夏" + (P.alanInvited ? "和阿岚" : ""), "你入镜坐在桌边，旁边是知夏" + (P.alanInvited ? "和阿岚" : ""), "只拍桌面：面、饮品、指南和旧照片"};
                V.PageWithPicture("新的合照", framing[P.photoFraming] + "。", newPhoto, ("用这张", () => {P.ChoosePhoto(); Save(); ShowTitle();}), ("重拍", () => {P.photoTaken = false; Save(); ShowPhoto();}));
                return;
            }
            if (P.photoChosen) {ShowTitle(); return;}
            Page("定时相机", script.photoIntro, ("我在镜头后", () => Countdown(0)), ("我也入镜", () => Countdown(1)), ("只拍桌面", () => Countdown(2)));
        }

        private void Countdown(int framing)
        {
            Page("确认倒数", "相机将倒数十秒。准备好了吗？", ("确认倒数", () =>
            {
                if (P.TakePhoto(framing)) {newPhoto = CaptureNewPhoto(framing); Save();}
                ShowPhoto();
            }), ("换一种构图", ShowPhoto));
        }

        private static string PhotoFile => Path.Combine(CampusGuideStore.DirectoryPath, "photos", "new-photo.png");

        private Texture2D LoadSavedPhoto()
        {
            try
            {
                if (!File.Exists(PhotoFile)) return null;
                var texture = new Texture2D(2, 2); texture.LoadImage(File.ReadAllBytes(PhotoFile)); return texture;
            }
            catch (IOException) {return null;}
        }

        /// <summary>Renders the party table from the timer camera and keeps the picture beside the save, never in a system folder.</summary>
        public Texture2D CaptureNewPhoto(int framing)
        {
            if (!newPhotoCamera) return null;
            bool people = framing != 2;
            if (zhixia) zhixia.SetActive(people);
            if (alanAtParty) alanAtParty.SetActive(people && P.alanInvited);
            if (playerStandIn) playerStandIn.SetActive(framing == 1);
            GameObject obj = new GameObject("Timer camera render");
            obj.transform.SetPositionAndRotation(newPhotoCamera.position, newPhotoCamera.rotation);
            Camera camera = obj.AddComponent<Camera>(); camera.fieldOfView = 50; camera.nearClipPlane = 0.1f; camera.farClipPlane = 900;
            var target = new RenderTexture(960, 600, 24); target.Create();
            camera.targetTexture = target;
            var request = new UniversalRenderPipeline.SingleCameraRequest {destination = target};
            if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request); else camera.Render();
            RenderTexture.active = target;
            var photo = new Texture2D(960, 600, TextureFormat.RGB24, false);
            photo.ReadPixels(new Rect(0, 0, 960, 600), 0, 0); photo.Apply();
            RenderTexture.active = null; camera.targetTexture = null;
            Destroy(obj); target.Release(); Destroy(target);
            if (playerStandIn) playerStandIn.SetActive(false);
            UpdateProps();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PhotoFile));
                File.WriteAllBytes(PhotoFile, photo.EncodeToPNG());
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) {Debug.LogWarning("New photo kept in memory only: " + error.Message);}
            return photo;
        }

        private void ShowTitle()
        {
            Page("最后一页 · 标题", "选择标题，或使用默认。", ("最后一站，也是第一站", () => {pendingTitle = 0; ShowMessage();}),
                ("写给后来的人", () => {pendingTitle = 1; ShowMessage();}), ("今天的校园", () => {pendingTitle = 2; ShowMessage();}));
        }

        private void ShowMessage()
        {
            Page("最后一页 · 留言", "选一句留言，也可以不写。（自由输入会在后续版本加入。）",
                ("谢谢你们把指南留下来。", () => {pendingMessage = 0; ShowSignature();}),
                ("下次，带上新的朋友。", () => {pendingMessage = 1; ShowSignature();}),
                ("这里的路，我会继续标清楚。", () => {pendingMessage = 2; ShowSignature();}),
                ("不写留言", () => {pendingMessage = -1; ShowSignature();}));
        }

        private void ShowSignature()
        {
            Page("最后一页 · 署名", "选择署名。", ("用我的昵称", () => Sign(0)), ("一个新同学", () => Sign(1)));
        }

        private void Sign(int signature)
        {
            Page("装订", "标题、留言和署名都准备好了。", ("装订这一页", () =>
            {
                P.Bind(pendingTitle, pendingMessage, signature); Save();
                V.PageWithPicture("指南完成", script.bindDone + "\n\n" + (P.alanInvited ? script.ending : script.endingNoAlan), FacingPages(),
                    ("继续逛校园", story.Close), ("保存并退出", () => {Save(); Application.Quit();}));
            }), ("返回修改", ShowTitle));
        }

        /// <summary>Old and new photos side by side, as the bound pages show them.</summary>
        private Texture2D FacingPages()
        {
            Texture2D right = newPhoto ? newPhoto : LoadSavedPhoto();
            if (!oldPhoto || !right || !oldPhoto.isReadable) return right ? right : oldPhoto;
            const int width = 480, height = 300;
            var pages = new Texture2D(width * 2 + 24, height, TextureFormat.RGB24, false);
            Color[] pixels = Enumerable.Repeat(new Color(0.93f, 0.9f, 0.82f), pages.width * pages.height).ToArray();
            void Blit(Texture2D source, int left)
            {
                for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                    pixels[y * pages.width + left + x] = source.GetPixelBilinear(x / (float)width, y / (float)height);
            }
            Blit(oldPhoto, 0); Blit(right, width + 24);
            pages.SetPixels(pixels); pages.Apply();
            return pages;
        }

        private void ShowFreeCampus()
        {
            Page("自由校园", "指南已经装订，你是共同作者。\n\n厨房、课堂、实验、商店的自由活动与支线会在后续版本加入。球场仍可自由练习。",
                ("重看结尾", () => V.PageWithPicture("重看结尾", script.bindDone + "\n\n" + (P.alanInvited ? script.ending : script.endingNoAlan), FacingPages(), ("返回", story.ShowJournal))),
                ("返回指南", story.ShowJournal), ("继续漫游", story.Close));
        }

        // ---------- evidence ----------

        public void ShowEvidence()
        {
            Page("后续章节证据", EvidenceSummary().Length == 0 ? "还没有后续章节的证据。" : EvidenceSummary().Replace("、", "\n").Replace("已记录：", ""),
                ("厨房篇", () => Read(P.recipeNotesRead, script.recipeNotes + (P.recipeRestored ? "\n\n" + script.recipeSuccess : "") + (P.draftListRead ? "\n\n" + script.draftList : ""))),
                ("课堂篇", () => Read(P.authorsConfirmed, script.authors + (P.mapsRead ? "\n\n" + script.maps : "") + (P.zhixiaExplained ? "\n\n" + script.truth3 : ""))),
                ("实验篇", () => Read(P.overlayRecorded, script.overlay)),
                ("商店篇", () => Read(P.orderRead, script.oldOrder + (P.routeRead ? "\n\n" + script.route : "") + (P.listAccepted ? "\n\n" + script.newList : ""))),
                ("终章", () => Read(P.cameraConfirmed, script.cameraOk + (P.voicesHeard ? "\n\n" + script.voiceChen + "\n" + script.voiceZhou + "\n" + script.voiceXu + "\n" + script.voiceLu : ""), oldPhoto)),
                ("返回指南", story.ShowJournal));
        }

        private void Read(bool known, string text, Texture picture = null)
        {
            if (!known) Page("尚未获得", "到对应地点调查后，这里会出现记录。", ("返回证据", ShowEvidence));
            else V.PageWithPicture("证据", text, picture, ("返回证据", ShowEvidence));
        }
    }
}
