using TheBond.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Code-built uGUI HUD for the arena: health bar, remaining enemies per domain and the
    /// ARENA CLEAR / SIGNAL LOST overlay with a RESTART button (also bound to R).
    /// </summary>
    public class ArenaHud : MonoBehaviour
    {
        static readonly Color Panel = new Color(0.035f, 0.05f, 0.075f, 0.72f);
        static readonly Color Cyan = new Color(0.25f, 0.92f, 1f);
        static readonly Color Amber = new Color(1f, 0.62f, 0.16f);
        static readonly Color Purple = new Color(0.72f, 0.42f, 1f);
        static readonly Color Danger = new Color(1f, 0.25f, 0.3f);
        static readonly Color TextDim = new Color(0.62f, 0.7f, 0.8f);

        [SerializeField] ArenaFlow flow;

        Font font;
        RectTransform healthFill;
        Image healthFillImage;
        Text healthText;
        Text physicalText;
        Text digitalText;
        GameObject overlay;
        Text overlayTitle;
        Text overlaySubtitle;
        Image overlayAccent;

        public void Configure(ArenaFlow arenaFlow) => flow = arenaFlow;

        /// <summary>True while the ARENA CLEAR / SIGNAL LOST overlay is shown.</summary>
        public bool OverlayVisible => overlay != null && overlay.activeSelf;

        void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
            EnsureEventSystem();
        }

        void Update()
        {
            if (flow == null) return;
            Health player = flow.Player;
            if (player != null)
            {
                float fraction = player.MaxHealth > 0f ? Mathf.Clamp01(player.CurrentHealth / player.MaxHealth) : 0f;
                healthFill.anchorMax = new Vector2(fraction, 1f);
                healthFillImage.color = fraction > 0.3f ? Cyan : Danger;
                healthText.text = $"{Mathf.CeilToInt(player.CurrentHealth)} / {Mathf.CeilToInt(player.MaxHealth)}";
            }
            physicalText.text = $"PHYSICAL  {flow.RemainingEnemies(DamageDomain.Physical)}";
            digitalText.text = $"DIGITAL  {flow.RemainingEnemies(DamageDomain.Digital)}";

            bool ended = flow.IsClear || flow.IsGameOver;
            if (ended && !overlay.activeSelf) ShowOverlay(flow.IsClear);
            if (ended && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                flow.Restart();
        }

        void ShowOverlay(bool clear)
        {
            overlay.SetActive(true);
            Color accent = clear ? Cyan : Danger;
            overlayTitle.text = clear ? "ARENA CLEAR" : "SIGNAL LOST";
            overlayTitle.color = accent;
            overlaySubtitle.text = clear ? "All hostiles neutralized" : "Operative down";
            overlayAccent.color = accent;
        }

        void BuildCanvas()
        {
            var canvasObject = new GameObject("HUD Canvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();
            RectTransform root = (RectTransform)canvasObject.transform;

            // Top-left: health.
            RectTransform vitals = Rect("Vitals", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(32f, -32f), new Vector2(380f, 84f));
            vitals.pivot = new Vector2(0f, 1f);
            AddImage(vitals.gameObject, Panel);
            RectTransform vitalsAccent = Rect("Accent", vitals, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f));
            vitalsAccent.pivot = new Vector2(0f, 0.5f);
            AddImage(vitalsAccent.gameObject, Cyan);
            Label("Title", vitals, "VITALS", 16, TextDim, TextAnchor.UpperLeft, new Vector2(20f, -10f), new Vector2(-40f, 24f));
            healthText = Label("Value", vitals, "", 22, Color.white, TextAnchor.UpperRight, new Vector2(-16f, -6f), new Vector2(-40f, 30f));
            RectTransform barBack = Rect("Bar", vitals, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, Vector2.zero);
            barBack.offsetMin = new Vector2(20f, 16f);
            barBack.offsetMax = new Vector2(-16f, 30f);
            AddImage(barBack.gameObject, new Color(1f, 1f, 1f, 0.08f));
            healthFill = Rect("Fill", barBack, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            healthFillImage = AddImage(healthFill.gameObject, Cyan);

            // Top-right: remaining enemies.
            RectTransform threats = Rect("Threats", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -32f), new Vector2(260f, 84f));
            threats.pivot = new Vector2(1f, 1f);
            AddImage(threats.gameObject, Panel);
            physicalText = Label("Physical", threats, "", 20, Amber, TextAnchor.MiddleRight, new Vector2(-18f, -10f), new Vector2(-36f, 30f));
            digitalText = Label("Digital", threats, "", 20, Purple, TextAnchor.MiddleRight, new Vector2(-18f, -44f), new Vector2(-36f, 30f));

            // Centre: end-of-arena overlay.
            overlay = Rect("Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            AddImage(overlay, new Color(0.01f, 0.015f, 0.03f, 0.55f));
            RectTransform card = Rect("Card", (RectTransform)overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 280f));
            AddImage(card.gameObject, new Color(0.03f, 0.045f, 0.07f, 0.9f));
            RectTransform accentBar = Rect("Accent", card, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 4f));
            accentBar.pivot = new Vector2(0.5f, 1f);
            overlayAccent = AddImage(accentBar.gameObject, Cyan);
            overlayTitle = Label("Title", card, "", 54, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -40f), new Vector2(0f, 70f));
            overlayTitle.fontStyle = FontStyle.Bold;
            overlaySubtitle = Label("Subtitle", card, "", 20, TextDim, TextAnchor.MiddleCenter, new Vector2(0f, -108f), new Vector2(0f, 30f));

            RectTransform buttonRect = Rect("Restart Button", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(220f, 52f));
            Image buttonImage = AddImage(buttonRect.gameObject, new Color(0.25f, 0.92f, 1f, 0.16f));
            var button = buttonRect.gameObject.AddComponent<Button>();
            button.targetGraphic = buttonImage;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f, 1f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            button.colors = colors;
            button.onClick.AddListener(() => { if (flow != null) flow.Restart(); });
            Text buttonLabel = Label("Label", buttonRect, "RESTART", 22, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            Stretch(buttonLabel.rectTransform);
            buttonLabel.fontStyle = FontStyle.Bold;
            Label("Hint", card, "or press R", 14, TextDim, TextAnchor.MiddleCenter, new Vector2(0f, -258f), new Vector2(0f, 20f));
            overlay.SetActive(false);
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem));
            var module = eventSystem.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        static Image AddImage(GameObject go, Color color)
        {
            var image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

        // Labels are anchored across the top of their parent; size.x is a width delta, position is from the top.
        Text Label(string name, RectTransform parent, string text, int size, Color color, TextAnchor alignment, Vector2 position, Vector2 sizeDelta)
        {
            RectTransform rect = Rect(name, parent, new Vector2(0f, 1f), new Vector2(1f, 1f), position, sizeDelta);
            rect.pivot = new Vector2(0.5f, 1f);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.text = text;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return label;
        }
    }
}
