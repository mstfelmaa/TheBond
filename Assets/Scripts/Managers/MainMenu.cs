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

            // Controls overlay.
            controlsOverlay = Rect("Controls Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            Image(controlsOverlay, new Color(0.01f, 0.012f, 0.02f, 0.72f));
            RectTransform card = Rect("Card", (RectTransform)controlsOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 520f));
            Image(card.gameObject, new Color(0.025f, 0.04f, 0.065f, 0.95f));
            RectTransform accent = Rect("Accent", card, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 4f));
            accent.pivot = new Vector2(0.5f, 1f);
            Image(accent.gameObject, Cyan);
            Text header = Label("Header", card, "CONTROLS", 40, Cyan, new Vector2(0f, 200f), new Vector2(600f, 60f), TextAnchor.MiddleCenter);
            header.fontStyle = FontStyle.Bold;
            string[,] rows =
            {
                { "WASD", "Move" }, { "MOUSE", "Aim" }, { "LEFT CLICK", "Shoot" }, { "SPACE", "Dash" },
                { "1 / 2 / 3", "Choose reply / upgrade" }, { "R", "Restart sector" },
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                float y = 120f - i * 46f;
                Label("Key", card, rows[i, 0], 24, Gold, new Vector2(-40f, y), new Vector2(260f, 36f), TextAnchor.MiddleRight).fontStyle = FontStyle.Bold;
                Label("Action", card, rows[i, 1], 24, Color.white, new Vector2(240f, y), new Vector2(380f, 36f), TextAnchor.MiddleLeft);
            }
            Button close = MenuButton(card, "BACK", new Vector2(0f, -200f), ToggleControls, centred: true);
            ((RectTransform)close.transform).sizeDelta = new Vector2(240f, 56f);
            Label("Hint", card, "[ESC] BACK", 16, TextDim, new Vector2(0f, -244f), new Vector2(300f, 22f), TextAnchor.MiddleCenter);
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
