using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Code-built uGUI title screen: THE BOND, a tagline, PLAY (fresh run, loads Sector 01), CONTROLS (overlay)
    /// and QUIT. Enter plays, Esc closes the controls overlay.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        static readonly Color Cyan = new Color(0.3f, 0.93f, 1f);
        static readonly Color Gold = new Color(1f, 0.74f, 0.32f);
        static readonly Color TextDim = new Color(0.8f, 0.78f, 0.74f);
        static readonly Color Ivory = new Color(0.93f, 0.91f, 0.86f);
        static readonly Color ButtonIdle = new Color(0.3f, 0.93f, 1f, 0.16f);

        [SerializeField] string firstScene = "FirstArena";

        Font font;
        GameObject controlsOverlay;
        Button playButton, controlsButton, quitButton;

        public string FirstScene => firstScene;
        public bool ControlsVisible => controlsOverlay != null && controlsOverlay.activeSelf;
        public Button PlayButton => playButton;
        public Button ControlsButton => controlsButton;
        public Button QuitButton => quitButton;

        void Awake()
        {
            Time.timeScale = 1f;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var eventSystem = new GameObject("EventSystem", typeof(EventSystem));
                eventSystem.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame && ControlsVisible) ToggleControls();
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Play();
        }

        /// <summary>Starts a fresh run at Sector 01.</summary>
        public void Play()
        {
            NarrativeRun.ResetRun();
            SceneManager.LoadScene(firstScene);
        }

        public void ToggleControls() => controlsOverlay.SetActive(!controlsOverlay.activeSelf);

        public void Quit()
        {
#if UNITY_EDITOR
            if (!Application.isBatchMode) UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void BuildCanvas()
        {
            var canvasObject = new GameObject("Menu Canvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            canvasObject.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)canvasObject.transform;

            // Left-hand title block over a soft dark gradient panel, the golden vista stays visible on the right.
            RectTransform shade = Rect("Shade", root, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(820f, 0f));
            shade.pivot = new Vector2(0f, 0.5f);
            Image(shade.gameObject, new Color(0.02f, 0.012f, 0.008f, 0.55f));

            Text title = Label("Title", root, "THE BOND", 132, Gold, new Vector2(120f, 300f), new Vector2(900f, 150f));
            title.fontStyle = FontStyle.Bold;
            Label("Tagline", root, "Her body. His copied mind. One way through the corporation that took him.", 26, TextDim, new Vector2(124f, 200f), new Vector2(760f, 80f))
                .horizontalOverflow = HorizontalWrapMode.Wrap;
            RectTransform rule = Rect("Rule", root, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(124f, 150f), new Vector2(120f, 3f));
            rule.pivot = new Vector2(0f, 0.5f);
            Image(rule.gameObject, Cyan);

            playButton = MenuButton(root, "PLAY", new Vector2(124f, 60f), Play);
            controlsButton = MenuButton(root, "CONTROLS", new Vector2(124f, -16f), ToggleControls);
            quitButton = MenuButton(root, "QUIT", new Vector2(124f, -92f), Quit);
            Label("Hint", root, "[ENTER] PLAY", 16, new Color(TextDim.r, TextDim.g, TextDim.b, 0.7f), new Vector2(124f, -170f), new Vector2(400f, 24f));

            // Controls overlay: a clean two-column table laid out by a VerticalLayoutGroup (one row per control).
            controlsOverlay = Rect("Controls Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            Image(controlsOverlay, new Color(0.01f, 0.012f, 0.02f, 0.78f));
            RectTransform card = Rect("Card", (RectTransform)controlsOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 600f));
            Image(card.gameObject, new Color(0.025f, 0.03f, 0.04f, 0.96f));
            Hairlines(card, new Color(0.93f, 0.91f, 0.86f, 0.5f));
            RectTransform accent = Rect("Accent", card, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f));
            accent.pivot = new Vector2(0.5f, 1f);
            Image(accent.gameObject, Cyan);
            Text header = Label("Header", card, "CONTROLS", 36, Ivory, new Vector2(0f, 236f), new Vector2(600f, 56f), TextAnchor.MiddleCenter);
            header.fontStyle = FontStyle.Bold;

            RectTransform table = Rect("Controls Table", card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(560f, 364f));
            var layout = table.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            foreach (var (key, action) in Controls)
            {
                var row = new GameObject("Row " + key, typeof(RectTransform)).GetComponent<RectTransform>();
                row.SetParent(table, false);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 48f;
                Image(row.gameObject, new Color(0.93f, 0.91f, 0.86f, 0.05f));
                var rowLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                rowLayout.padding = new RectOffset(18, 18, 0, 0);
                rowLayout.spacing = 24f;
                rowLayout.childAlignment = TextAnchor.MiddleLeft;
                rowLayout.childControlWidth = true;
                rowLayout.childControlHeight = true;
                rowLayout.childForceExpandWidth = false;
                rowLayout.childForceExpandHeight = true;
                Text keyCell = Cell(row, "Key", key, Gold, TextAnchor.MiddleRight, 200f);
                keyCell.fontStyle = FontStyle.Bold;
                Cell(row, "Action", action, Ivory, TextAnchor.MiddleLeft, 280f);
            }
            Button close = MenuButton(card, "BACK", new Vector2(0f, -236f), ToggleControls, centred: true);
            ((RectTransform)close.transform).sizeDelta = new Vector2(240f, 52f);
            Label("Hint", card, "[ESC] BACK", 15, TextDim, new Vector2(0f, -280f), new Vector2(300f, 22f), TextAnchor.MiddleCenter);
            controlsOverlay.SetActive(false);
        }

        Button MenuButton(RectTransform parent, string text, Vector2 position, UnityEngine.Events.UnityAction action, bool centred = false)
        {
            Vector2 anchor = centred ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
            RectTransform rect = Rect(text + " Button", parent, anchor, anchor, position, new Vector2(320f, 60f));
            rect.pivot = centred ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
            Image image = Image(rect.gameObject, ButtonIdle);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(2.6f, 2.6f, 2.6f, 2.6f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            button.colors = colors;
            button.onClick.AddListener(action);
            RectTransform edge = Rect("Edge", rect, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            edge.pivot = new Vector2(0f, 0.5f);
            Image(edge.gameObject, Cyan);
            Text label = Label("Label", rect, text, 28, Color.white, Vector2.zero, Vector2.zero, centred ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(centred ? 0f : 26f, 0f);
            label.rectTransform.offsetMax = Vector2.zero;
            label.fontStyle = FontStyle.Bold;
            return button;
        }

        /// <summary>The control table, in the order it is shown.</summary>
        public static readonly (string key, string action)[] Controls =
        {
            ("WASD", "Move"), ("MOUSE", "Aim"), ("LMB", "Primary Fire"), ("RMB", "Rail Piercer"),
            ("SPACE / SHIFT", "Dash"), ("Q", "Bond Sync"), ("E", "Terminal"),
        };

        Text Cell(RectTransform row, string name, string text, Color color, TextAnchor anchor, float width)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(row, false);
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width;
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = 22;
            label.color = color;
            label.alignment = anchor;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        static void Hairlines(RectTransform rect, Color color)
        {
            foreach (var (min, max, size) in new[]
            {
                (new Vector2(0f, 1f), Vector2.one, new Vector2(0f, 1f)), (Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 1f)),
                (Vector2.zero, new Vector2(0f, 1f), new Vector2(1f, 0f)), (new Vector2(1f, 0f), Vector2.one, new Vector2(1f, 0f)),
            })
            {
                RectTransform edge = Rect("Hairline", rect, min, max, Vector2.zero, size);
                edge.pivot = new Vector2(min.x == max.x ? min.x : 0.5f, min.y == max.y ? min.y : 0.5f);
                Image(edge.gameObject, color).raycastTarget = false;
            }
        }

        static RectTransform Rect(string name, RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static Image Image(GameObject go, Color color)
        {
            var image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

        Text Label(string name, RectTransform parent, string text, int size, Color color, Vector2 position, Vector2 box, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            bool centred = parent.name == "Card";
            Vector2 a = centred ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
            RectTransform rect = Rect(name, parent, a, a, position, box);
            rect.pivot = centred ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = anchor;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }
    }
}
