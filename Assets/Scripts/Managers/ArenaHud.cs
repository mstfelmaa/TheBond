using System;
using System.Collections.Generic;
using System.Text;
using TheBond.Narrative;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Code-built uGUI HUD for the arenas: sector header, health bar, Bond readout, remaining enemies per domain,
    /// the arrival dialogue strip and the end-of-sector overlay (ARENA CLEAR + reply choice + NEXT SECTOR / RESTART,
    /// SIGNAL LOST + memories + RESTART, or the final BODY SECURED // MISSION COMPLETE + ending + PLAY AGAIN).
    /// Keys: 1 / 2 pick a reply, R restarts, Enter continues once the reply is picked.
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
        static readonly Color OperativeText = new Color(0.86f, 0.89f, 0.94f);
        static readonly Color PhysicalPartnerText = new Color(1f, 0.88f, 0.72f);
        static readonly Color ButtonIdle = new Color(0.3f, 0.93f, 1f, 0.18f);
        static readonly Color ButtonReady = new Color(0.3f, 0.93f, 1f, 0.5f);

        /// <summary>Seconds each arrival line stays on screen.</summary>
        public const float SecondsPerLine = 3.5f;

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
        Text secondaryLabel;
        Text hintText;
        Action primaryAction;
        Action secondaryAction;
        Text bondText;
        GameObject subtitleStrip;
        Text subtitleText;
        Text dialogueText;
        Text promptText;
        Button[] replyButtons;
        Text[] replyLabels;
        Text reactionText;
        string overlayNarrative = "";
        string[] arrivalTexts = Array.Empty<string>();
        IReadOnlyList<NarrativeLine> arrival;
        int arrivalIndex = -1;
        float arrivalLineEnds;

        public void Configure(ArenaFlow arenaFlow) => flow = arenaFlow;

        /// <summary>True while the end-of-sector overlay is shown.</summary>
        public bool OverlayVisible => overlay != null && overlay.activeSelf;

        /// <summary>Label of the overlay's main button (NEXT SECTOR, RESTART or PLAY AGAIN), for tests.</summary>
        public string PrimaryButtonLabel => primaryLabel != null ? primaryLabel.text : null;

        /// <summary>Overlay headline (ARENA CLEAR, SIGNAL LOST or BODY SECURED), for tests.</summary>
        public string OverlayTitle => overlayTitle != null ? overlayTitle.text : null;

        /// <summary>The BOND readout's value text, for tests.</summary>
        public string BondReadout => bondText != null ? bondText.text : null;

        /// <summary>Arrival line currently on the dialogue strip, or null once the strip is done, for tests.</summary>
        public string SubtitleText => subtitleStrip != null && subtitleStrip.activeSelf ? subtitleText.text : null;

        /// <summary>Every arrival line queued for this sector, in order, for tests.</summary>
        public string[] ArrivalLineTexts => (string[])arrivalTexts.Clone();

        /// <summary>Overlay dialogue (memories or ending) as plain text, one line per row, for tests.</summary>
        public string OverlayNarrative => overlayNarrative;

        /// <summary>The partner's question on the clear card, or null when there is none, for tests.</summary>
        public string ChoicePrompt => promptText != null && promptText.gameObject.activeSelf ? promptText.text : null;

        /// <summary>The partner's reaction to the picked reply, or null before a pick, for tests.</summary>
        public string ReactionText => reactionText != null && reactionText.gameObject.activeSelf ? reactionText.text : null;

        /// <summary>True when the primary button (NEXT SECTOR, RESTART or PLAY AGAIN) can be pressed, for tests.</summary>
        public bool PrimaryButtonEnabled => primaryButton != null && primaryButton.interactable;

        /// <summary>Label of the overlay's secondary button when shown, or null, for tests.</summary>
        public string SecondaryButtonLabel => secondaryButton != null && secondaryButton.gameObject.activeSelf ? secondaryLabel.text : null;

        void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildCanvas();
            EnsureEventSystem();
        }

        void OnEnable()
        {
            NarrativeRun.Bond.Changed += OnBondChanged;
            OnBondChanged(NarrativeRun.Bond.Value);
        }

        void OnDisable() => NarrativeRun.Bond.Changed -= OnBondChanged;

        void OnBondChanged(int value)
        {
            if (bondText != null) bondText.text = value.ToString();
        }

        void Start()
        {
            if (flow == null) return;
            arrival = flow.ArrivalLines;
            arrivalTexts = new string[arrival.Count];
            for (int i = 0; i < arrival.Count; i++) arrivalTexts[i] = arrival[i].Text;
            ShowArrivalLine(0);
        }

        void ShowArrivalLine(int index)
        {
            arrivalIndex = index;
            bool visible = arrival != null && index < arrival.Count;
            subtitleStrip.SetActive(visible);
            if (!visible) return;
            subtitleText.text = arrival[index].Text;
            subtitleText.color = SpeakerColor(arrival[index].Speaker);
            arrivalLineEnds = Time.unscaledTime + SecondsPerLine;
        }

        static Color SpeakerColor(NarrativeSpeaker speaker) => speaker switch
        {
            NarrativeSpeaker.DigitalPartner => Cyan,
            NarrativeSpeaker.PhysicalPartner => PhysicalPartnerText,
            _ => OperativeText,
        };

        /// <summary>Picks reply 0 or 1 on the clear card (same as clicking it or pressing 1 / 2).</summary>
        public void ChooseReply(int index)
        {
            if (flow == null || !OverlayVisible || flow.ChoiceResolved) return;
            NarrativeOption? picked = flow.Choose(index);
            if (!picked.HasValue) return;
            for (int i = 0; i < replyButtons.Length; i++)
            {
                replyButtons[i].interactable = false;
                ((Image)replyButtons[i].targetGraphic).color = i == index ? ButtonReady : new Color(1f, 1f, 1f, 0.04f);
                replyLabels[i].color = i == index ? Color.white : TextDim;
            }
            reactionText.gameObject.SetActive(true);
            reactionText.text = picked.Value.Reaction.Text;
            reactionText.color = SpeakerColor(picked.Value.Reaction.Speaker);
            SetPrimaryEnabled(true);
            hintText.text = "[ENTER] NEXT SECTOR    [R] RESTART";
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
            if (!ended && subtitleStrip.activeSelf && Time.unscaledTime >= arrivalLineEnds)
                ShowArrivalLine(arrivalIndex + 1);
            if (!ended || Keyboard.current == null) return;
            Keyboard keyboard = Keyboard.current;
            if (flow.IsClear && !flow.ChoiceResolved)
            {
                if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) ChooseReply(0);
                else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) ChooseReply(1);
            }
            if (keyboard.rKey.wasPressedThisFrame && (flow.IsGameOver || !flow.IsFinalSector))
                flow.Restart();
            else if (flow.IsClear && flow.ChoiceResolved && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                flow.LoadNextSector();
        }

        void ShowOverlay()
        {
            overlay.SetActive(true);
            subtitleStrip.SetActive(false);
            bool clear = flow.IsClear;
            bool final = clear && flow.IsFinalSector;
            Color accent = clear ? Cyan : Danger;
            overlayAccent.color = accent;
            overlayTitle.color = accent;
            SetDialogue(null);
            promptText.gameObject.SetActive(false);
            reactionText.gameObject.SetActive(false);
            foreach (Button reply in replyButtons) reply.gameObject.SetActive(false);
            SetPrimaryEnabled(true);
            if (!clear)
            {
                overlayTitle.text = "SIGNAL LOST";
                overlaySubtitle.text = "OPERATIVE DOWN";
                SetDialogue(flow.SectorNumber > 0 ? flow.DefeatLines : null);
                SetPrimary("RESTART", flow.Restart);
                // In Sector 01 RESTART already is a full-run retry; later sectors also offer one.
                bool offerRetry = flow.SectorNumber > 1;
                SetSecondary(offerRetry ? "RETRY RUN" : null, flow.RetryRun);
                hintText.text = "[R] RESTART";
            }
            else if (final)
            {
                overlayTitle.text = "BODY SECURED";
                overlaySubtitle.text = "MISSION COMPLETE";
                SetDialogue(flow.SectorNumber > 0 ? flow.EndingLines : null);
                SetPrimary("PLAY AGAIN", flow.LoadNextSector);
                SetSecondary(null, null);
                hintText.text = "[ENTER] PLAY AGAIN";
            }
            else
            {
                overlayTitle.text = "ARENA CLEAR";
                overlaySubtitle.text = "ALL HOSTILES NEUTRALIZED";
                SetPrimary("NEXT SECTOR", flow.LoadNextSector);
                SetSecondary("RESTART", flow.Restart);
                hintText.text = "[ENTER] NEXT SECTOR    [R] RESTART";
                NarrativeChoice choice = flow.ClearChoice;
                if (choice != null && !flow.ChoiceResolved)
                {
                    promptText.gameObject.SetActive(true);
                    promptText.text = choice.Prompt.Text;
                    promptText.color = SpeakerColor(choice.Prompt.Speaker);
                    for (int i = 0; i < replyButtons.Length; i++)
                    {
                        bool exists = i < choice.Options.Count;
                        replyButtons[i].gameObject.SetActive(exists);
                        if (!exists) continue;
                        replyButtons[i].interactable = true;
                        ((Image)replyButtons[i].targetGraphic).color = ButtonIdle;
                        replyLabels[i].color = OperativeText;
                        replyLabels[i].text = $"[{i + 1}]  {choice.Options[i].Reply}";
                    }
                    SetPrimaryEnabled(false);
                    hintText.text = "[1] / [2] REPLY    [R] RESTART";
                }
            }
        }

        void SetPrimary(string label, Action action)
        {
            primaryLabel.text = label;
            primaryAction = action;
        }

        void SetSecondary(string label, Action action)
        {
            secondaryButton.gameObject.SetActive(label != null);
            secondaryLabel.text = label ?? "";
            secondaryAction = action;
        }

        void SetPrimaryEnabled(bool enabled)
        {
            primaryButton.interactable = enabled;
            ((Image)primaryButton.targetGraphic).color = enabled && flow != null && flow.IsClear && flow.ClearChoice != null ? ButtonReady : ButtonIdle;
            primaryLabel.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        // Colour-coded dialogue block (rich text, one row per line); also kept as plain text for tests.
        void SetDialogue(IReadOnlyList<NarrativeLine> lines)
        {
            if (lines == null || lines.Count == 0)
            {
                dialogueText.gameObject.SetActive(false);
                overlayNarrative = "";
                return;
            }
            var rich = new StringBuilder();
            var plain = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) { rich.Append('\n'); plain.Append('\n'); }
                rich.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(SpeakerColor(lines[i].Speaker))).Append('>')
                    .Append(lines[i].Text).Append("</color>");
                plain.Append(lines[i].Text);
            }
            dialogueText.gameObject.SetActive(true);
            dialogueText.text = rich.ToString();
            overlayNarrative = plain.ToString();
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

            // Below vitals: the run's Bond.
            RectTransform bond = Box("Bond", root, new Vector2(0f, 1f), new Vector2(32f, -128f), new Vector2(400f, 44f));
            AddImage(bond.gameObject, Panel);
            AccentBar(bond, Cyan, vertical: true);
            Label("Title", bond, "BOND", 18, TextDim, TextAnchor.MiddleLeft, new Vector2(22f, -10f), new Vector2(200f, 24f));
            bondText = Label("Value", bond, NarrativeRun.Bond.Value.ToString(), 26, Cyan, TextAnchor.MiddleRight, new Vector2(-18f, -6f), new Vector2(200f, 32f), right: true);
            bondText.fontStyle = FontStyle.Bold;

            // Bottom-centre: non-blocking arrival dialogue strip.
            RectTransform strip = Box("Dialogue Strip", root, new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(1200f, 64f));
            AddImage(strip.gameObject, new Color(0.02f, 0.03f, 0.05f, 0.7f)).raycastTarget = false;
            subtitleText = Label("Line", strip, "", 26, OperativeText, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(subtitleText.rectTransform, strip);
            subtitleText.rectTransform.offsetMin = new Vector2(28f, 0f);
            subtitleText.rectTransform.offsetMax = new Vector2(-28f, 0f);
            subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            subtitleStrip = strip.gameObject;
            subtitleStrip.SetActive(false);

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
            RectTransform card = Box("Card", (RectTransform)overlay.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860f, 560f));
            card.pivot = new Vector2(0.5f, 0.5f);
            AddImage(card.gameObject, new Color(0.025f, 0.04f, 0.065f, 0.94f));
            overlayAccent = AccentBar(card, Cyan, vertical: false);
            overlayTitle = Label("Title", card, "", 56, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -36f), new Vector2(860f, 72f), centre: true);
            overlayTitle.fontStyle = FontStyle.Bold;
            overlaySubtitle = Label("Subtitle", card, "", 22, TextDim, TextAnchor.MiddleCenter, new Vector2(0f, -110f), new Vector2(860f, 30f), centre: true);

            // Narrative: memories / ending lines, or the partner's question with two replies and his reaction.
            dialogueText = Label("Dialogue", card, "", 24, OperativeText, TextAnchor.UpperCenter, new Vector2(0f, -164f), new Vector2(780f, 240f), centre: true);
            dialogueText.horizontalOverflow = HorizontalWrapMode.Wrap;
            dialogueText.lineSpacing = 1.25f;
            dialogueText.supportRichText = true;
            promptText = Label("Prompt", card, "", 24, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -156f), new Vector2(780f, 36f), centre: true);
            promptText.horizontalOverflow = HorizontalWrapMode.Wrap;
            replyButtons = new Button[2];
            replyLabels = new Text[2];
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                replyButtons[i] = MakeButton(card, $"Reply {i + 1}", new Vector2(0f, -226f - i * 60f), new Vector2(780f, 50f), 20, top: true, out replyLabels[i]);
                replyLabels[i].fontStyle = FontStyle.Normal;
                replyButtons[i].onClick.AddListener(() => ChooseReply(index));
            }
            reactionText = Label("Reaction", card, "", 22, Cyan, TextAnchor.UpperCenter, new Vector2(0f, -350f), new Vector2(780f, 56f), centre: true);
            reactionText.horizontalOverflow = HorizontalWrapMode.Wrap;

            primaryButton = MakeButton(card, "Primary Button", new Vector2(-130f, 86f), new Vector2(240f, 56f), 24, top: false, out primaryLabel);
            primaryButton.onClick.AddListener(() => primaryAction?.Invoke());
            secondaryButton = MakeButton(card, "Restart Button", new Vector2(130f, 86f), new Vector2(240f, 56f), 24, top: false, out secondaryLabel);
            secondaryLabel.text = "RESTART";
            secondaryButton.onClick.AddListener(() => secondaryAction?.Invoke());
            hintText = Label("Hint", card, "", 16, TextDim, TextAnchor.MiddleCenter, new Vector2(0f, -524f), new Vector2(860f, 22f), centre: true);
            overlay.SetActive(false);
        }

        // Primary button sits left of centre when a secondary is shown; with one button, centre it.
        Button MakeButton(RectTransform card, string name, Vector2 position, Vector2 size, int fontSize, bool top, out Text label)
        {
            RectTransform rect = Box(name, card, new Vector2(0.5f, top ? 1f : 0f), position, size);
            rect.pivot = new Vector2(0.5f, top ? 1f : 0.5f);
            Image image = AddImage(rect.gameObject, ButtonIdle);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.7f, 1.7f, 1.7f, 1f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.disabledColor = Color.white;   // disabled look is set explicitly (dim fill and label)
            button.colors = colors;
            label = Label("Label", rect, "", fontSize, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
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
