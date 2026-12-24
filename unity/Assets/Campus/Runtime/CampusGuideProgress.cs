using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Campus
{
    public enum CampusGuideStage { Invitation, Star, Tutorial, Rally, Record, Deduction, KitchenLead, Classroom, Lab, Shop, Finale, FreeCampus }

    [Serializable]
    public class CampusGuideProgress
    {
        public int schemaVersion = 2;
        public bool letterRead;
        public bool photoFrontRead;
        public bool photoBackRead;
        public bool courtMarked;
        public bool starIdentified;
        public int tutorialReturns;
        public bool assistance;
        public bool slowMode;
        public bool landingHelp = true;
        public int assistedContacts;
        public int failedAttempts;
        public int bestRally;
        public bool rallyComplete;
        public bool trainingRecordRead;
        public bool afternoonLinked;
        [NonSerialized] public int currentRally;

        public bool InvitationComplete => letterRead && photoFrontRead && photoBackRead && courtMarked;
        public bool ChapterComplete => afternoonLinked;
        public CampusGuideStage Stage => !InvitationComplete ? CampusGuideStage.Invitation :
            !starIdentified ? CampusGuideStage.Star : tutorialReturns < 3 ? CampusGuideStage.Tutorial :
            !rallyComplete ? CampusGuideStage.Rally : !trainingRecordRead ? CampusGuideStage.Record :
            !afternoonLinked ? CampusGuideStage.Deduction : !KitchenComplete ? CampusGuideStage.KitchenLead :
            !ClassComplete ? CampusGuideStage.Classroom : !LabComplete ? CampusGuideStage.Lab :
            !ShopComplete ? CampusGuideStage.Shop : !bound ? CampusGuideStage.Finale : CampusGuideStage.FreeCampus;

        // Q20 kitchen. Ingredient bits: tomato 1, greens 2, noodles 4, chili 8, sugar 16.
        public bool recipeNotesRead;
        public int ingredients;
        public bool eggAdded;
        public int cookStep;
        public int cookAttempts;
        public bool recipeRestored;
        public bool draftListRead;
        public bool coAuthorGuess;
        // Q30 classroom.
        public bool authorsConfirmed;
        public bool mapsRead;
        public bool handRaised;
        public bool untimedHand;
        public int handMisses;
        public bool mapQuestionSolved;
        public bool xuYanNoteRead;
        public bool zhixiaExplained;
        // Q40 lab. Layers must be calibrated in order A, B, C.
        public bool projectorOn;
        // Layer position on the light table in metres (x, z) and its yaw in degrees.
        public float[] layerX = {0.18f, -0.14f, 0.22f};
        public float[] layerZ = {0.10f, 0.12f, -0.09f};
        public float[] layerAngle = {24f, -18f, 36f};
        public bool[] layersAligned = new bool[3];
        public bool overlayRecorded;
        public bool modernGapNoted;
        // Q50 shop. Basket order matches ShopItems.
        public bool orderRead;
        public bool routeRead;
        public bool listAccepted;
        public int[] basket = new int[7];
        public bool purchaseComplete;
        public bool alanInvited = true;
        // Q60 finale.
        public bool earlyVisit;
        public bool rangeAnswered;
        public bool spotAnswered;
        public bool routeAnswered;
        public int standpoint = -1;
        public bool cameraConfirmed;
        public int prepared;
        public bool voicesHeard;
        public int closingLine = -1;
        public int photoFraming = -1;
        public bool photoTaken;
        public bool photoChosen;
        public int titleChoice = -1;
        public int messageChoice = -2;
        public int signatureChoice = -1;
        public bool bound;
        public int hintsUsed;

        public bool KitchenComplete => recipeRestored && draftListRead && coAuthorGuess;
        public bool ClassComplete => zhixiaExplained;
        public bool LabComplete => modernGapNoted;
        public bool ShopComplete => purchaseComplete;
        public bool FinaleComplete => bound;
        public bool ReasoningComplete => rangeAnswered && spotAnswered && routeAnswered;
        public const int AllPrepared = 31;

        public static readonly string[] Ingredients = {"番茄", "绿叶菜", "面条", "辣椒", "糖"};
        public static readonly string[] CookSteps = {"清洗", "配料", "加热", "出锅"};
        public static readonly string[] ShopItems = {"无糖茶", "纯水", "果汁", "纸杯（6只/包）", "餐巾", "小野餐垫", "装饰贴纸"};
        public static readonly int[] ShopPrices = {4, 2, 5, 3, 2, 10, 4};
        public static readonly string[] PartyItems = {"铺好野餐垫", "放好三份餐具与饮品", "放入保温盒里的面", "把指南放在桌上", "设置定时相机"};
        public const int ShopBudget = 30;

        public bool ReadRecipeNotes()
        {
            if (!ChapterComplete) return false;
            recipeNotesRead = true; return true;
        }

        public void ToggleIngredient(int index)
        {
            if (!recipeNotesRead || recipeRestored || index < 0 || index >= Ingredients.Length) return;
            ingredients ^= 1 << index; cookStep = 0;
        }

        public bool HasIngredient(int index) => (ingredients & (1 << index)) != 0;

        /// <summary>Returns false when the step is out of order; the current step is kept.</summary>
        public bool Cook(int step)
        {
            if (!recipeNotesRead || recipeRestored || step != cookStep || cookStep >= CookSteps.Length) return false;
            cookStep++; return true;
        }

        /// <summary>Returns null when the dish meets every recipe constraint, otherwise the fitting note.</summary>
        public string Taste()
        {
            if (!recipeNotesRead || cookStep < CookSteps.Length) return "还没出锅。按清洗、配料、加热、出锅的顺序完成。";
            cookAttempts++;
            string problem = HasIngredient(3) ? "陆澄那份需要重新调整，看看他的批注。" :
                HasIngredient(4) ? "周禾写过汤里不要另加糖，再看看她的批注。" :
                !HasIngredient(0) ? "汤底的颜色不像旧照片里的番茄汤，看看周禾的批注。" :
                !HasIngredient(1) ? "颜色与旧照片不一样，配料似乎还少一种。" :
                !HasIngredient(2) ? "陈羽要的面还没放，看看他的批注。" : null;
            if (problem != null) {ingredients = 0; eggAdded = false; cookStep = 0; return problem;}
            recipeRestored = true; return null;
        }

        public bool ReadDraftList()
        {
            if (!recipeRestored) return false;
            draftListRead = true; return true;
        }

        public bool MarkCoAuthors()
        {
            if (!draftListRead) return false;
            coAuthorGuess = true; return true;
        }

        public bool ConfirmAuthors()
        {
            if (!KitchenComplete) return false;
            authorsConfirmed = true; return true;
        }

        public bool ReadMaps()
        {
            if (!authorsConfirmed) return false;
            mapsRead = true; return true;
        }

        /// <summary>0 = outside the wide zone, 1 = wide zone, 2 = precise zone. Phase runs over a 3 second ring.</summary>
        public static int HandTiming(float phase)
        {
            phase = Mathf.Repeat(phase, 3f);
            return phase >= 1.4f && phase <= 1.8f ? 2 : phase >= 0.9f && phase <= 2.3f ? 1 : 0;
        }

        public bool RaiseHand(int timing)
        {
            if (!mapsRead) return false;
            if (timing <= 0 && !untimedHand) {handMisses++; return false;}
            handRaised = true; return true;
        }

        public static bool MapEvidenceCorrect(string[] evidence) =>
            evidence != null && evidence.Length == 2 && evidence.Contains("E03B") && evidence.Contains("E03C");

        public bool SolveMapQuestion(string answer, string[] evidence)
        {
            if (!handRaised || answer != "years" || !MapEvidenceCorrect(evidence)) return false;
            mapQuestionSolved = true; return true;
        }

        public bool ReadXuYanNote()
        {
            if (!mapQuestionSolved) return false;
            xuYanNoteRead = true; return true;
        }

        public bool HearZhixia()
        {
            if (!xuYanNoteRead) return false;
            zhixiaExplained = true; return true;
        }

        public bool TurnOnProjector()
        {
            if (!ClassComplete) return false;
            projectorOn = true; return true;
        }

        public bool CanMoveLayer(int layer) => projectorOn && layer >= 0 && layer < 3 && !layersAligned[layer] &&
            (layer == 0 || layersAligned[layer - 1]);

        public const float SnapDistance = 0.035f, SnapAngle = 5f, TableHalfWidth = 0.45f;

        /// <summary>How far a layer's calibration points are from the base plate, in metres and degrees.</summary>
        public float LayerDistance(int layer) => Mathf.Sqrt(layerX[layer] * layerX[layer] + layerZ[layer] * layerZ[layer]);

        /// <summary>Moves one transparent layer. It snaps once its calibration points are close enough.</summary>
        public bool MoveLayer(int layer, float shiftX, float shiftZ, float turn)
        {
            if (!CanMoveLayer(layer)) return false;
            // Out-of-bounds drags return to the edge of the light table instead of losing the layer.
            layerX[layer] = Mathf.Clamp(layerX[layer] + shiftX, -TableHalfWidth, TableHalfWidth);
            layerZ[layer] = Mathf.Clamp(layerZ[layer] + shiftZ, -TableHalfWidth * 0.6f, TableHalfWidth * 0.6f);
            layerAngle[layer] = Mathf.DeltaAngle(0, layerAngle[layer] + turn);
            return true;
        }

        /// <summary>Called when the player lets go of a layer: it snaps when its points are within tolerance.</summary>
        public bool TrySnapLayer(int layer)
        {
            if (!CanMoveLayer(layer) || LayerDistance(layer) > SnapDistance || Mathf.Abs(layerAngle[layer]) > SnapAngle) return false;
            layerX[layer] = 0; layerZ[layer] = 0; layerAngle[layer] = 0; layersAligned[layer] = true;
            return true;
        }

        public void ResetLayers()
        {
            if (overlayRecorded) return;
            layerX = new[] {0.18f, -0.14f, 0.22f}; layerZ = new[] {0.10f, 0.12f, -0.09f};
            layerAngle = new[] {24f, -18f, 36f}; layersAligned = new bool[3];
        }

        public bool RecordOverlay()
        {
            if (!layersAligned.All(item => item)) return false;
            overlayRecorded = true; return true;
        }

        public bool NoteModernGap()
        {
            if (!overlayRecorded) return false;
            modernGapNoted = true; return true;
        }

        public bool ReadOrder()
        {
            if (!LabComplete) return false;
            orderRead = true; return true;
        }

        public bool ReadRoute()
        {
            if (!orderRead) return false;
            routeRead = true; return true;
        }

        public bool AcceptList()
        {
            if (!routeRead) return false;
            listAccepted = true; return true;
        }

        public bool AddItem(int index, int amount)
        {
            if (!listAccepted || purchaseComplete || index < 0 || index >= basket.Length || basket[index] + amount < 0) return false;
            basket[index] += amount; return true;
        }

        public int BasketTotal => basket.Select((count, index) => count * ShopPrices[index]).Sum();

        public static string[] CheckBasket(int[] items)
        {
            var problems = new System.Collections.Generic.List<string>();
            int drinks = items[0] + items[1] + items[2];
            if (drinks != 3) problems.Add("饮品需要三瓶，现在是 " + drinks + " 瓶。");
            if (items[0] < 1) problems.Add("清单写着至少一瓶无糖茶。");
            if (items[3] < 1) problems.Add("还缺纸杯。一包有 6 只，一包就够三个人。");
            if (items[4] < 1) problems.Add("还缺餐巾。");
            if (items[5] < 1) problems.Add("还缺野餐垫。");
            int total = items.Select((count, index) => count * ShopPrices[index]).Sum();
            if (total > ShopBudget) problems.Add("总价 " + total + "，超过额度 " + ShopBudget + "。");
            return problems.ToArray();
        }

        public string[] Checkout()
        {
            if (!listAccepted || purchaseComplete) return new[] {"还没有可以结算的清单。"};
            string[] problems = CheckBasket(basket);
            if (problems.Length == 0) purchaseComplete = true;
            return problems;
        }

        public bool VisitEarly()
        {
            if (!ChapterComplete || ShopComplete) return false;
            earlyVisit = true; return true;
        }

        public bool AnswerRange(string answer, string[] evidence)
        {
            if (!ShopComplete || answer != "water" || evidence == null || !evidence.SequenceEqual(new[] {"E04"})) return false;
            rangeAnswered = true; return true;
        }

        public bool AnswerSpot(string answer, string[] evidence)
        {
            if (!ShopComplete || answer != "B" || evidence == null || !evidence.SequenceEqual(new[] {"E00"})) return false;
            spotAnswered = true; return true;
        }

        public bool AnswerRoute(string answer, string[] evidence)
        {
            if (!ShopComplete || answer != "park" || evidence == null || evidence.Length != 2 ||
                !evidence.Contains("E03C") || !evidence.Contains("E05B")) return false;
            routeAnswered = true; return true;
        }

        /// <summary>
        /// Confirms the camera when the live view matches the old photo: the player stands at the photo's
        /// position and looks along its direction within tolerance. The photo pose comes from the scene's
        /// line-of-sight analysis, not from a fixed index.
        /// </summary>
        public bool CompareCamera(int place, float distance, float angle)
        {
            if (!ShopComplete || place < 0 || place > 2) return false;
            standpoint = place;
            if (distance <= CameraDistanceTolerance && angle <= CameraAngleTolerance) cameraConfirmed = true;
            return cameraConfirmed;
        }

        public const float CameraDistanceTolerance = 1.5f, CameraAngleTolerance = 14f;

        public bool TogglePrepared(int item)
        {
            if (!cameraConfirmed || !ReasoningComplete || photoTaken || item < 0 || item >= PartyItems.Length) return false;
            prepared ^= 1 << item; return true;
        }

        public void RecoverPartyItems() {if (!photoTaken) prepared = 0;}

        public bool HearVoices()
        {
            if (prepared != AllPrepared) return false;
            voicesHeard = true; return true;
        }

        public bool ChooseLine(int line)
        {
            if (!voicesHeard || line < 0 || line > 2) return false;
            closingLine = line; return true;
        }

        public bool TakePhoto(int framing)
        {
            if (closingLine < 0 || framing < 0 || framing > 2 || bound) return false;
            photoFraming = framing; photoTaken = true; photoChosen = false; return true;
        }

        public bool ChoosePhoto()
        {
            if (!photoTaken) return false;
            photoChosen = true; return true;
        }

        public bool Bind(int title, int message, int signature)
        {
            if (!photoChosen || title < 0 || title > 2 || message < -1 || message > 2 || signature < 0 || signature > 1) return false;
            titleChoice = title; messageChoice = message; signatureChoice = signature; bound = true; return true;
        }

        /// <summary>Rejects saves whose later chapters are ahead of the evidence that unlocks them.</summary>
        public bool LaterChaptersValid()
        {
            if (layerX == null || layerX.Length != 3 || layerZ == null || layerZ.Length != 3 || layerAngle == null || layerAngle.Length != 3 ||
                layersAligned == null || layersAligned.Length != 3 || basket == null || basket.Length != 7 || basket.Any(count => count < 0))
                return false;
            if ((recipeNotesRead || ingredients != 0 || recipeRestored) && !ChapterComplete) return false;
            if (ingredients < 0 || ingredients > 31 || cookStep < 0 || cookStep > CookSteps.Length) return false;
            if ((recipeRestored && !recipeNotesRead) || (draftListRead && !recipeRestored) || (coAuthorGuess && !draftListRead)) return false;
            if (authorsConfirmed && !KitchenComplete) return false;
            if ((mapsRead && !authorsConfirmed) || (handRaised && !mapsRead) || (mapQuestionSolved && !handRaised) ||
                (xuYanNoteRead && !mapQuestionSolved) || (zhixiaExplained && !xuYanNoteRead)) return false;
            if (projectorOn && !ClassComplete) return false;
            for (int i = 0; i < 3; i++)
                if (layersAligned[i] && (!projectorOn || (i > 0 && !layersAligned[i - 1]))) return false;
            if ((overlayRecorded && !layersAligned.All(item => item)) || (modernGapNoted && !overlayRecorded)) return false;
            if ((orderRead && !LabComplete) || (routeRead && !orderRead) || (listAccepted && !routeRead) ||
                (purchaseComplete && (!listAccepted || CheckBasket(basket).Length > 0))) return false;
            if ((rangeAnswered || spotAnswered || routeAnswered || cameraConfirmed) && !ShopComplete) return false;
            if (prepared < 0 || prepared > AllPrepared || (prepared != 0 && (!cameraConfirmed || !ReasoningComplete))) return false;
            if ((voicesHeard && prepared != AllPrepared) || (closingLine >= 0 && !voicesHeard) ||
                (photoTaken && closingLine < 0) || (photoChosen && !photoTaken) || (bound && !photoChosen)) return false;
            return true;
        }

        public bool IdentifyStar()
        {
            if (!InvitationComplete) return false;
            starIdentified = true;
            return true;
        }

        public bool RegisterReturn(bool playerHit)
        {
            if (Stage == CampusGuideStage.Tutorial)
            {
                if (!playerHit) return false;
                tutorialReturns = Math.Min(3, tutorialReturns + 1);
                return true;
            }
            if (Stage != CampusGuideStage.Rally) return false;
            currentRally++;
            bestRally = Math.Max(bestRally, currentRally);
            if (assistance) assistedContacts++;
            if (currentRally >= 6 || (assistance && assistedContacts >= 6)) rallyComplete = true;
            return true;
        }

        public void Miss()
        {
            currentRally = 0;
            if (Stage == CampusGuideStage.Tutorial || Stage == CampusGuideStage.Rally) failedAttempts++;
        }

        public bool ReadTrainingRecord()
        {
            if (!rallyComplete) return false;
            trainingRecordRead = true;
            return true;
        }

        public bool LinkTime(string answer)
        {
            if (!trainingRecordRead || !photoBackRead || answer != "afternoon") return false;
            afternoonLinked = true;
            return true;
        }
    }

    public static class CampusGuideStore
    {
        private static bool saveBlocked;
        public static string DirectoryPath
        {
            get
            {
                string[] arguments = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(arguments, "-campusSaveDir");
                if (index >= 0 && index + 1 < arguments.Length) return Path.GetFullPath(arguments[index + 1]);
#if UNITY_ANDROID && !UNITY_EDITOR
                return Path.Combine(Application.persistentDataPath, "Guide");
#else
                // Desktop saves stay beside the project or executable, never in AppData.
                return Path.GetFullPath(Path.Combine(Application.dataPath, "../Saves"));
#endif
            }
        }

        public static CampusGuideProgress Load(out string recovery)
        {
            recovery = "";
            saveBlocked = false;
            string file = Path.Combine(DirectoryPath, "guide.json");
            if (!File.Exists(file) && !File.Exists(file + ".backup")) return new CampusGuideProgress();
            foreach (string candidate in new[] {file, file + ".backup"})
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    string json = File.ReadAllText(candidate);
                    if (!json.TrimStart().StartsWith("{")) continue;
                    CampusGuideProgress progress = JsonUtility.FromJson<CampusGuideProgress>(json);
                    if (progress == null || (progress.schemaVersion != 1 && progress.schemaVersion != 2) || !progress.LaterChaptersValid() || progress.tutorialReturns < 0 ||
                        progress.tutorialReturns > 3 || progress.assistedContacts < 0 || progress.failedAttempts < 0 ||
                        progress.bestRally < 0 || (progress.starIdentified && !progress.InvitationComplete) ||
                        (progress.rallyComplete && (!progress.starIdentified || progress.tutorialReturns < 3)) ||
                        (progress.trainingRecordRead && !progress.rallyComplete) ||
                        (progress.afternoonLinked && (!progress.trainingRecordRead || !progress.photoBackRead))) continue;
                    progress.schemaVersion = 2;
                    if (candidate != file) recovery = "已从上一个检查点恢复指南。";
                    return progress;
                }
                catch (Exception error) when (error is IOException || error is ArgumentException || error is UnauthorizedAccessException)
                {
                    recovery = "指南存档暂时无法读取。";
                }
            }
            try
            {
                foreach (string candidate in new[] {file, file + ".backup"})
                    if (File.Exists(candidate)) File.Copy(candidate, candidate + ".unreadable-" + DateTime.UtcNow.Ticks + ".json");
                recovery = "旧存档未能读取，原文件已另存；本次从邀请开始。";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                saveBlocked = true;
                recovery = "旧存档暂时无法读取，原文件保持不变；当前使用临时进度。";
            }
            return new CampusGuideProgress();
        }

        public static bool Save(CampusGuideProgress progress, out string message)
        {
            message = "";
            if (saveBlocked) {message = "原存档尚未恢复，本次进度暂存于当前会话中。"; return false;}
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                string file = Path.Combine(DirectoryPath, "guide.json");
                string temporary = file + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(progress, true));
                if (File.Exists(file)) File.Replace(temporary, file, file + ".backup");
                else File.Move(temporary, file);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is NotSupportedException)
            {
                message = "暂时无法保存；本次游玩的进度仍保留在当前会话中。";
                return false;
            }
        }
    }
}
