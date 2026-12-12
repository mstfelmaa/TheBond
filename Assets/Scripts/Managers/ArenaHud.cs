using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Code-built uGUI HUD for the arenas: sector header, health bar, remaining enemies per domain and the
    /// end-of-sector overlay (ARENA CLEAR + NEXT SECTOR / RESTART, SIGNAL LOST + RESTART, or the final
    /// BODY SECURED // MISSION COMPLETE + PLAY AGAIN). Keys: R restarts, Enter continues after a clear.
    /// Text is pixel-snapped (Canvas.pixelPerfect) and sized in whole reference pixels so it stays sharp.
    /// </summary>
    public class ArenaHud : MonoBehaviour
    {
        static readonly Color Panel = new Color(0.03f, 0.045f, 0.07f, 0.78f);
        static readonly Color Cyan = new Color(0.3f, 0.93f, 1f);
        static readonly Color Amber = new Color(1f, 0.66f, 0.22f);
        static readonly Color Purple = new Color(0.78f, 0.52f, 1f);
        static readonly Color Danger = new Color(1f, 0.3f, 0.34f);
        static readonly Color TextDim = new Color(0.72f, 0.79f, 0.88f);

        [SerializeField] ArenaFlow flow;

        Font font;
        RectTransform healthFill;
        Image healthFillImage;
        Text healthText;
        Text sectorText;
        Text physicalText;
        Text digitalText;
        GameObject overlay;
        Text overlayTitle;
        Text overlaySubtitle;
        Image overlayAccent;
        Button primaryButton;
        Text primaryLabel;
        Button secondaryButton;
        Text hintText;
        Action primaryAction;

        public void Configure(ArenaFlow arenaFlow) => flow = arenaFlow;

        /// <summary>True while the end-of-sector overlay is shown.</summary>
        public bool OverlayVisible => overlay != null && overlay.activeSelf;

        /// <summary>Label of the overlay's main button (NEXT SECTOR, RESTART or PLAY AGAIN), for tests.</summary>
        public string PrimaryButtonLabel => primaryLabel != null ? primaryLabel.text : null;

        /// <summary>Overlay headline (ARENA CLEAR, SIGNAL LOST or BODY SECURED), for tests.</summary>
        public string OverlayTitle => overlayTitle != null ? overlayTitle.text : null;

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
            sectorText.text = flow.SectorTitle;
            physicalText.text = $"PHYSICAL   {flow.RemainingEnemies(DamageDomain.Physical)}";
            digitalText.text = $"DIGITAL   {flow.RemainingEnemies(DamageDomain.Digital)}";

            bool ended = flow.IsClear || flow.IsGameOver;
            if (ended && !overlay.activeSelf) ShowOverlay();
            if (!ended || Keyboard.current == null) return;
            if (Keyboard.current.rKey.wasPressedThisFrame && (flow.IsGameOver || !flow.IsFinalSector))
                flow.Restart();
            else if (flow.IsClear && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame))
                flow.LoadNextSector();
        }

        void ShowOverlay()
        {
            overlay.SetActive(true);
            bool clear = flow.IsClear;
            bool final = clear && flow.IsFinalSector;
            Color accent = clear ? Cyan : Danger;
            overlayAccent.color = accent;
            overlayTitle.color = accent;
            if (!clear)
            {
                overlayTitle.text = "SIGNAL LOST";
                overlaySubtitle.text = "OPERATIVE DOWN";
                SetPrimary("RESTART", flow.Restart);
                secondaryButton.gameObject.SetActive(false);
                hintText.text = "[R] RESTART";
            }
            else if (final)
            {
                overlayTitle.text = "BODY SECURED";
                overlaySubtitle.text = "MISSION COMPLETE";
                SetPrimary("PLAY AGAIN", flow.LoadNextSector);
                secondaryButton.gameObject.SetActive(false);
                hintText.text = "[ENTER] PLAY AGAIN";
            }
            else
            {
                overlayTitle.text = "ARENA CLEAR";
                overlaySubtitle.text = "ALL HOSTILES NEUTRALIZED";
                SetPrimary("NEXT SECTOR", flow.LoadNextSector);
                secondaryButton.gameObject.SetActive(true);
                hintText.text = "[ENTER] NEXT SECTOR    [R] RESTART";
            }
        }

        void SetPrimary(string label, Action action)
        {
            primaryLabel.text = label;
            primaryAction = action;
        }

        void BuildCanvas()
        {
            var canvasObject = new GameObject("HUD Canvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;   // snap glyph quads to whole pixels: no half-texel blur
            canvas.sortingOrder = 10;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;   // scale by height: exactly 1:1 at 1080p
            scaler.referencePixelsPerUnit = 100f;
            canvasObject.AddComponent<GraphicRaycaster>();
            RectTransform root = (RectTransform)canvasObject.transform;

            // Top-left: vitals.
            RectTransform vitals = Box("Vitals", root, new Vector2(0f, 1f), new Vector2(32f, -32f), new Vector2(400f, 88f));
            AddImage(vitals.gameObject, Panel);
            AccentBar(vitals, Cyan, vertical: true);
            Label("Title", vitals, "VITALS", 18, TextDim, TextAnchor.UpperLeft, new Vector2(22f, -12f), new Vector2(200f, 24f));
            healthText = Label("Value", vitals, "", 26, Color.white, TextAnchor.UpperRight, new Vector2(-18f, -8f), new Vector2(200f, 32f), right: true);
            RectTransform barBack = Stretch(new GameObject("Bar", typeof(RectTransform)).GetComponent<RectTransform>(), vitals);
            barBack.anchorMin = new Vector2(0f, 0f);
            barBack.anchorMax = new Vector2(1f, 0f);
            barBack.offsetMin = new Vector2(22f, 18f);
            barBack.offsetMax = new Vector2(-18f, 32f);
            AddImage(barBack.gameObject, new Color(1f, 1f, 1f, 0.08f));
            healthFill = Stretch(new GameObject("Fill", typeof(RectTransform)).GetComponent<RectTransform>(), barBack);
            healthFillImage = AddImage(healthFill.gameObject, Cyan);

            // Top-centre: sector header.
            RectTransform header = Box("Sector Header", root, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(560f, 52f));
            AddImage(header.gameObject, Panel);
            AccentBar(header, Cyan, vertical: false);
            sectorText = Label("Sector", header, "", 24, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -10f), new Vector2(560f, 34f), centre: true);
            sectorText.fontStyle = FontStyle.Bold;

            // Top-right: remaining enemies.
            RectTransform threats = Box("Threats", root, new Vector2(1f, 1f), new Vector2(-32f, -32f), new Vector2(280f, 88f));
            AddImage(threats.gameObject, Panel);
            physicalText = Label("Physical", threats, "", 22, Amber, TextAnchor.MiddleRight, new Vector2(-20f, -10f), new Vector2(240f, 30f), right: true);
            digitalText = Label("Digital", threats, "", 22, Purple, TextAnchor.MiddleRight, new Vector2(-20f, -46f), new Vector2(240f, 30f), right: true);

            // Centre: end-of-sector overlay.
            overlay = Stretch(new GameObject("Overlay", typeof(RectTransform)).GetComponent<RectTransform>(), root).gameObject;
            AddImage(overlay, new Color(0.01f, 0.015f, 0.03f, 0.6f));
            RectTransform card = Box("Card", (RectTransform)overlay.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 320f));
            card.pivot = new Vector2(0.5f, 0.5f);
            AddImage(card.gameObject, new Color(0.025f, 0.04f, 0.065f, 0.94f));
            overlayAccent = AccentBar(card, Cyan, vertical: false);
            overlayTitle = Label("Title", card, "", 56, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -36f), new Vector2(640f, 72f), centre: true);
            overlayTitle.fontStyle = FontStyle.Bold;
            overlaySubtitle = Label("Subtitle", card, "", 22, TextDim, TextAnchor.MiddleCenter, new Vector2(0f, -110f), new Vector2(640f, 30f), centre: true);

            primaryButton = MakeButton(card, "Primary Button", new Vector2(-130f, 86f), out primaryLabel);
            primaryButton.onClick.AddListener(() => primaryAction?.Invoke());
            secondaryButton = MakeButton(card, "Restart Button", new Vector2(130f, 86f), out Text secondaryLabel);
            secondaryLabel.text = "RESTART";
            secondaryButton.onClick.AddListener(() => { if (flow != null) flow.Restart(); });
            hintText = Label("Hint", card, "", 16, TextDim, TextAnchor.MiddleCenter, new Vector2(0f, -284f), new Vector2(640f, 22f), centre: true);
            overlay.SetActive(false);
        }

        // Primary button sits left of centre when a secondary is shown; with one button, centre it.
        Button MakeButton(RectTransform card, string name, Vector2 position, out Text label)
        {
            RectTransform rect = Box(name, card, new Vector2(0.5f, 0f), position, new Vector2(240f, 56f));
            rect.pivot = new Vector2(0.5f, 0.5f);
            Image image = AddImage(rect.gameObject, new Color(0.3f, 0.93f, 1f, 0.18f));
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.7f, 1.7f, 1.7f, 1f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            button.colors = colors;
            label = Label("Label", rect, "", 24, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(label.rectTransform, rect);
            label.fontStyle = FontStyle.Bold;
            return button;
        }

        void LateUpdate()
        {
            // Centre a lone primary button.
            if (overlay == null || !overlay.activeSelf) return;
            var rect = (RectTransform)primaryButton.transform;
            rect.anchoredPosition = new Vector2(secondaryButton.gameObject.activeSelf ? -130f : 0f, 86f);
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem));
            var module = eventSystem.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        // A fixed-size box anchored and pivoted at the same corner/edge, offset by whole pixels.
        static RectTransform Box(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static RectTransform Stretch(RectTransform rect, RectTransform parent)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        static Image AccentBar(RectTransform parent, Color color, bool vertical)
        {
            var rect = new GameObject("Accent", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = vertical ? Vector2.zero : new Vector2(0f, 1f);
            rect.anchorMax = vertical ? new Vector2(0f, 1f) : Vector2.one;
            rect.pivot = vertical ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = vertical ? new Vector2(4f, 0f) : new Vector2(0f, 4f);
            return AddImage(rect.gameObject, color);
        }

        static Image AddImage(GameObject go, Color color)
        {
            var image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

        // Labels are fixed boxes measured from the parent's top-left (or top-right / top-centre).
        Text Label(string name, RectTransform parent, string text, int size, Color color, TextAnchor alignment,
            Vector2 position, Vector2 boxSize, bool right = false, bool centre = false)
        {
            Vector2 anchor = centre ? new Vector2(0.5f, 1f) : right ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            RectTransform rect = Box(name, parent, anchor, position, boxSize);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.text = text;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }
    }
}
