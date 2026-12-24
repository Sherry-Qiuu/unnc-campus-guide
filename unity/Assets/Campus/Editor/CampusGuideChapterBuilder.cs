using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Campus.Editor
{
    /// <summary>Scene builder for the Q20-Q60 chapters: activity props, classroom set, finale view analysis and photos.</summary>
    public static partial class CampusGuideBuilder
    {
        private const string FinaleEvidence = "Evidence/finale-check";

        [Serializable] private class ViewCheck
        {
            public string name; public Vector3 position; public float facadeVisible; public int waterSamples; public float distanceToTrent; public float score;
        }

        [Serializable] private class ChapterPlacement
        {
            public Vector3 kitchen, classroom, lab, shop, finaleTable, candidateA, candidateC;
            public ViewCheck[] standpoints;
            public int candidatesTested;
            public bool photoViewVerified;
            public string photoViewRule = "B2 is the lakeside spot near TRENT whose eye-level view sees the most of the TRENT facade (line of sight against the campus colliders) with water in frame. B1/B3 are nearby distractors.";
            public string shopNote = "High Street has no numbered landmark; the shop sits near Student Residences 12 and needs checking against the campus map.";
            public string realWorldNote = "Checked against the 3D campus model only, not against site photos or the paper map. Compare Evidence/finale-check before treating B2 as real.";
            public bool headsetTested;
        }

        private static ChapterPlacement BuildChapters(CampusGuideStory story, Vector3 kitchen)
        {
            CampusWorldData world = story.player.world;
            GameObject holder = new GameObject("Q20-Q60 chapter activities");
            CampusGuideChapters chapters = story.player.gameObject.AddComponent<CampusGuideChapters>();
            CampusInteractor interactor = story.player.gameObject.AddComponent<CampusInteractor>();
            interactor.player = story.player;
            chapters.story = story; story.chapters = chapters;
            chapters.scriptAsset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Campus/Data/guide-chapters.json");
            var placement = new ChapterPlacement {kitchen = kitchen};
            Vector3 booth = new Vector3(3.5f, 2, 4);

            Transform root = Area(holder.transform, "Student Canteen 8 - Q20 kitchen", kitchen);
            chapters.kitchenSign = Booth(root, "Kitchen", "梅老师", Look.Mei);
            BuildKitchen(root, chapters);

            placement.classroom = FindArea(world, 24, new Vector3(4.5f, 2, 5.5f));
            root = Area(holder.transform, "Lord Dearing Building 24 - Q30 open classroom", placement.classroom);
            chapters.classroomDock = Dock("Classroom chapter destination", placement.classroom + Vector3.back * 3.2f);
            BuildClassroom(root, chapters, world);

            placement.lab = FindArea(world, 2, booth);
            root = Area(holder.transform, "PMB 2 - Q40 light table", placement.lab);
            chapters.labSign = Booth(root, "Lab", "唐老师", Look.Tang);
            chapters.labDock = Dock("Lab chapter destination", placement.lab + Vector3.back * 2.8f);
            BuildLab(root, chapters);

            placement.shop = FindArea(world, 12, booth);
            root = Area(holder.transform, "High Street shop - Q50 (location to verify)", placement.shop);
            chapters.shopSign = Booth(root, "Shop", "方叔", Look.Fang);
            chapters.shopDock = Dock("Shop chapter destination", placement.shop + Vector3.back * 2.8f);
            BuildShop(root, chapters);

            BuildFinale(holder.transform, chapters, world, placement);
            chapters.candidateADock = Candidate(holder.transform, world, 6, "候选 A · 图书馆临河步道", true, out placement.candidateA);
            chapters.candidateCDock = Candidate(holder.transform, world, 5, "候选 C · PB 附近公园（38）", false, out placement.candidateC);
            BuildMaps(chapters, world);
            RenderFinalePhotos(chapters);
            return placement;
        }

        // ---------- characters ----------

        private struct Look
        {
            public Color top, bottom, hair, skin; public bool longHair; public float height;
            public static Look Mei => new Look {top = new Color(0.92f, 0.92f, 0.88f), bottom = new Color(0.25f, 0.27f, 0.32f), hair = new Color(0.12f, 0.1f, 0.09f), skin = Skin, longHair = true, height = 1};
            public static Look Shen => new Look {top = new Color(0.36f, 0.44f, 0.70f), bottom = new Color(0.2f, 0.2f, 0.24f), hair = new Color(0.2f, 0.18f, 0.16f), skin = Skin, height = 1.04f};
            public static Look Tang => new Look {top = new Color(0.95f, 0.95f, 0.95f), bottom = new Color(0.22f, 0.3f, 0.32f), hair = new Color(0.1f, 0.09f, 0.08f), skin = Skin, longHair = true, height = 0.98f};
            public static Look Fang => new Look {top = new Color(0.70f, 0.50f, 0.28f), bottom = new Color(0.25f, 0.22f, 0.2f), hair = new Color(0.45f, 0.43f, 0.42f), skin = Skin, height = 1.02f};
            public static Look Zhixia => new Look {top = new Color(0.86f, 0.74f, 0.45f), bottom = new Color(0.32f, 0.36f, 0.48f), hair = new Color(0.14f, 0.1f, 0.08f), skin = Skin, longHair = true, height = 0.98f};
            public static Look Alan => new Look {top = new Color(0.24f, 0.55f, 0.72f), bottom = new Color(0.13f, 0.19f, 0.24f), hair = new Color(0.1f, 0.08f, 0.07f), skin = Skin, height = 1};
            public static Look Student(int seed)
            {
                Color[] tops = {new Color(0.8f, 0.3f, 0.3f), new Color(0.3f, 0.6f, 0.4f), new Color(0.9f, 0.8f, 0.4f), new Color(0.5f, 0.4f, 0.7f), new Color(0.3f, 0.5f, 0.8f), new Color(0.9f, 0.6f, 0.5f)};
                return new Look {top = tops[seed % tops.Length], bottom = new Color(0.2f, 0.22f, 0.28f), hair = new Color(0.08f + seed % 3 * 0.05f, 0.07f, 0.06f), skin = Skin, longHair = seed % 2 == 0, height = 0.96f + seed % 3 * 0.02f};
            }
            private static Color Skin => new Color(0.78f, 0.6f, 0.47f);
        }

        /// <summary>A simple stylised figure: head, hair, torso, arms, legs and shoes. Still placeholder art, not final characters.</summary>
        private static GameObject Character(Transform parent, string name, string label, Look look, Vector3 position, bool seated = false)
        {
            GameObject obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.transform.localPosition = position;
            Transform body = new GameObject("Body").transform; body.SetParent(obj.transform, false); body.localScale = Vector3.one * look.height;
            string key = name.Split(' ')[0];
            Material top = Material("Top" + key, look.top), bottom = Material("Bottom" + key, look.bottom);
            Material hair = Material("Hair" + key, look.hair), skin = Material("ArlanSkin", look.skin), shoe = Material("Grip", new Color(0.12f, 0.13f, 0.15f));
            float hip = seated ? 0.48f : 0.86f;
            Primitive("Torso", PrimitiveType.Capsule, body, new Vector3(0, hip + 0.33f, 0), new Vector3(0.34f, 0.32f, 0.22f), top);
            Primitive("Neck", PrimitiveType.Cylinder, body, new Vector3(0, hip + 0.66f, 0), new Vector3(0.08f, 0.04f, 0.08f), skin);
            Primitive("Head", PrimitiveType.Sphere, body, new Vector3(0, hip + 0.82f, 0), new Vector3(0.22f, 0.26f, 0.23f), skin);
            Primitive("Hair", PrimitiveType.Sphere, body, new Vector3(0, hip + 0.88f, 0.015f), new Vector3(0.235f, 0.18f, 0.24f), hair);
            if (look.longHair) Primitive("Long hair", PrimitiveType.Capsule, body, new Vector3(0, hip + 0.76f, 0.07f), new Vector3(0.2f, 0.14f, 0.09f), hair);
            foreach (float side in new[] {-1f, 1f})
            {
                GameObject arm = Primitive("Arm", PrimitiveType.Capsule, body, new Vector3(side * 0.22f, hip + 0.3f, seated ? -0.08f : 0), new Vector3(0.09f, 0.26f, 0.09f), top);
                arm.transform.localRotation = Quaternion.Euler(seated ? 40 : 0, 0, side * 8);
                Primitive("Hand", PrimitiveType.Sphere, body, new Vector3(side * 0.25f, hip + (seated ? 0.12f : 0.02f), seated ? -0.2f : 0), Vector3.one * 0.07f, skin);
                if (seated)
                {
                    Primitive("Thigh", PrimitiveType.Capsule, body, new Vector3(side * 0.09f, hip - 0.02f, -0.18f), new Vector3(0.12f, 0.2f, 0.12f), bottom).transform.localRotation = Quaternion.Euler(90, 0, 0);
                    Primitive("Shin", PrimitiveType.Capsule, body, new Vector3(side * 0.09f, 0.24f, -0.38f), new Vector3(0.11f, 0.22f, 0.11f), bottom);
                    Primitive("Shoe", PrimitiveType.Cube, body, new Vector3(side * 0.09f, 0.03f, -0.42f), new Vector3(0.1f, 0.06f, 0.2f), shoe);
                }
                else
                {
                    Primitive("Leg", PrimitiveType.Capsule, body, new Vector3(side * 0.09f, 0.44f, 0), new Vector3(0.13f, 0.42f, 0.13f), bottom);
                    Primitive("Shoe", PrimitiveType.Cube, body, new Vector3(side * 0.09f, 0.03f, -0.04f), new Vector3(0.11f, 0.06f, 0.22f), shoe);
                }
            }
            CombineVisuals(obj.transform, key + "Body");
            if (!string.IsNullOrEmpty(label)) Label(obj.transform, "Name", label, new Vector3(0, (hip + 1.15f) * look.height, 0), 1.2f);
            return obj;
        }

        private static Text Booth(Transform root, string prefix, string person, Look look)
        {
            Material wood = Material("WelcomeWood", new Color(0.36f, 0.22f, 0.12f));
            Primitive(prefix + " activity table", PrimitiveType.Cube, root, new Vector3(0, 0.82f, 0), new Vector3(2.4f, 0.10f, 0.9f), wood);
            foreach (float x in new[] {-1.0f, 1.0f}) foreach (float z in new[] {-0.32f, 0.32f})
                Primitive("Table leg", PrimitiveType.Cube, root, new Vector3(x, 0.4f, z), new Vector3(0.08f, 0.8f, 0.08f), wood);
            Primitive(prefix + " notice", PrimitiveType.Cube, root, new Vector3(0, 2.1f, 0.9f), new Vector3(3.3f, 1.15f, 0.08f), Material("Notice", new Color(0.05f, 0.12f, 0.14f)));
            CombineVisuals(root, prefix);
            Character(root, prefix + " host - fictional", person, look, new Vector3(1.6f, 0, 0.5f));
            return Label(root, prefix + " status", prefix, new Vector3(0, 2.1f, 0.85f), 3.0f);
        }

        /// <summary>A usable prop: visible primitive with a trigger collider, so it never blocks walking.</summary>
        private static CampusInteractable Prop(string label, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, bool caption = true)
        {
            GameObject obj = Primitive(label, type, parent, position, scale, material, true);
            Collider collider = obj.GetComponent<Collider>(); collider.isTrigger = true;
            CampusInteractable prop = obj.AddComponent<CampusInteractable>(); prop.label = label;
            if (caption) Label(parent, label + " caption", label, position + Vector3.up * (scale.y * 0.5f + 0.2f), 1.0f);
            return prop;
        }

        private static GameObject Group(Transform parent, string name, Vector3 position)
        {
            GameObject obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.transform.localPosition = position;
            return obj;
        }

        // ---------- Q20 kitchen ----------

        private static void BuildKitchen(Transform root, CampusGuideChapters chapters)
        {
            Material steel = Material("Steel", new Color(0.62f, 0.64f, 0.66f));
            chapters.recipeCard = Prop("配方卡", PrimitiveType.Cube, root, new Vector3(-0.2f, 0.88f, 0.3f), new Vector3(0.22f, 0.01f, 0.15f), Material("Paper", new Color(0.87f, 0.83f, 0.66f)));
            (string name, PrimitiveType type, Vector3 scale, Color color)[] food =
            {
                ("番茄", PrimitiveType.Sphere, Vector3.one * 0.08f, new Color(0.86f, 0.2f, 0.15f)),
                ("绿叶菜", PrimitiveType.Cube, new Vector3(0.11f, 0.03f, 0.08f), new Color(0.25f, 0.65f, 0.25f)),
                ("面条", PrimitiveType.Cube, new Vector3(0.12f, 0.03f, 0.06f), new Color(0.95f, 0.85f, 0.5f)),
                ("辣椒", PrimitiveType.Capsule, new Vector3(0.03f, 0.05f, 0.03f), new Color(0.75f, 0.05f, 0.05f)),
                ("糖", PrimitiveType.Cube, Vector3.one * 0.06f, new Color(0.97f, 0.97f, 0.97f)),
                ("鸡蛋", PrimitiveType.Sphere, new Vector3(0.05f, 0.065f, 0.05f), new Color(0.98f, 0.94f, 0.85f)),
            };
            for (int i = 0; i < food.Length; i++)
                chapters.ingredientProps[i] = Prop(food[i].name, food[i].type, root, new Vector3(-1.0f + i * 0.17f, 0.92f, -0.3f), food[i].scale, Material("Food" + i, food[i].color));
            chapters.stationProps[0] = Prop("水槽", PrimitiveType.Cube, root, new Vector3(-0.85f, 0.9f, 0.15f), new Vector3(0.38f, 0.07f, 0.3f), steel);
            Primitive("Sink water", PrimitiveType.Cube, root, new Vector3(-0.85f, 0.935f, 0.15f), new Vector3(0.3f, 0.005f, 0.22f), Material("Water", new Color(0.3f, 0.55f, 0.75f)));
            chapters.stationProps[1] = Prop("砧板", PrimitiveType.Cube, root, new Vector3(-0.35f, 0.885f, 0.12f), new Vector3(0.34f, 0.025f, 0.24f), Material("Board", new Color(0.72f, 0.55f, 0.35f)));
            chapters.stationProps[2] = Prop("灶台", PrimitiveType.Cube, root, new Vector3(0.35f, 0.89f, 0.15f), new Vector3(0.42f, 0.04f, 0.36f), Material("Stove", new Color(0.1f, 0.1f, 0.11f)));
            GameObject glow = Primitive("Stove ring glow", PrimitiveType.Cylinder, root, new Vector3(0.35f, 0.912f, 0.15f), new Vector3(0.26f, 0.003f, 0.26f), Material("StoveGlow", new Color(1f, 0.35f, 0.1f)));
            chapters.stoveGlow = glow.GetComponent<Renderer>(); chapters.stoveGlow.enabled = false;
            GameObject pot = Primitive("Pot", PrimitiveType.Cylinder, root, new Vector3(0.35f, 0.97f, 0.15f), new Vector3(0.28f, 0.07f, 0.28f), steel);
            chapters.pot = pot.transform;
            chapters.stationProps[3] = Prop("汤碗", PrimitiveType.Cylinder, root, new Vector3(0.85f, 0.9f, 0.1f), new Vector3(0.18f, 0.035f, 0.18f), Material("Bowl", new Color(0.96f, 0.95f, 0.9f)));
        }

        // ---------- Q30 classroom ----------

        private static void BuildClassroom(Transform root, CampusGuideChapters chapters, CampusWorldData world)
        {
            Material wood = Material("DeskWood", new Color(0.62f, 0.45f, 0.28f));
            Material metal = Material("Grip", new Color(0.12f, 0.13f, 0.15f));
            Primitive("Classroom floor", PrimitiveType.Cube, root, new Vector3(0, 0.01f, 0.2f), new Vector3(6.4f, 0.02f, 7.6f), Material("ClassFloor", new Color(0.55f, 0.5f, 0.45f)));
            foreach (float x in new[] {-3.2f, 3.2f})
                Primitive("Low partition", PrimitiveType.Cube, root, new Vector3(x, 0.6f, 0.2f), new Vector3(0.08f, 1.2f, 7.6f), Material("Partition", new Color(0.82f, 0.8f, 0.74f)));
            Primitive("Board frame", PrimitiveType.Cube, root, new Vector3(0, 1.7f, 3.55f), new Vector3(4.6f, 1.8f, 0.1f), Material("BoardFrame", new Color(0.35f, 0.25f, 0.18f)));
            Primitive("Lectern", PrimitiveType.Cube, root, new Vector3(1.9f, 0.55f, 2.6f), new Vector3(0.6f, 1.1f, 0.45f), wood);
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++)
                {
                    Vector3 desk = new Vector3(-1.6f + column * 1.6f, 0, 1.3f - row * 1.3f);
                    Primitive("Desk", PrimitiveType.Cube, root, desk + new Vector3(0, 0.74f, 0), new Vector3(1.1f, 0.05f, 0.5f), wood);
                    foreach (float x in new[] {-0.5f, 0.5f})
                        Primitive("Desk leg", PrimitiveType.Cube, root, desk + new Vector3(x, 0.37f, 0), new Vector3(0.05f, 0.72f, 0.4f), metal);
                    Primitive("Chair", PrimitiveType.Cube, root, desk + new Vector3(0, 0.45f, -0.5f), new Vector3(0.45f, 0.05f, 0.4f), metal);
                }
            CombineVisuals(root, "Classroom");
            // The board stays a separate prop so the player can point at it.
            chapters.blackboard = Prop("黑板", PrimitiveType.Cube, root, new Vector3(0, 1.7f, 3.48f), new Vector3(4.3f, 1.5f, 0.04f), Material("Blackboard", new Color(0.1f, 0.22f, 0.17f)), false);
            Label(root, "Old map title", "旧学生导览图（五年前）", new Vector3(-1.05f, 2.5f, 3.42f), 1.6f);
            Label(root, "New map title", "本次开放周地图（今年）", new Vector3(1.05f, 2.5f, 3.42f), 1.6f);
            chapters.classroomSign = Label(root, "Classroom status", "新教学楼 DB · 24", new Vector3(0, 4.2f, 3.5f), 4.0f);
            Transform ring = Group(root, "Hand-raise ring", new Vector3(0, 3.25f, 3.45f)).transform;
            ring.localPosition = new Vector3(0, 3.25f, 3.45f);
            for (int i = 0; i < 30; i++)
            {
                float phase = i / 10f, angle = phase / 3f * Mathf.PI * 2;
                int zone = CampusGuideProgress.HandTiming(phase + 0.05f);
                Material color = Material(zone == 2 ? "RingPrecise" : zone == 1 ? "RingWide" : "RingIdle",
                    zone == 2 ? new Color(1f, 0.55f, 0.1f) : zone == 1 ? new Color(1f, 0.9f, 0.3f) : new Color(0.4f, 0.45f, 0.45f));
                Primitive("Ring tick", PrimitiveType.Cube, ring, new Vector3(Mathf.Sin(angle) * 0.55f, Mathf.Cos(angle) * 0.55f, 0), Vector3.one * 0.07f, color);
            }
            CombineVisuals(ring, "HandRing");
            chapters.handRingCenter = ring;
            GameObject marker = Primitive("Ring marker", PrimitiveType.Sphere, root, ring.localPosition + Vector3.up * 0.55f, Vector3.one * 0.13f, Material("RingMarker", Color.white));
            chapters.handRingMarker = marker.transform; marker.SetActive(false);
            Character(root, "Shen - fictional teacher", "沈老师", Look.Shen, new Vector3(1.9f, 0, 3.0f));
            int seed = 0;
            foreach (Vector3 seat in new[] {new Vector3(-1.6f, 0, 0.8f), new Vector3(1.6f, 0, 0.8f), new Vector3(0, 0, -0.5f), new Vector3(-1.6f, 0, -1.8f), new Vector3(1.6f, 0, -0.5f)})
            {
                GameObject student = Character(root, "Student" + seed + " - fictional", null, Look.Student(seed), seat, true);
                student.transform.localRotation = Quaternion.Euler(0, 180, 0);
                seed++;
            }
        }

        /// <summary>Puts the campus map on the board: the current map on the right and an aged copy with the old route on the left.</summary>
        private static void BuildMaps(CampusGuideChapters chapters, CampusWorldData world)
        {
            Texture2D map = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Campus/Textures/campus-map.jpg");
            if (!map) return;
            Transform board = chapters.blackboard.transform.parent;
            Texture2D source = ReadableCopy(map, 1024);
            Vector2 Uv(int number) {CampusLandmark mark = world.landmarks.First(item => item.id == number); return new Vector2((mark.x + world.width / 2) / world.width, 1 - (mark.z + world.depth / 2) / world.depth);}
            Texture2D oldMap = Object.Instantiate(source);
            for (int y = 0; y < oldMap.height; y++) for (int x = 0; x < oldMap.width; x++)
            {
                Color c = oldMap.GetPixel(x, y); float grey = c.grayscale;
                oldMap.SetPixel(x, y, Color.Lerp(c, new Color(grey * 1.05f, grey * 0.92f, grey * 0.72f), 0.75f));
            }
            DrawRoute(oldMap, new[] {Uv(6), Uv(5), Uv(1)}, new Color(0.85f, 0.35f, 0.1f));
            Texture2D newMap = Object.Instantiate(source);
            DrawRoute(newMap, new[] {Uv(6), Vector2.Lerp(Uv(6), Uv(5), 0.6f) + new Vector2(0.03f, 0), Uv(5) + new Vector2(0.05f, -0.02f), Uv(1)}, new Color(0.1f, 0.7f, 0.3f));
            Texture2D overlay = Object.Instantiate(newMap);
            DrawRoute(overlay, new[] {Uv(6), Uv(5), Uv(1)}, new Color(0.85f, 0.35f, 0.1f));
            Material Save(string name, Texture2D texture)
            {
                texture.Apply();
                string path = Generated + "/" + name + ".png";
                File.WriteAllBytes(path, texture.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                Material material = Material(name, Color.white);
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                return material;
            }
            Primitive("Old map E03B", PrimitiveType.Quad, board, new Vector3(-1.05f, 1.65f, 3.455f), new Vector3(1.6f, 1.15f, 1), Save("OldGuideMap", oldMap));
            Primitive("Modern map E03C", PrimitiveType.Quad, board, new Vector3(1.05f, 1.65f, 3.455f), new Vector3(1.6f, 1.15f, 1), Save("ModernGuideMap", newMap));
            GameObject overlayQuad = Primitive("Projected overlay", PrimitiveType.Quad, board, new Vector3(1.05f, 1.65f, 3.45f), new Vector3(1.6f, 1.15f, 1), Save("OverlayGuideMap", overlay));
            chapters.mapOverlay = overlayQuad; overlayQuad.SetActive(false);
        }

        private static Texture2D ReadableCopy(Texture2D texture, int size)
        {
            RenderTexture target = RenderTexture.GetTemporary(size, size * texture.height / texture.width, 0);
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            Texture2D copy = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            copy.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); copy.Apply();
            RenderTexture.active = null; RenderTexture.ReleaseTemporary(target);
            return copy;
        }

        private static void DrawRoute(Texture2D texture, Vector2[] points, Color color)
        {
            for (int i = 0; i + 1 < points.Length; i++)
                for (float t = 0; t <= 1; t += 0.002f)
                {
                    Vector2 p = Vector2.Lerp(points[i], points[i + 1], t);
                    int cx = Mathf.RoundToInt(p.x * texture.width), cy = Mathf.RoundToInt(p.y * texture.height);
                    for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++)
                        if (cx + dx >= 0 && cx + dx < texture.width && cy + dy >= 0 && cy + dy < texture.height) texture.SetPixel(cx + dx, cy + dy, color);
                }
            foreach (Vector2 p in new[] {points[0], points[points.Length - 1]})
                for (int dy = -9; dy <= 9; dy++) for (int dx = -9; dx <= 9; dx++)
                    if (dx * dx + dy * dy <= 81)
                    {
                        int x = Mathf.RoundToInt(p.x * texture.width) + dx, y = Mathf.RoundToInt(p.y * texture.height) + dy;
                        if (x >= 0 && x < texture.width && y >= 0 && y < texture.height) texture.SetPixel(x, y, color);
                    }
        }

        // ---------- Q40 lab ----------

        private static void BuildLab(Transform root, CampusGuideChapters chapters)
        {
            Primitive("Light table", PrimitiveType.Cube, root, new Vector3(0, 0.885f, 0), new Vector3(1.0f, 0.03f, 0.62f), Material("LightTable", new Color(0.75f, 0.78f, 0.8f)));
            Vector3[] calibration = {new Vector3(-0.25f, 0, 0.1f), new Vector3(0.22f, 0, -0.12f), new Vector3(0.05f, 0, 0.16f)};
            foreach (Vector3 point in calibration)
                Primitive("Calibration point", PrimitiveType.Cylinder, root, point + Vector3.up * 0.902f, new Vector3(0.06f, 0.002f, 0.06f), Material("Calibration", new Color(0.15f, 0.15f, 0.2f)));
            chapters.projectorLight = Primitive("Projector glow", PrimitiveType.Cube, root, new Vector3(0, 0.9015f, 0), new Vector3(0.96f, 0.001f, 0.58f), Material("ProjectorGlow", new Color(1f, 0.97f, 0.85f)));
            chapters.projectorLight.SetActive(false);
            chapters.projectorSwitch = Prop("投影开关", PrimitiveType.Cube, root, new Vector3(0.62f, 0.92f, -0.28f), new Vector3(0.08f, 0.05f, 0.08f), Material("Switch", new Color(0.85f, 0.25f, 0.2f)));
            Color[] colors = {new Color(0.35f, 0.55f, 0.95f), new Color(0.35f, 0.85f, 0.45f), new Color(0.95f, 0.62f, 0.25f)};
            for (int i = 0; i < 3; i++)
            {
                GameObject layer = Group(root, "Transparent layer " + "ABC"[i], new Vector3(0, 0.9f + i * 0.012f, 0));
                Material ink = Material("Layer" + "ABC"[i], colors[i]);
                foreach (float x in new[] {-0.4f, 0.4f}) Primitive("Frame", PrimitiveType.Cube, layer.transform, new Vector3(x, 0, 0), new Vector3(0.01f, 0.003f, 0.5f), ink);
                foreach (float z in new[] {-0.25f, 0.25f}) Primitive("Frame", PrimitiveType.Cube, layer.transform, new Vector3(0, 0, z), new Vector3(0.81f, 0.003f, 0.01f), ink);
                if (i == 0)
                {
                    foreach (Vector3 point in calibration) Primitive("Building outline", PrimitiveType.Cube, layer.transform, point, new Vector3(0.08f, 0.004f, 0.06f), ink);
                    Primitive("North arrow", PrimitiveType.Cube, layer.transform, new Vector3(0.33f, 0, 0.17f), new Vector3(0.012f, 0.004f, 0.1f), ink);
                }
                else if (i == 1)
                {
                    Segment(layer.transform, calibration[0], calibration[2], ink);
                    Segment(layer.transform, calibration[2], calibration[1], ink);
                    Segment(layer.transform, calibration[0], calibration[0] + new Vector3(0.1f, 0, -0.25f), ink);
                }
                else
                {
                    Segment(layer.transform, calibration[0], calibration[2] + new Vector3(0.02f, 0, -0.02f), ink);
                    Segment(layer.transform, calibration[2] + new Vector3(0.02f, 0, -0.02f), calibration[1] + new Vector3(0.08f, 0, 0.0f), ink);
                    Primitive("Water stop icon", PrimitiveType.Cylinder, layer.transform, calibration[1] + new Vector3(0.08f, 0, 0), new Vector3(0.05f, 0.003f, 0.05f), Material("WaterIcon", new Color(0.2f, 0.45f, 0.95f)));
                    Primitive("Start mark", PrimitiveType.Cube, layer.transform, calibration[0], new Vector3(0.04f, 0.004f, 0.04f), ink);
                }
                CombineVisuals(layer.transform, "Layer" + "ABC"[i]);
                BoxCollider grab = layer.AddComponent<BoxCollider>(); grab.isTrigger = true; grab.size = new Vector3(0.82f, 0.02f, 0.52f);
                CampusInteractable prop = layer.AddComponent<CampusInteractable>(); prop.label = "透明片 " + "ABC"[i]; prop.draggable = true;
                chapters.layerVisuals[i] = layer.transform;
            }
            Label(root, "Layer tray caption", "透明片 A · B · C", new Vector3(0, 1.15f, 0.25f), 0.8f);
        }

        private static void Segment(Transform parent, Vector3 from, Vector3 to, Material material)
        {
            GameObject line = Primitive("Route segment", PrimitiveType.Cube, parent, (from + to) / 2, new Vector3(0.012f, 0.004f, Vector3.Distance(from, to)), material);
            line.transform.localRotation = Quaternion.LookRotation(to - from);
        }

        // ---------- Q50 shop ----------

        private static void BuildShop(Transform root, CampusGuideChapters chapters)
        {
            Material shelf = Material("Shelf", new Color(0.8f, 0.8f, 0.78f));
            foreach (float x in new[] {-2.5f, 2.5f})
            {
                Primitive("Shelf back", PrimitiveType.Cube, root, new Vector3(x, 0.8f, 0.3f), new Vector3(1.3f, 1.6f, 0.05f), shelf);
                foreach (float y in new[] {0.5f, 0.95f, 1.4f}) Primitive("Shelf board", PrimitiveType.Cube, root, new Vector3(x, y, 0.1f), new Vector3(1.3f, 0.03f, 0.4f), shelf);
            }
            CombineVisuals(root, "ShopShelves");
            (string name, PrimitiveType type, Vector3 scale, Color color)[] goods =
            {
                ("无糖茶", PrimitiveType.Cylinder, new Vector3(0.07f, 0.11f, 0.07f), new Color(0.55f, 0.35f, 0.15f)),
                ("纯水", PrimitiveType.Cylinder, new Vector3(0.07f, 0.11f, 0.07f), new Color(0.65f, 0.85f, 0.95f)),
                ("果汁", PrimitiveType.Cylinder, new Vector3(0.07f, 0.11f, 0.07f), new Color(0.98f, 0.6f, 0.15f)),
                ("纸杯（6只/包）", PrimitiveType.Cylinder, new Vector3(0.09f, 0.08f, 0.09f), new Color(0.95f, 0.95f, 0.92f)),
                ("餐巾", PrimitiveType.Cube, new Vector3(0.14f, 0.05f, 0.14f), new Color(0.98f, 0.98f, 0.98f)),
                ("小野餐垫", PrimitiveType.Capsule, new Vector3(0.09f, 0.2f, 0.09f), new Color(0.85f, 0.3f, 0.3f)),
                ("装饰贴纸", PrimitiveType.Cube, new Vector3(0.12f, 0.01f, 0.09f), new Color(0.6f, 0.4f, 0.85f)),
            };
            for (int i = 0; i < goods.Length; i++)
            {
                bool drink = i < 3;
                Vector3 spot = drink ? new Vector3(-2.9f + i * 0.4f, 1.06f, 0.1f) : new Vector3(2.05f + (i - 3) * 0.3f, 0.6f + (i == 5 ? 0.06f : 0), 0.1f);
                CampusInteractable prop = Prop(goods[i].name + " " + CampusGuideProgress.ShopPrices[i], goods[i].type, root, spot, goods[i].scale, Material("Goods" + i, goods[i].color));
                if (i == 5) prop.transform.localRotation = Quaternion.Euler(0, 0, 90);
                chapters.shopProps[i] = prop;
            }
            chapters.basketProp = Prop("购物篮", PrimitiveType.Cube, root, new Vector3(-0.55f, 0.95f, -0.1f), new Vector3(0.45f, 0.12f, 0.3f), Material("Basket", new Color(0.2f, 0.55f, 0.85f)));
            chapters.registerProp = Prop("收银台", PrimitiveType.Cube, root, new Vector3(0.65f, 0.98f, 0.05f), new Vector3(0.35f, 0.2f, 0.3f), Material("Register", new Color(0.15f, 0.15f, 0.17f)));
            chapters.orderBook = Prop("活动账本", PrimitiveType.Cube, root, new Vector3(0.05f, 0.885f, 0.25f), new Vector3(0.25f, 0.03f, 0.18f), Material("Ledger", new Color(0.45f, 0.2f, 0.15f)));
        }

        // ---------- Q60 finale ----------

        private sealed class Footprint
        {
            public Vector2[] points; public Vector3 centre;
            public bool Holds(Vector3 point, float margin)
            {
                Vector2 flat = new Vector2(point.x, point.z);
                if (CampusWorldData.Contains(flat, points)) return true;
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 a = points[i], b = points[(i + 1) % points.Length], ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(flat - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
                    if ((a + ab * t - flat).sqrMagnitude <= margin * margin) return true;
                }
                return false;
            }
            public float HalfWidth(Vector3 side) => points.Max(item => Mathf.Abs(Vector2.Dot(item - new Vector2(centre.x, centre.z), new Vector2(side.x, side.z))));
            public float Distance(Vector3 point) => points.Min(item => Vector2.Distance(item, new Vector2(point.x, point.z)));
        }

        private static Footprint TrentFootprint(CampusWorldData world)
        {
            Vector3 trent = LandmarkPoint(world, 1);
            Vector2 flat = new Vector2(trent.x, trent.z);
            Vector2 Centre(CampusPolygon item) => new Vector2(item.points.Average(point => point.x), item.points.Average(point => point.y));
            CampusPolygon outline = buildings.FirstOrDefault(item => CampusWorldData.Contains(flat, item.points)) ??
                buildings.OrderBy(item => (Centre(item) - flat).sqrMagnitude).First();
            Vector2 centre = Centre(outline);
            return new Footprint {points = outline.points, centre = new Vector3(centre.x, trent.y, centre.y)};
        }

        private static bool Level(Vector3 point, out float height)
        {
            height = 0;
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (Vector3 offset in new[] {Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back})
            {
                if (!Physics.Raycast(point + offset + Vector3.up * 8, Vector3.down, out RaycastHit hit, 20, 1 << 8)) return false;
                min = Mathf.Min(min, hit.point.y); max = Mathf.Max(max, hit.point.y);
            }
            height = max;
            return max - min < 0.3f;
        }

        /// <summary>Measures what an eye at this spot sees: share of TRENT facade samples in line of sight, and visible water samples.</summary>
        private static ViewCheck Measure(CampusWorldData world, Footprint trent, Vector3 ground, string name, bool logHits = false)
        {
            Vector3 eye = ground + Vector3.up * 1.5f;
            Vector3 toward = trent.centre - eye; toward.y = 0;
            float distance = trent.Distance(eye); toward.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, toward);
            float halfWidth = trent.HalfWidth(side);
            int seen = 0, total = 0;
            foreach (float across in new[] {-0.5f, -0.25f, 0f, 0.25f, 0.5f})
                foreach (float height in new[] {4f, 9f, 15f})
                {
                    Vector3 target = trent.centre + side * across * halfWidth;
                    target.y = ground.y + height;
                    total++;
                    if (Physics.Raycast(eye, target - eye, out RaycastHit hit, Vector3.Distance(eye, target) + 80f, 1 << 9))
                    {
                        if (trent.Holds(hit.point, 2.5f)) seen++;
                        else if (logHits) Debug.Log("CAMPUS_FINALE_RAY " + name + " blocked at " + hit.point + " (" + Vector2.Distance(new Vector2(hit.point.x, hit.point.z), new Vector2(eye.x, eye.z)).ToString("0") + " m away)");
                    }
                    else if (logHits) Debug.Log("CAMPUS_FINALE_RAY " + name + " hit nothing toward " + target);
                }
            int water = 0;
            for (float angle = -25; angle <= 25; angle += 5)
                for (float step = 6; step < Mathf.Min(70, distance); step += 3)
                {
                    Vector3 sample = ground + Quaternion.Euler(0, angle, 0) * toward * step;
                    if (world.IsDryOrBridge(sample)) continue;
                    Vector3 surface = new Vector3(sample.x, ground.y - 0.2f, sample.z);
                    if (!Physics.Linecast(eye, surface, 1 << 9)) water++;
                }
            float facade = seen / (float)total;
            float score = facade * 2 + Mathf.Min(water, 20) / 20f - (distance < 25 ? (25 - distance) / 25 : 0) - (distance > 110 ? (distance - 110) / 60 : 0);
            return new ViewCheck {name = name, position = ground, facadeVisible = facade, waterSamples = water, distanceToTrent = distance, score = score};
        }

        private static void BuildFinale(Transform holder, CampusGuideChapters chapters, CampusWorldData world, ChapterPlacement placement)
        {
            Footprint trent = TrentFootprint(world);
            Vector3 trentPoint = LandmarkPoint(world, 1);
            var checks = new List<ViewCheck>();
            foreach (float radius in new[] {24f, 32f, 40f, 50f, 60f, 72f, 86f, 100f})
                for (int angle = 0; angle < 360; angle += 10)
                {
                    float radians = angle * Mathf.Deg2Rad;
                    Vector3 candidate = trentPoint + new Vector3(Mathf.Sin(radians), 0, Mathf.Cos(radians)) * radius;
                    if (Mathf.Abs(candidate.x) > world.width / 2 - 2 || Mathf.Abs(candidate.z) > world.depth / 2 - 2) continue;
                    if (!world.IsDryOrBridge(candidate) || !NearWater(world, candidate)) continue;
                    if (buildings.Any(building => CampusWorldData.Contains(new Vector2(candidate.x, candidate.z), building.points))) continue;
                    if (trees.Any(tree => Mathf.Abs(tree.x - candidate.x) < 1 + tree.w && Mathf.Abs(tree.z - candidate.z) < 1 + tree.w)) continue;
                    if (!Level(candidate, out float height)) continue;
                    candidate.y = height;
                    if (Physics.CheckBox(candidate + Vector3.up, new Vector3(0.6f, 0.8f, 0.6f), Quaternion.identity, 1 << 9)) continue;
                    checks.Add(Measure(world, trent, candidate, "candidate"));
                }
            placement.candidatesTested = checks.Count;
            if (checks.Count == 0) throw new InvalidOperationException("No lakeside standing spot near TRENT passed the ground checks.");
            ViewCheck best = checks.OrderByDescending(item => item.score).First();
            chapters.photoViewVerified = best.facadeVisible >= 0.5f && best.waterSamples >= 4;
            if (!chapters.photoViewVerified) Debug.LogWarning("CAMPUS_FINALE_VIEW_UNVERIFIED: best spot sees " + best.facadeVisible + " of TRENT and " + best.waterSamples + " water samples.");
            Vector3 b2 = best.position;
            Vector3 aim = trent.centre - b2; aim.y = 0; aim.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, aim);
            ViewCheck Side(float sign, string name)
            {
                foreach (float distance in new[] {7f, 9f, 5.5f, 11f})
                    foreach (float back in new[] {1f, 0f, 2.5f})
                    {
                        Vector3 spot = b2 + right * sign * distance - aim * back;
                        if (!world.IsDryOrBridge(spot) || !Level(spot, out float height)) continue;
                        spot.y = height;
                        if (Physics.CheckBox(spot + Vector3.up, new Vector3(0.6f, 0.8f, 0.6f), Quaternion.identity, 1 << 9)) continue;
                        return Measure(world, trent, spot, name);
                    }
                return Measure(world, trent, b2 + right * sign * 3f, name);
            }
            Debug.Log("CAMPUS_FINALE_TRENT footprint centre=" + trent.centre + " corners=" + trent.points.Length + " landmark=" + trentPoint + " B2=" + best.position + " facade=" + best.facadeVisible);
            Measure(world, trent, best.position, "B2-diagnostic", true);
            ViewCheck[] stands = {Side(-1, "B1"), best, Side(1, "B3")};
            best.name = "B2";
            placement.standpoints = stands;
            placement.photoViewVerified = chapters.photoViewVerified;

            // Foreground: the bench and table sit along the photo direction, so the old view has them in front of the facade.
            // The table must stand on dry, level ground between B2 and the facade; try nearer spots, then the side.
            Vector3 table = b2 + aim * 3f;
            foreach (Vector3 option in new[] {b2 + aim * 4.5f, b2 + aim * 3.5f, b2 + aim * 2.5f, b2 + aim * 3f + right * 2f, b2 + aim * 3f - right * 2f})
                if (world.IsDryOrBridge(option) && Level(option, out float tableHeight)) {table = new Vector3(option.x, tableHeight, option.z); break;}
            placement.finaleTable = table;
            Transform root = Area(holder, "TRENT 1 lakeside - Q60 finale", table);
            root.rotation = Quaternion.LookRotation(aim, Vector3.up);
            BuildPicnic(root);
            chapters.finaleSign = Label(root, "Finale status", "最后一站", new Vector3(3.2f, 2.0f, 0.1f), 3.0f);
            chapters.photoPosition = b2; chapters.photoForward = aim; chapters.photoFieldOfView = 50;
            for (int i = 0; i < 3; i++)
            {
                Transform stand = Dock("Camera standpoint " + stands[i].name, stands[i].position);
                Vector3 toward = table - stands[i].position; toward.y = 0;
                stand.rotation = Quaternion.LookRotation(toward.normalized, Vector3.up);
                Primitive("Standpoint marker", PrimitiveType.Cylinder, stand, new Vector3(0, 0.02f, 0), new Vector3(0.6f, 0.01f, 0.6f), Material("Standpoint", new Color(0.95f, 0.85f, 0.35f)));
                Label(stand, "Standpoint label", stands[i].name, new Vector3(0, 1.2f, 0), 0.8f);
                chapters.standpoints[i] = stand;
            }
            Vector3 dock = b2 - aim * 3f + right * 2f;
            chapters.finaleDock = Dock("Finale destination", SafeGround(world, dock) && Level(dock, out float dockHeight) ? new Vector3(dock.x, dockHeight, dock.z) : b2);
            chapters.finaleDock.rotation = Quaternion.LookRotation(aim, Vector3.up);
            chapters.partyItems = PartyItems(root);
            string[] supplies = {"野餐垫（购物袋）", "餐具与饮品（购物袋）", "保温盒", "指南", "定时相机"};
            Vector3[] spots = {new Vector3(-1.6f, 0.15f, -0.6f), new Vector3(-1.2f, 0.15f, -0.9f), new Vector3(1.5f, 0.2f, -0.7f), new Vector3(0.4f, 0.5f, -1.5f), new Vector3(1.0f, 0.15f, -2.4f)};
            for (int i = 0; i < 5; i++)
                chapters.partyProps[i] = Prop(supplies[i], PrimitiveType.Cube, root, spots[i], new Vector3(0.3f, 0.3f, 0.22f), Material("Supply" + i, new Color(0.9f - i * 0.1f, 0.7f, 0.4f + i * 0.1f)));
            Transform tripodHead = Group(root, "Timer camera viewpoint", new Vector3(0.6f, 1.35f, -3.6f)).transform;
            tripodHead.localRotation = Quaternion.LookRotation(new Vector3(-0.6f, -0.45f, 3.6f));
            chapters.newPhotoCamera = tripodHead;
            chapters.zhixia = Character(root, "Zhixia - fictional guide editor", "知夏", Look.Zhixia, new Vector3(0.9f, 0, 0.75f));
            chapters.zhixia.SetActive(false);
            chapters.alanAtParty = Character(root, "AlanParty - fictional partner", "阿岚", Look.Alan, new Vector3(-0.9f, 0, 0.75f));
            chapters.alanAtParty.SetActive(false);
            chapters.playerStandIn = Character(root, "PlayerStandIn - you", null, Look.Student(4), new Vector3(0, 0, 0.8f));
            chapters.playerStandIn.SetActive(false);
        }

        private static void BuildPicnic(Transform root)
        {
            Material wood = Material("WelcomeWood", new Color(0.36f, 0.22f, 0.12f));
            Primitive("Movable picnic table", PrimitiveType.Cube, root, new Vector3(0, 0.75f, 0), new Vector3(1.8f, 0.08f, 0.9f), wood);
            foreach (float x in new[] {-0.75f, 0.75f}) foreach (float z in new[] {-0.35f, 0.35f})
                Primitive("Table leg", PrimitiveType.Cube, root, new Vector3(x, 0.37f, z), new Vector3(0.07f, 0.74f, 0.07f), wood);
            Primitive("Foreground bench", PrimitiveType.Cube, root, new Vector3(0, 0.45f, -1.5f), new Vector3(1.8f, 0.07f, 0.4f), wood);
            foreach (float x in new[] {-0.8f, 0.8f})
                Primitive("Bench leg", PrimitiveType.Cube, root, new Vector3(x, 0.22f, -1.5f), new Vector3(0.07f, 0.44f, 0.35f), wood);
            Primitive("Finale notice", PrimitiveType.Cube, root, new Vector3(3.2f, 2.0f, 0.15f), new Vector3(3.3f, 1.1f, 0.08f), Material("Notice", new Color(0.05f, 0.12f, 0.14f)));
            CombineVisuals(root, "Finale");
        }

        private static GameObject[] PartyItems(Transform root)
        {
            GameObject Hidden(string name) {GameObject obj = new GameObject(name); obj.transform.SetParent(root, false); obj.SetActive(false); return obj;}
            GameObject mat = Hidden("Picnic mat on table");
            Primitive("Mat", PrimitiveType.Cube, mat.transform, new Vector3(0, 0.8f, 0), new Vector3(1.6f, 0.01f, 0.8f), Material("PicnicMat", new Color(0.85f, 0.3f, 0.3f)));
            GameObject cups = Hidden("Tableware and drinks");
            for (int i = 0; i < 3; i++)
            {
                Primitive("Cup", PrimitiveType.Cylinder, cups.transform, new Vector3(-0.5f + i * 0.5f, 0.85f, -0.25f), new Vector3(0.07f, 0.05f, 0.07f), Material("Paper", new Color(0.87f, 0.83f, 0.66f)));
                Primitive("Drink", PrimitiveType.Cylinder, cups.transform, new Vector3(-0.4f + i * 0.5f, 0.9f, -0.25f), new Vector3(0.06f, 0.1f, 0.06f), Material("Drink", new Color(0.4f, 0.65f, 0.5f)));
            }
            GameObject box = Hidden("Noodles from the kitchen");
            Primitive("Box", PrimitiveType.Cube, box.transform, new Vector3(0, 0.88f, 0.1f), new Vector3(0.4f, 0.16f, 0.3f), Material("FoodBox", new Color(0.9f, 0.6f, 0.2f)));
            foreach (float x in new[] {-0.45f, 0.45f})
                Primitive("Noodle bowl", PrimitiveType.Cylinder, box.transform, new Vector3(x, 0.84f, 0.15f), new Vector3(0.16f, 0.03f, 0.16f), Material("Bowl", new Color(0.96f, 0.95f, 0.9f)));
            GameObject guide = Hidden("Guide on table");
            Primitive("Guide", PrimitiveType.Cube, guide.transform, new Vector3(0.6f, 0.83f, 0.2f), new Vector3(0.32f, 0.045f, 0.42f), Material("GuideCover", new Color(0.18f, 0.43f, 0.39f)));
            GameObject camera = Hidden("Timer camera on tripod");
            Primitive("Tripod", PrimitiveType.Cylinder, camera.transform, new Vector3(0.6f, 0.65f, -3.6f), new Vector3(0.04f, 0.65f, 0.04f), Material("Grip", new Color(0.12f, 0.13f, 0.15f)));
            Primitive("Camera body", PrimitiveType.Cube, camera.transform, new Vector3(0.6f, 1.35f, -3.6f), new Vector3(0.18f, 0.12f, 0.1f), Material("Grip", new Color(0.12f, 0.13f, 0.15f)));
            return new[] {mat, cups, box, guide, camera};
        }

        // ---------- photos ----------

        private static Texture2D RenderView(Vector3 eye, Vector3 forward, float fov, int width, int height)
        {
            GameObject obj = new GameObject("Editor photo camera");
            obj.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(forward, Vector3.up));
            Camera camera = obj.AddComponent<Camera>(); camera.fieldOfView = fov; camera.nearClipPlane = 0.1f; camera.farClipPlane = 900;
            RenderTexture target = new RenderTexture(width, height, 24); target.Create();
            camera.targetTexture = target;
            var request = new UniversalRenderPipeline.SingleCameraRequest {destination = target};
            if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request); else camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
            RenderTexture.active = null; camera.targetTexture = null;
            Object.DestroyImmediate(obj); target.Release(); Object.DestroyImmediate(target);
            return image;
        }

        /// <summary>
        /// Renders the old photo from the verified B2 view with five placeholder figures at the table, aged like a print,
        /// plus check images of B1-B3 and a map with the three spots for comparison with the real campus.
        /// </summary>
        private static void RenderFinalePhotos(CampusGuideChapters chapters)
        {
            if (!chapters) return;
            Directory.CreateDirectory(FinaleEvidence);
            Transform root = chapters.partyItems[0].transform.parent;
            Look[] authors = {Look.Zhixia, Look.Student(0), Look.Student(1), Look.Student(2), Look.Student(3)};
            var temporary = new List<GameObject>();
            for (int i = 0; i < 5; i++)
            {
                GameObject author = Character(root, "OldPhotoAuthor" + i, null, authors[i], new Vector3(-1.2f + i * 0.6f, 0, 0.7f + Mathf.Abs(i - 2) * -0.08f));
                temporary.Add(author);
            }
            GameObject bowls = new GameObject("Old photo bowls"); bowls.transform.SetParent(root, false); temporary.Add(bowls);
            for (int i = 0; i < 5; i++)
                Primitive("Bowl", PrimitiveType.Cylinder, bowls.transform, new Vector3(-0.7f + i * 0.35f, 0.81f, 0.1f), new Vector3(0.14f, 0.03f, 0.14f), Material("Bowl", new Color(0.96f, 0.95f, 0.9f)));
            Vector3 eye = chapters.photoPosition + Vector3.up * 1.5f;
            Vector3 forward = Quaternion.AngleAxis(-6, Vector3.Cross(chapters.photoForward, Vector3.up)) * chapters.photoForward;
            Texture2D photo = RenderView(eye, forward, chapters.photoFieldOfView, 1024, 640);
            foreach (GameObject obj in temporary) Object.DestroyImmediate(obj);
            for (int y = 0; y < photo.height; y++) for (int x = 0; x < photo.width; x++)
            {
                Color c = photo.GetPixel(x, y); float grey = c.grayscale;
                Color aged = Color.Lerp(c, new Color(grey * 1.08f, grey * 0.95f, grey * 0.78f), 0.55f);
                float dx = x / (float)photo.width - 0.5f, dy = y / (float)photo.height - 0.5f;
                float vignette = 1 - (dx * dx + dy * dy) * 0.9f;
                photo.SetPixel(x, y, Color.Lerp(aged * vignette, new Color(0.95f, 0.9f, 0.8f), 0.08f));
            }
            photo.Apply();
            string path = Generated + "/OldPhoto.png";
            File.WriteAllBytes(path, photo.EncodeToPNG());
            File.WriteAllBytes(FinaleEvidence + "/old-photo-from-B2.png", photo.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.isReadable = true; importer.textureCompression = TextureImporterCompression.Uncompressed; importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            chapters.oldPhoto = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            for (int i = 0; i < chapters.standpoints.Length; i++)
            {
                Transform stand = chapters.standpoints[i];
                Texture2D view = RenderView(stand.position + Vector3.up * 1.5f, i == 1 ? forward : stand.forward, 50, 800, 500);
                File.WriteAllBytes(FinaleEvidence + "/view-B" + (i + 1) + ".png", view.EncodeToPNG());
                Object.DestroyImmediate(view);
            }
            Texture2D map = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Campus/Textures/campus-map.jpg");
            CampusWorldData world = chapters.story.player.world;
            if (map)
            {
                Texture2D marked = ReadableCopy(map, 1600);
                Vector2 Uv(Vector3 p) => new Vector2((-p.x + world.width / 2) / world.width, 1 - (p.z + world.depth / 2) / world.depth);
                Color[] colors = {new Color(0.2f, 0.4f, 1f), new Color(1f, 0.1f, 0.1f), new Color(0.2f, 0.8f, 0.2f)};
                for (int i = 0; i < chapters.standpoints.Length; i++)
                {
                    Vector2 uv = Uv(chapters.standpoints[i].position);
                    DrawRoute(marked, new[] {uv, uv + new Vector2(chapters.photoForward.x * -0.0001f, 0)}, colors[i]);
                }
                Vector2 start = Uv(chapters.photoPosition), end = Uv(chapters.photoPosition + chapters.photoForward * 40);
                DrawRoute(marked, new[] {start, end}, new Color(1f, 0.1f, 0.1f));
                marked.Apply();
                File.WriteAllBytes(FinaleEvidence + "/map-B1-blue-B2-red-B3-green.png", marked.EncodeToPNG());
            }
            Debug.Log("CAMPUS_FINALE_PHOTOS_READY verified=" + chapters.photoViewVerified);
        }

        // ---------- placement helpers ----------

        private static Transform Area(Transform parent, string name, Vector3 position)
        {
            GameObject obj = new GameObject(name); obj.transform.SetParent(parent, false); obj.transform.position = position;
            return obj.transform;
        }

        private static Transform Candidate(Transform parent, CampusWorldData world, int number, string label, bool wantWater, out Vector3 position)
        {
            try
            {
                position = FindArea(world, number, new Vector3(1.5f, 2, 1.5f), wantWater ? (Func<Vector3, bool>)(point => NearWater(world, point)) : null);
            }
            catch (InvalidOperationException)
            {
                Debug.LogWarning("No clear spot for " + label);
                position = Vector3.zero; return null;
            }
            Transform root = Area(parent, label, position);
            Primitive("Candidate post", PrimitiveType.Cylinder, root, new Vector3(0, 0.6f, 0), new Vector3(0.12f, 0.6f, 0.12f), Material("Standpoint", new Color(0.95f, 0.85f, 0.35f)));
            Label(root, "Candidate label", label, new Vector3(0, 1.6f, 0), 2.4f);
            return root;
        }

        private static Vector3 LandmarkPoint(CampusWorldData world, int number)
        {
            CampusLandmark mark = world.landmarks.First(item => item.id == number);
            return new Vector3(-mark.x, 0, mark.z);
        }

        private static bool SafeGround(CampusWorldData world, Vector3 point) =>
            world.IsDryOrBridge(point) && Physics.Raycast(point + Vector3.up * 3, Vector3.down, 6, 1 << 8);

        private static bool NearWater(CampusWorldData world, Vector3 point)
        {
            for (int angle = 0; angle < 360; angle += 30)
                foreach (float distance in new[] {7f, 11f, 15f})
                {
                    float radians = angle * Mathf.Deg2Rad;
                    if (!world.IsDryOrBridge(point + new Vector3(Mathf.Sin(radians), 0, Mathf.Cos(radians)) * distance)) return true;
                }
            return false;
        }
    }
}
