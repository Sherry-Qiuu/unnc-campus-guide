using UnityEngine;
using UnityEngine.UI;

namespace Campus
{
    public class CampusMenu : MonoBehaviour
    {
        public CampusPlayer player;
        public Font font;
        public CampusWorldData world;
        public bool IsOpen => canvas && canvas.gameObject.activeSelf;
        private Canvas canvas;
        private GameObject menuPanel;
        private GameObject mapPanel;
        private RectTransform pointer;
        private RectTransform destinationPointer;
        private Text movementLabel;
        private Text locationText;

        private void Start()
        {
            GameObject root = new GameObject("Campus menu", typeof(RectTransform), typeof(Canvas));
            canvas = root.GetComponent<Canvas>();
            canvas.sortingOrder = 20;
            root.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1000, 850);
            menuPanel = MakePanel("Menu", root.transform, new Vector2(760, player.guide ? 850 : 760));
            AddText(menuPanel.transform, player.guide ? "未完成的校园指南\nCampus Guide · Quest 2" : "宁诺校园 · Quest 2\nUNNC Campus Walk", 34, new Vector2(0, 285));
            AddButton(menuPanel.transform, "校园地图 / Campus map", 175, ToggleMap);
            movementLabel = AddButton(menuPanel.transform, "移动：传送 / Teleport", 75, () =>
            {
                player.smoothMovement = !player.smoothMovement;
                movementLabel.text = player.smoothMovement ? "移动：平滑 / Smooth" : "移动：传送 / Teleport";
            });
            AddButton(menuPanel.transform, "返回一号门 / Return to Gate 1", -25, () => {player.ResetSpawn(); Close();});
            AddButton(menuPanel.transform, "重新居中 / Recenter", -125, player.Recenter);
            AddButton(menuPanel.transform, "关闭 / Resume", -225, Close);
            AddButton(menuPanel.transform, "退出 / Quit", -315, Application.Quit);
            if (player.guide)
            {
                AddButton(menuPanel.transform, "未完成的校园指南 / Guide", -390, () => {Close(); player.guide.ShowJournal();});
            }
            mapPanel = MakePanel("Map", root.transform, new Vector2(830, 830));
            GameObject image = new GameObject("Official campus map", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(mapPanel.transform, false);
            RectTransform ir = image.GetComponent<RectTransform>();
            ir.sizeDelta = new Vector2(660, 720);
            ir.anchoredPosition = new Vector2(0, 28);
            image.GetComponent<RawImage>().texture = world.map;
            GameObject dot = new GameObject("Player position", typeof(RectTransform), typeof(Image));
            dot.transform.SetParent(image.transform, false);
            pointer = dot.GetComponent<RectTransform>();
            pointer.sizeDelta = new Vector2(14, 14);
            dot.GetComponent<Image>().color = new Color(0.95f, 0.22f, 0.12f);
            if (player.guide)
            {
                GameObject target = new GameObject("Guide destination", typeof(RectTransform), typeof(Image));
                target.transform.SetParent(image.transform, false);
                destinationPointer = target.GetComponent<RectTransform>();
                destinationPointer.sizeDelta = new Vector2(18, 18);
                target.GetComponent<Image>().color = new Color(0.2f, 0.95f, 0.65f);
                target.GetComponent<Image>().raycastTarget = false;
            }
            locationText = AddText(mapPanel.transform, "", 20, new Vector2(0, -355));
            AddButton(mapPanel.transform, "返回菜单 / Menu", -390, () => {mapPanel.SetActive(false); menuPanel.SetActive(true);});
            Close();
        }

        private void Update()
        {
            if (!IsOpen || !mapPanel.activeSelf) return;
            Vector3 p = player.view.transform.position;
            pointer.anchoredPosition = new Vector2(-p.x / world.width * 660f, -p.z / world.depth * 720f);
            if (destinationPointer && player.guide.Destination)
            {
                Vector3 target = player.guide.Destination.position;
                destinationPointer.anchoredPosition = new Vector2(-target.x / world.width * 660f, -target.z / world.depth * 720f);
            }
            string name = "校园 / Campus";
            float nearest = float.PositiveInfinity;
            foreach (CampusLandmark mark in world.landmarks)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(-mark.x, mark.z));
                if (d < nearest) {nearest = d; name = mark.zh;}
            }
            locationText.fontSize = player.guide ? 16 : 20;
            locationText.text = (player.guide ? "绿点：" + player.guide.DestinationName + " · " : "") +
                name + " · " + Mathf.RoundToInt(nearest) + " m";
        }

        public void ToggleMenu()
        {
            if (player.guide) player.guide.Close();
            if (!canvas) return;
            if (IsOpen) {Close(); return;}
            Show(); menuPanel.SetActive(true); mapPanel.SetActive(false);
        }

        public void ToggleMap()
        {
            if (player.guide) player.guide.Close();
            if (!canvas) return;
            if (IsOpen && mapPanel.activeSelf) {Close(); return;}
            Show(); menuPanel.SetActive(false); mapPanel.SetActive(true);
        }

        private void Show()
        {
            canvas.gameObject.SetActive(true);
            if (player.IsVr)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = player.view;
                canvas.transform.position = player.view.transform.position + player.view.transform.forward * 1.5f;
                canvas.transform.rotation = Quaternion.LookRotation(player.view.transform.forward, Vector3.up);
                canvas.transform.localScale = Vector3.one * 0.0015f;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.transform.localScale = Vector3.one;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        public void Close()
        {
            if (canvas) canvas.gameObject.SetActive(false);
        }

        private GameObject MakePanel(string name, Transform parent, Vector2 size)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(parent, false);
            panel.GetComponent<RectTransform>().sizeDelta = size;
            panel.GetComponent<Image>().color = new Color(0.035f, 0.075f, 0.10f, 0.97f);
            return panel;
        }

        private Text AddText(Transform parent, string content, int size, Vector2 position)
        {
            GameObject obj = new GameObject("Label", typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(730, 80);
            Text text = obj.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.text = content;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        private Text AddButton(Transform parent, string label, float y, UnityEngine.Events.UnityAction action)
        {
            GameObject obj = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = new Vector2(0, y);
            rect.sizeDelta = new Vector2(670, 70);
            obj.GetComponent<Image>().color = new Color(0.12f, 0.24f, 0.27f);
            obj.GetComponent<Button>().onClick.AddListener(action);
            return AddText(obj.transform, label, 26, Vector2.zero);
        }
    }
}
