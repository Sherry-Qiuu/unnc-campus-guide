using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Campus
{
    public class CampusGuideView : MonoBehaviour
    {
        public CampusGuideStory story;
        public Font font;
        private Canvas canvas;
        private Text title;
        private Text body;
        private RawImage picture;
        private RectTransform buttons;
        private readonly List<GameObject> controls = new List<GameObject>();
        public bool IsOpen => canvas && canvas.gameObject.activeSelf;

        public void Initialize()
        {
            GameObject root = new GameObject("Campus guide pages", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.sortingOrder = 35;
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(900, 860);
            root.AddComponent<TrackedDeviceGraphicRaycaster>();
            GameObject panel = new GameObject("Paper", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root.transform, false);
            panel.GetComponent<RectTransform>().sizeDelta = new Vector2(860, 830);
            panel.GetComponent<Image>().color = new Color(0.055f, 0.10f, 0.12f, 1f);
            title = Label(panel.transform, "Title", 31, new Vector2(0, 345), new Vector2(770, 65));
            body = Label(panel.transform, "Body", 25, new Vector2(0, 90), new Vector2(750, 450));
            body.alignment = TextAnchor.UpperLeft;
            body.resizeTextForBestFit = true;
            body.resizeTextMinSize = 20; body.resizeTextMaxSize = 25;
            GameObject image = new GameObject("Page picture", typeof(RectTransform), typeof(RawImage));
            image.transform.SetParent(panel.transform, false);
            picture = image.GetComponent<RawImage>();
            picture.raycastTarget = false;
            image.SetActive(false);
            GameObject actions = new GameObject("Page actions", typeof(RectTransform));
            actions.transform.SetParent(panel.transform, false);
            buttons = actions.GetComponent<RectTransform>();
            Close();
        }

        private Text Label(Transform parent, string name, int size, Vector2 location, Vector2 dimensions)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchoredPosition = location;
            rect.sizeDelta = dimensions;
            Text label = obj.GetComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = new Color(0.94f, 0.94f, 0.86f);
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        public void Page(string heading, string text, params (string label, Action action)[] actions) => PageWithPicture(heading, text, null, actions);

        /// <summary>Shows a page with an optional photo above the text, for evidence such as the old group photo.</summary>
        public void PageWithPicture(string heading, string text, Texture texture, params (string label, Action action)[] actions)
        {
            picture.gameObject.SetActive(texture);
            picture.texture = texture;
            RectTransform bodyRect = body.rectTransform;
            if (texture)
            {
                float height = 250, width = Mathf.Min(700, height * texture.width / Mathf.Max(1, texture.height));
                picture.rectTransform.anchoredPosition = new Vector2(0, 185);
                picture.rectTransform.sizeDelta = new Vector2(width, height);
                bodyRect.anchoredPosition = new Vector2(0, -35); bodyRect.sizeDelta = new Vector2(750, 190);
            }
            else {bodyRect.anchoredPosition = new Vector2(0, 90); bodyRect.sizeDelta = new Vector2(750, 450);}
            foreach (GameObject control in controls) Destroy(control);
            controls.Clear();
            title.text = heading;
            body.text = text;
            for (int i = 0; i < actions.Length; i++)
            {
                var entry = actions[i];
                GameObject obj = new GameObject(entry.label, typeof(RectTransform), typeof(Image), typeof(Button));
                obj.transform.SetParent(buttons, false);
                RectTransform rect = obj.GetComponent<RectTransform>();
                int columns = actions.Length > 3 ? 2 : 1;
                rect.sizeDelta = new Vector2(columns == 2 ? 355 : 730, 64);
                rect.anchoredPosition = new Vector2(columns == 2 ? (i % 2 == 0 ? -190 : 190) : 0, -190 - i / columns * 78);
                obj.GetComponent<Image>().color = new Color(0.13f, 0.31f, 0.32f);
                obj.GetComponent<Button>().onClick.AddListener(() => entry.action());
                Label(obj.transform, "Label", 22, Vector2.zero, rect.sizeDelta - new Vector2(14, 6)).text = entry.label;
                controls.Add(obj);
            }
            story.player.menu.Close();
            canvas.gameObject.SetActive(true);
            if (story.player.IsVr)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = story.player.view;
                canvas.transform.position = story.player.view.transform.position + story.player.view.transform.forward * 1.4f;
                canvas.transform.rotation = Quaternion.LookRotation(story.player.view.transform.forward, Vector3.up);
                canvas.transform.localScale = Vector3.one * 0.0014f;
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
    }
}
