using System;
using System.Collections.Generic;
using System.Text;
using TheBond.Narrative;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Code-built "high-tech corpo" uGUI HUD: thin pearl-ivory hairlines on obsidian panels.
    /// Top-left: operative HP, SECTOR · ZONE, Bond bar and tier, buff badges. Top-centre: sector title and the boss
    /// health bar while the sector boss is awake. Top-right: remaining threats. Bottom-centre: ability bar (RMB rail,
    /// dash, Q Bond Sync) and the arrival dialogue strip. Overlays: the buff-terminal card picker (three 2:3 sprite
    /// cards) and the end-of-sector card (ARENA CLEAR + reply, SIGNAL LOST, BODY SECURED).
    /// Keys: 1 / 2 reply, 1 / 2 / 3 install a terminal card, Esc closes the picker, R restarts, Enter continues.
    /// </summary>
    public class ArenaHud : MonoBehaviour
    {
        [Serializable]
        public struct CardArt
        {
            public string id;
            public Sprite sprite;
        }

        static readonly Color Ivory = new Color(0.93f, 0.91f, 0.86f);
        static readonly Color IvoryDim = new Color(0.93f, 0.91f, 0.86f, 0.62f);
        static readonly Color Hairline = new Color(0.93f, 0.91f, 0.86f, 0.5f);
        static readonly Color Obsidian = new Color(0.03f, 0.035f, 0.045f, 0.84f);
        static readonly Color ObsidianSolid = new Color(0.025f, 0.03f, 0.038f, 0.96f);
        static readonly Color Cyan = new Color(0.35f, 0.93f, 1f);
        static readonly Color Amber = new Color(1f, 0.66f, 0.25f);
        static readonly Color Purple = new Color(0.8f, 0.56f, 1f);
        static readonly Color Danger = new Color(1f, 0.32f, 0.3f);
        static readonly Color OperativeText = new Color(0.9f, 0.9f, 0.92f);
        static readonly Color PhysicalPartnerText = new Color(1f, 0.88f, 0.72f);
        static readonly Color ButtonIdle = new Color(0.93f, 0.91f, 0.86f, 0.08f);
        static readonly Color ButtonReady = new Color(0.35f, 0.93f, 1f, 0.35f);
        static readonly Color DebuffRed = new Color(1f, 0.25f, 0.42f);
        const float CardWidth = 940f, CardHeight = 560f;
        const float PickWidth = 300f, PickHeight = 450f, PickBand = 0.3f;

        /// <summary>Seconds each arrival line stays on screen.</summary>
        public const float SecondsPerLine = 3.5f;

        [SerializeField] ArenaFlow flow;
        [SerializeField] CardArt[] cardArt = Array.Empty<CardArt>();

        Font font;
        // Status panel
        Text zoneText, healthText, bondText, tierText;
        RectTransform healthFill, bondFill;
        Image healthFillImage, bondFillImage;
        RectTransform badgeRow;
        readonly List<string> badgeLabels = new List<string>();
        float nextBadgeTick;
        // Header, boss, threats
        Text sectorText, physicalText, digitalText, bossName;
        GameObject bossGroup;
        RectTransform bossFill;
        // Ability bar
        RectTransform railFill, dashFill, syncFill;
        Text railState, dashState, syncState;
        FrameLines syncFrame;
        // Dialogue strip
        GameObject subtitleStrip;
        Text subtitleText;
        // End card
        GameObject overlay;
        Text overlayTitle, overlaySubtitle, dialogueText, promptText, reactionText, hintText, primaryLabel, secondaryLabel;
        Image overlayAccent;
        Button primaryButton, secondaryButton;
        Button[] replyButtons;
        Text[] replyLabels;
        Action primaryAction, secondaryAction;
        string overlayNarrative = "";
        // Terminal picker
        GameObject picker;
        Button[] pickButtons;
        Image[] pickArt, pickRims;
        Text[] pickTitles, pickEffects, pickCategories;
        BuffTerminal openTerminal;

        string[] arrivalTexts = Array.Empty<string>();
        IReadOnlyList<NarrativeLine> arrival;
        int arrivalIndex = -1;
        float arrivalLineEnds;
        PlayerStats stats;
        PlayerAltFire altFire;
        PlayerMotor motor;
        PlayerBondSync bondSync;
        BondSynergy synergy;
        ZoneDirector zones;

        public void Configure(ArenaFlow arenaFlow) => flow = arenaFlow;
        public void ConfigureCardArt(CardArt[] art) => cardArt = art;

        // ------------------------------------------------------------------ Test-facing state
        public bool OverlayVisible => overlay != null && overlay.activeSelf;
        public string PrimaryButtonLabel => primaryLabel != null ? primaryLabel.text : null;
        public string OverlayTitle => overlayTitle != null ? overlayTitle.text : null;
        public string BondReadout => bondText != null ? bondText.text : null;
        public string BondTierLabel => tierText != null ? tierText.text : null;
        public string ZoneLabel => zoneText != null ? zoneText.text : null;
        public string SubtitleText => subtitleStrip != null && subtitleStrip.activeSelf ? subtitleText.text : null;
        public string[] ArrivalLineTexts => (string[])arrivalTexts.Clone();
        public string OverlayNarrative => overlayNarrative;
        public string ChoicePrompt => promptText != null && promptText.gameObject.activeSelf ? promptText.text : null;
        public string ReactionText => reactionText != null && reactionText.gameObject.activeSelf ? reactionText.text : null;
        public bool PrimaryButtonEnabled => primaryButton != null && primaryButton.interactable;
        public string SecondaryButtonLabel => secondaryButton != null && secondaryButton.gameObject.activeSelf ? secondaryLabel.text : null;
        public string[] BadgeLabels => badgeLabels.ToArray();
        public bool BossBarVisible => bossGroup != null && bossGroup.activeSelf;
        public string BossNameText => bossName != null ? bossName.text : null;
        public float BossFill01 => bossFill != null ? bossFill.anchorMax.x : 0f;
        public float RailFill01 => railFill != null ? railFill.anchorMax.x : 0f;
        public float DashFill01 => dashFill != null ? dashFill.anchorMax.x : 0f;
        public float SyncFill01 => syncFill != null ? syncFill.anchorMax.x : 0f;
        public string SyncStateText => syncState != null ? syncState.text : null;
        public bool TerminalPickerVisible => picker != null && picker.activeSelf;
        public BuffTerminal OpenTerminal => TerminalPickerVisible ? openTerminal : null;

        /// <summary>Titles of the cards on the open picker, for tests.</summary>
        public string[] TerminalCardTitles
        {
            get
            {
                var titles = new List<string>();
                if (TerminalPickerVisible)
                    for (int i = 0; i < pickButtons.Length; i++) if (pickButtons[i].gameObject.activeSelf) titles.Add(pickTitles[i].text);
                return titles.ToArray();
            }
        }

        /// <summary>Sprites shown on the open picker's cards, for tests.</summary>
        public Sprite[] TerminalCardSprites
        {
            get
            {
                var sprites = new List<Sprite>();
                if (TerminalPickerVisible)
                    for (int i = 0; i < pickButtons.Length; i++) if (pickButtons[i].gameObject.activeSelf) sprites.Add(pickArt[i].sprite);
                return sprites.ToArray();
            }
        }

        public Sprite SpriteFor(string id)
        {
            foreach (CardArt art in cardArt) if (art.id == id) return art.sprite;
            return null;
        }

        // ------------------------------------------------------------------ Lifecycle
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

        void OnDestroy()
        {
            if (stats != null) stats.StatusesChanged -= RefreshBadges;
            if (synergy != null) synergy.Changed -= OnSynergyChanged;
            if (zones != null)
                foreach (ZoneDirector.Zone zone in zones.Zones)
                    if (zone.terminal != null) zone.terminal.OpenRequested -= ShowPicker;
        }

        void Start()
        {
            if (flow == null) return;
            stats = flow.PlayerStats;
            if (flow.Player != null)
            {
                altFire = flow.Player.GetComponent<PlayerAltFire>();
                motor = flow.Player.GetComponent<PlayerMotor>();
                bondSync = flow.Player.GetComponent<PlayerBondSync>();
            }
            if (stats != null) stats.StatusesChanged += RefreshBadges;
            synergy = GetComponent<BondSynergy>();
            if (synergy != null) synergy.Changed += OnSynergyChanged;
            zones = GetComponent<ZoneDirector>();
            if (zones != null)
                foreach (ZoneDirector.Zone zone in zones.Zones)
                    if (zone.terminal != null) zone.terminal.OpenRequested += ShowPicker;
            RefreshBadges();
            OnSynergyChanged();
            arrival = flow.ArrivalLines;
            arrivalTexts = new string[arrival.Count];
            for (int i = 0; i < arrival.Count; i++) arrivalTexts[i] = arrival[i].Text;
            ShowArrivalLine(0);
            Update();
        }

        void OnBondChanged(int value)
        {
            if (bondText != null) bondText.text = value.ToString();
            if (bondFill != null) bondFill.anchorMax = new Vector2(Mathf.Clamp01(value / 100f), 1f);
        }

        void OnSynergyChanged()
        {
            if (synergy == null || tierText == null) { RefreshBadges(); return; }
            tierText.text = synergy.TierLabel;
            Color tier = synergy.Link == BondSynergy.PartnerLink.Synced ? Cyan : synergy.Link == BondSynergy.PartnerLink.Static ? Amber : Ivory;
            tierText.color = tier;
            bondFillImage.color = synergy.Link == BondSynergy.PartnerLink.Static ? Amber : Cyan;
            RefreshBadges();
        }

        // ------------------------------------------------------------------ Badges
        void RefreshBadges()
        {
            if (badgeRow == null) return;
            for (int i = badgeRow.childCount - 1; i >= 0; i--)
            {
                GameObject old = badgeRow.GetChild(i).gameObject;
                old.transform.SetParent(null, false);
                if (Application.isPlaying) Destroy(old); else DestroyImmediate(old);
            }
            badgeLabels.Clear();
            float x = 0f, y = 0f;
            void Add(string text, Color accent, bool debuff)
            {
                float width = MeasureBadge(text);
                if (x > 0f && x + width > 520f) { x = 0f; y -= 30f; }
                Badge(text, accent, debuff, x, y, width);
                x += width + 6f;
            }
            if (stats != null)
                foreach (ActiveStatus status in stats.ActiveStatuses)
                {
                    string label = status.Label;
                    if (!float.IsInfinity(status.Remaining)) label += $"  {Mathf.CeilToInt(status.Remaining)}s";
                    Color accent = status.IsDebuff ? (status.AccentColor.maxColorComponent > 0f ? status.AccentColor : DebuffRed) : status.AccentColor;
                    Add(label, accent, status.IsDebuff);
                }
            if (synergy != null)
            {
                if (synergy.Link == BondSynergy.PartnerLink.Synced) Add("PARTNER SYNC +25%", Cyan, false);
                else if (synergy.Link == BondSynergy.PartnerLink.Static) Add("PARTNER STATIC -15%", DebuffRed, true);
            }
        }

        float MeasureBadge(string text)
        {
            var settings = new TextGenerationSettings
            {
                font = font, fontSize = 13, fontStyle = FontStyle.Bold, scaleFactor = 1f, richText = false,
                horizontalOverflow = HorizontalWrapMode.Overflow, verticalOverflow = VerticalWrapMode.Overflow,
                generateOutOfBounds = true, pivot = Vector2.zero, color = Color.white,
            };
            return Mathf.Ceil(new TextGenerator().GetPreferredWidth(text, settings)) + 22f;
        }

        void Badge(string text, Color accent, bool debuff, float x, float y, float width)
        {
            accent.a = 1f;
            RectTransform badge = Box("Badge", badgeRow, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, 24f));
            Frame(badge, debuff ? new Color(0.18f, 0.03f, 0.07f, 0.88f) : Obsidian, new Color(accent.r, accent.g, accent.b, 0.85f), 1f);
            Text label = Label("Label", badge, text, 13, Color.Lerp(accent, Color.white, 0.45f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(label.rectTransform, badge);
            label.fontStyle = FontStyle.Bold;
            badgeLabels.Add(text);
        }

        // ------------------------------------------------------------------ Arrival lines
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

        // ------------------------------------------------------------------ Terminal picker
        void ShowPicker(BuffTerminal terminal)
        {
            if (flow != null && (flow.IsClear || flow.IsGameOver)) return;
            openTerminal = terminal;
            IReadOnlyList<StatusEffect> offer = terminal.Offer;
            for (int i = 0; i < pickButtons.Length; i++)
            {
                bool shown = i < offer.Count;
                pickButtons[i].gameObject.SetActive(shown);
                if (!shown) continue;
                StatusEffect card = offer[i];
                Color rim = UpgradeCardText.Rim(card.Id);
                pickRims[i].color = rim;
                pickArt[i].sprite = SpriteFor(card.Id);
                pickArt[i].color = pickArt[i].sprite != null ? Color.white : new Color(0.12f, 0.14f, 0.18f, 1f);
                pickTitles[i].text = card.Label;
                pickEffects[i].text = UpgradeCardText.Effect(card.Id);
                pickCategories[i].text = $"[{i + 1}]  {UpgradeCardText.CategoryLabel(card.Id)}";
                pickCategories[i].color = rim;
            }
            float span = (offer.Count - 1) * (PickWidth + 40f);
            for (int i = 0; i < offer.Count && i < pickButtons.Length; i++)
                ((RectTransform)pickButtons[i].transform).anchoredPosition = new Vector2(-span / 2f + i * (PickWidth + 40f), -10f);
            picker.SetActive(true);
        }

        /// <summary>Installs card 0, 1 or 2 from the open terminal (same as clicking it or pressing 1 / 2 / 3).</summary>
        public void PickTerminalCard(int index)
        {
            if (!TerminalPickerVisible || openTerminal == null) return;
            if (openTerminal.Install(index, stats)) ClosePicker();
        }

        /// <summary>Closes the picker without installing (the terminal stays ready; E reopens it).</summary>
        public void ClosePicker()
        {
            picker.SetActive(false);
            openTerminal = null;
        }

        // ------------------------------------------------------------------ Clear card
        /// <summary>Picks reply 0 or 1 on the clear card (same as clicking it or pressing 1 / 2).</summary>
        public void ChooseReply(int index)
        {
            if (flow == null || !OverlayVisible || flow.ChoiceResolved) return;
            NarrativeOption? picked = flow.Choose(index);
            if (!picked.HasValue) return;
            for (int i = 0; i < replyButtons.Length; i++)
            {
                replyButtons[i].interactable = false;
                ((Image)replyButtons[i].targetGraphic).color = i == index ? ButtonReady : new Color(1f, 1f, 1f, 0.03f);
                replyLabels[i].color = i == index ? Color.white : IvoryDim;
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
                healthFillImage.color = fraction > 0.3f ? Ivory : Danger;
                healthText.text = $"{Mathf.CeilToInt(player.CurrentHealth)} / {Mathf.CeilToInt(player.MaxHealth)}";
            }
            int zone = zones != null ? zones.CurrentZone : 1;
            int zoneCount = zones != null ? Mathf.Max(1, zones.ZoneCount) : 1;
            zoneText.text = $"SECTOR {Mathf.Max(1, flow.SectorNumber):00}  ·  ZONE {zone}/{zoneCount}";
            sectorText.text = flow.SectorTitle;
            physicalText.text = $"PHYSICAL  {flow.RemainingEnemies(DamageDomain.Physical)}";
            digitalText.text = $"DIGITAL  {flow.RemainingEnemies(DamageDomain.Digital)}";
            UpdateBoss();
            UpdateAbilities();

            if (stats != null && Time.unscaledTime >= nextBadgeTick)
            {
                nextBadgeTick = Time.unscaledTime + 0.25f;
                foreach (ActiveStatus status in stats.ActiveStatuses)
                    if (!float.IsInfinity(status.Remaining)) { RefreshBadges(); break; }
            }

            bool ended = flow.IsClear || flow.IsGameOver;
            if (ended && TerminalPickerVisible) ClosePicker();
            if (ended && !overlay.activeSelf) ShowOverlay();
            if (!ended && subtitleStrip.activeSelf && Time.unscaledTime >= arrivalLineEnds)
                ShowArrivalLine(arrivalIndex + 1);
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            bool one = keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame;
            bool two = keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame;
            bool three = keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame;
            if (TerminalPickerVisible)
            {
                if (one) PickTerminalCard(0);
                else if (two) PickTerminalCard(1);
                else if (three) PickTerminalCard(2);
                else if (keyboard.escapeKey.wasPressedThisFrame) ClosePicker();
                return;
            }
            if (!ended) return;
            if (flow.IsClear && !flow.ChoiceResolved)
            {
                if (one) ChooseReply(0);
                else if (two) ChooseReply(1);
            }
            if (keyboard.rKey.wasPressedThisFrame && (flow.IsGameOver || !flow.IsFinalSector))
                flow.Restart();
            else if (flow.IsClear && flow.ReadyToAdvance && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                flow.LoadNextSector();
        }

        void UpdateBoss()
        {
            bool active = zones != null && zones.BossActive;
            if (bossGroup.activeSelf != active) bossGroup.SetActive(active);
            if (!active) return;
            Health boss = zones.BossHealth;
            bossName.text = zones.BossDisplayName;
            bossFill.anchorMax = new Vector2(boss.MaxHealth > 0f ? Mathf.Clamp01(boss.CurrentHealth / boss.MaxHealth) : 0f, 1f);
        }

        void UpdateAbilities()
        {
            float rail = altFire != null ? 1f - altFire.AltFireCooldownNormalized : 1f;
            float dash = motor != null ? 1f - motor.DashCooldownNormalized : 1f;
            float sync = bondSync != null ? bondSync.BondSyncCharge01 : 0f;
            railFill.anchorMax = new Vector2(rail, 1f);
            dashFill.anchorMax = new Vector2(dash, 1f);
            syncFill.anchorMax = new Vector2(sync, 1f);
            railState.text = rail >= 1f ? "READY" : "";
            dashState.text = dash >= 1f ? "READY" : "";
            bool ready = bondSync != null && bondSync.IsSyncReady;
            syncState.text = ready ? "READY" : $"{Mathf.FloorToInt(sync * 100f)}%";
            float glow = ready ? 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
            syncFrame.color = ready ? new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f + 0.45f * glow) : Hairline;
            syncState.color = ready ? Cyan : IvoryDim;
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
                SetSecondary(flow.SectorNumber > 1 ? "RETRY RUN" : null, flow.RetryRun);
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
                if (flow.ClearChoice != null && flow.ChoiceResolved && flow.ChosenOption.HasValue)
                {
                    reactionText.gameObject.SetActive(true);
                    reactionText.text = flow.ChosenOption.Value.Reaction.Text;
                    reactionText.color = SpeakerColor(flow.ChosenOption.Value.Reaction.Speaker);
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

        // ------------------------------------------------------------------ Layout
        void BuildCanvas()
        {
            var canvasObject = new GameObject("HUD Canvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            scaler.referencePixelsPerUnit = 100f;
            canvasObject.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)canvasObject.transform;

            // Top-left: operative status.
            RectTransform status = Box("Operative Status", root, new Vector2(0f, 1f), new Vector2(28f, -28f), new Vector2(460f, 146f));
            Frame(status, Obsidian, Hairline, 1f);
            Corner(status, Cyan);
            zoneText = Label("Zone", status, "", 15, IvoryDim, TextAnchor.MiddleLeft, new Vector2(20f, -10f), new Vector2(300f, 22f));
            zoneText.fontStyle = FontStyle.Bold;
            Label("HP Title", status, "OPERATIVE", 13, IvoryDim, TextAnchor.MiddleLeft, new Vector2(20f, -38f), new Vector2(200f, 20f));
            healthText = Label("HP Value", status, "", 20, Ivory, TextAnchor.MiddleRight, new Vector2(-20f, -36f), new Vector2(200f, 24f), right: true);
            healthText.fontStyle = FontStyle.Bold;
            healthFill = Bar(status, "HP Bar", new Vector2(20f, -64f), 420f, 8f, Ivory, out healthFillImage);
            Label("Bond Title", status, "BOND", 13, IvoryDim, TextAnchor.MiddleLeft, new Vector2(20f, -84f), new Vector2(120f, 20f));
            tierText = Label("Bond Tier", status, "BALANCED", 13, Ivory, TextAnchor.MiddleLeft, new Vector2(84f, -84f), new Vector2(240f, 20f));
            tierText.fontStyle = FontStyle.Bold;
            bondText = Label("Bond Value", status, NarrativeRun.Bond.Value.ToString(), 20, Cyan, TextAnchor.MiddleRight, new Vector2(-20f, -82f), new Vector2(120f, 24f), right: true);
            bondText.fontStyle = FontStyle.Bold;
            bondFill = Bar(status, "Bond Bar", new Vector2(20f, -112f), 420f, 6f, Cyan, out bondFillImage);
            foreach (float tick in new[] { 0.35f, 0.65f })
            {
                RectTransform t = Box("Tier Tick", status, new Vector2(0f, 1f), new Vector2(20f + 420f * tick, -108f), new Vector2(1f, 14f));
                AddImage(t.gameObject, Hairline).raycastTarget = false;
            }
            Label("Bond Low", status, "COLD", 10, IvoryDim, TextAnchor.MiddleLeft, new Vector2(20f, -124f), new Vector2(60f, 14f));
            Label("Bond High", status, "SYNC", 10, IvoryDim, TextAnchor.MiddleRight, new Vector2(-20f, -124f), new Vector2(60f, 14f), right: true);
            badgeRow = Box("Status Badges", root, new Vector2(0f, 1f), new Vector2(28f, -184f), new Vector2(540f, 24f));

            // Top-centre: sector title and the boss bar.
            sectorText = Label("Sector", root, "", 17, IvoryDim, TextAnchor.MiddleCenter, new Vector2(0f, -24f), new Vector2(900f, 24f), centre: true);
            sectorText.fontStyle = FontStyle.Bold;
            RectTransform boss = Box("Boss Bar", root, new Vector2(0.5f, 1f), new Vector2(0f, -58f), new Vector2(760f, 58f));
            Frame(boss, Obsidian, Hairline, 1f);
            bossName = Label("Boss Name", boss, "", 18, Ivory, TextAnchor.MiddleCenter, new Vector2(0f, -6f), new Vector2(740f, 24f), centre: true);
            bossName.fontStyle = FontStyle.Bold;
            bossFill = Bar(boss, "Boss Health", new Vector2(20f, -36f), 720f, 10f, Danger, out _);
            bossGroup = boss.gameObject;
            bossGroup.SetActive(false);

            // Top-right: threats.
            RectTransform threats = Box("Threats", root, new Vector2(1f, 1f), new Vector2(-28f, -28f), new Vector2(240f, 74f));
            Frame(threats, Obsidian, Hairline, 1f);
            physicalText = Label("Physical", threats, "", 18, Amber, TextAnchor.MiddleRight, new Vector2(-18f, -10f), new Vector2(210f, 24f), right: true);
            digitalText = Label("Digital", threats, "", 18, Purple, TextAnchor.MiddleRight, new Vector2(-18f, -40f), new Vector2(210f, 24f), right: true);

            // Bottom-centre: ability bar.
            RectTransform abilities = Box("Ability Bar", root, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(716f, 62f));
            abilities.pivot = new Vector2(0.5f, 0f);
            railFill = AbilitySlot(abilities, "RMB  RAIL", 0, Amber, out railState, out _);
            dashFill = AbilitySlot(abilities, "SPACE / SHIFT  DASH", 1, Ivory, out dashState, out _);
            syncFill = AbilitySlot(abilities, "Q  BOND SYNC", 2, Cyan, out syncState, out syncFrame);

            // Bottom-centre (above the abilities): arrival dialogue strip.
            RectTransform strip = Box("Dialogue Strip", root, new Vector2(0.5f, 0f), new Vector2(0f, 108f), new Vector2(1160f, 54f));
            strip.pivot = new Vector2(0.5f, 0f);
            Frame(strip, new Color(0.02f, 0.025f, 0.035f, 0.72f), new Color(1f, 1f, 1f, 0.18f), 1f);
            subtitleText = Label("Line", strip, "", 22, OperativeText, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(subtitleText.rectTransform, strip);
            subtitleText.rectTransform.offsetMin = new Vector2(24f, 0f);
            subtitleText.rectTransform.offsetMax = new Vector2(-24f, 0f);
            subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            subtitleStrip = strip.gameObject;
            subtitleStrip.SetActive(false);

            BuildPicker(root);
            BuildEndCard(root);
        }

        RectTransform AbilitySlot(RectTransform parent, string title, int index, Color accent, out Text state, out FrameLines frame)
        {
            RectTransform slot = Box(title, parent, new Vector2(0f, 1f), new Vector2(index * 244f, 0f), new Vector2(228f, 62f));
            frame = Frame(slot, Obsidian, Hairline, 1f);
            Label("Key", slot, title, 13, Ivory, TextAnchor.MiddleLeft, new Vector2(14f, -10f), new Vector2(170f, 20f)).fontStyle = FontStyle.Bold;
            state = Label("State", slot, "", 12, IvoryDim, TextAnchor.MiddleRight, new Vector2(-14f, -10f), new Vector2(80f, 20f), right: true);
            state.fontStyle = FontStyle.Bold;
            return Bar(slot, "Charge", new Vector2(14f, -42f), 200f, 6f, accent, out _);
        }

        void BuildPicker(RectTransform root)
        {
            picker = Stretch(new GameObject("Terminal Picker", typeof(RectTransform)).GetComponent<RectTransform>(), root).gameObject;
            AddImage(picker, new Color(0.01f, 0.012f, 0.02f, 0.55f));
            var pickerRect = (RectTransform)picker.transform;
            Text header = Label("Header", pickerRect, "BUFF TERMINAL  //  INSTALL ONE AUGMENT", 22, Ivory, TextAnchor.MiddleCenter, new Vector2(0f, -150f), new Vector2(1000f, 30f), centre: true);
            header.fontStyle = FontStyle.Bold;
            RectTransform rule = Box("Rule", pickerRect, new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(120f, 1f));
            rule.pivot = new Vector2(0.5f, 1f);
            AddImage(rule.gameObject, Hairline);
            pickButtons = new Button[BuffTerminal.OfferSize];
            pickArt = new Image[BuffTerminal.OfferSize];
            pickRims = new Image[BuffTerminal.OfferSize];
            pickTitles = new Text[BuffTerminal.OfferSize];
            pickEffects = new Text[BuffTerminal.OfferSize];
            pickCategories = new Text[BuffTerminal.OfferSize];
            for (int i = 0; i < pickButtons.Length; i++)
            {
                int index = i;
                RectTransform rim = Box($"Card {i + 1}", pickerRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PickWidth + 4f, PickHeight + 4f));
                rim.pivot = new Vector2(0.5f, 0.5f);
                pickRims[i] = AddImage(rim.gameObject, Ivory);
                var button = rim.gameObject.AddComponent<Button>();
                button.targetGraphic = pickRims[i];
                ColorBlock colors = button.colors;
                colors.normalColor = new Color(0.62f, 0.62f, 0.62f, 0.7f);
                colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
                colors.selectedColor = colors.normalColor;
                colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
                button.colors = colors;
                button.onClick.AddListener(() => PickTerminalCard(index));
                pickButtons[i] = button;

                RectTransform art = Stretch(new GameObject("Art", typeof(RectTransform)).GetComponent<RectTransform>(), rim);
                art.offsetMin = new Vector2(2f, 2f);
                art.offsetMax = new Vector2(-2f, -2f);
                pickArt[i] = AddImage(art.gameObject, Color.white);
                pickArt[i].raycastTarget = false;

                // Bottom 30% obsidian band with category, title and one-line effect.
                RectTransform band = new GameObject("Band", typeof(RectTransform)).GetComponent<RectTransform>();
                band.SetParent(art, false);
                band.anchorMin = Vector2.zero;
                band.anchorMax = new Vector2(1f, PickBand);
                band.offsetMin = Vector2.zero;
                band.offsetMax = Vector2.zero;
                AddImage(band.gameObject, new Color(0.02f, 0.024f, 0.03f, 0.9f)).raycastTarget = false;
                RectTransform bandLine = Box("Band Line", band, new Vector2(0f, 1f), Vector2.zero, new Vector2(PickWidth - 4f, 1f));
                AddImage(bandLine.gameObject, Hairline).raycastTarget = false;
                pickCategories[i] = Label("Category", band, "", 11, Cyan, TextAnchor.MiddleLeft, new Vector2(16f, -10f), new Vector2(260f, 16f));
                pickCategories[i].fontStyle = FontStyle.Bold;
                pickTitles[i] = Label("Title", band, "", 19, Ivory, TextAnchor.MiddleLeft, new Vector2(16f, -30f), new Vector2(268f, 26f));
                pickTitles[i].fontStyle = FontStyle.Bold;
                pickEffects[i] = Label("Effect", band, "", 14, IvoryDim, TextAnchor.UpperLeft, new Vector2(16f, -62f), new Vector2(264f, 60f));
                pickEffects[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                rim.gameObject.SetActive(false);
            }
            Text hint = Label("Hint", pickerRect, "[1] [2] [3] INSTALL      [ESC] CLOSE", 15, IvoryDim, TextAnchor.MiddleCenter, new Vector2(0f, 160f), new Vector2(800f, 22f), centre: true);
            RectTransform hintRect = hint.rectTransform;
            hintRect.anchorMin = hintRect.anchorMax = hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 190f);
            picker.SetActive(false);
        }

        void BuildEndCard(RectTransform root)
        {
            overlay = Stretch(new GameObject("Overlay", typeof(RectTransform)).GetComponent<RectTransform>(), root).gameObject;
            AddImage(overlay, new Color(0.01f, 0.012f, 0.02f, 0.62f));
            RectTransform card = Box("Card", (RectTransform)overlay.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(CardWidth, CardHeight));
            card.pivot = new Vector2(0.5f, 0.5f);
            Frame(card, ObsidianSolid, Hairline, 1f);
            overlayAccent = AddImage(Box("Accent", card, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(CardWidth, 3f)).gameObject, Cyan);
            ((RectTransform)overlayAccent.transform).pivot = new Vector2(0.5f, 1f);
            overlayTitle = Label("Title", card, "", 52, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -34f), new Vector2(CardWidth, 68f), centre: true);
            overlayTitle.fontStyle = FontStyle.Bold;
            overlaySubtitle = Label("Subtitle", card, "", 18, IvoryDim, TextAnchor.MiddleCenter, new Vector2(0f, -104f), new Vector2(CardWidth, 26f), centre: true);
            dialogueText = Label("Dialogue", card, "", 22, OperativeText, TextAnchor.UpperCenter, new Vector2(0f, -156f), new Vector2(780f, 220f), centre: true);
            dialogueText.horizontalOverflow = HorizontalWrapMode.Wrap;
            dialogueText.lineSpacing = 1.25f;
            dialogueText.supportRichText = true;
            promptText = Label("Prompt", card, "", 22, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -150f), new Vector2(780f, 34f), centre: true);
            promptText.horizontalOverflow = HorizontalWrapMode.Wrap;
            replyButtons = new Button[2];
            replyLabels = new Text[2];
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                replyButtons[i] = MakeButton(card, $"Reply {i + 1}", new Vector2(0f, -200f - i * 58f), new Vector2(820f, 48f), 19, top: true, out replyLabels[i]);
                replyLabels[i].fontStyle = FontStyle.Normal;
                replyButtons[i].onClick.AddListener(() => ChooseReply(index));
            }
            reactionText = Label("Reaction", card, "", 20, Cyan, TextAnchor.UpperCenter, new Vector2(0f, -324f), new Vector2(820f, 30f), centre: true);
            reactionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            primaryButton = MakeButton(card, "Primary Button", new Vector2(-130f, 84f), new Vector2(240f, 52f), 21, top: false, out primaryLabel);
            primaryButton.onClick.AddListener(() => primaryAction?.Invoke());
            secondaryButton = MakeButton(card, "Restart Button", new Vector2(130f, 84f), new Vector2(240f, 52f), 21, top: false, out secondaryLabel);
            secondaryLabel.text = "RESTART";
            secondaryButton.onClick.AddListener(() => secondaryAction?.Invoke());
            RectTransform hint = Box("Hint", card, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(CardWidth, 22f));
            hint.pivot = new Vector2(0.5f, 0.5f);
            hintText = Label("Text", hint, "", 14, IvoryDim, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(hintText.rectTransform, hint);
            overlay.SetActive(false);
        }

        void LateUpdate()
        {
            if (overlay == null || !overlay.activeSelf) return;
            ((RectTransform)primaryButton.transform).anchoredPosition = new Vector2(secondaryButton.gameObject.activeSelf ? -130f : 0f, 84f);
        }

        Button MakeButton(RectTransform card, string name, Vector2 position, Vector2 size, int fontSize, bool top, out Text label)
        {
            RectTransform rect = Box(name, card, new Vector2(0.5f, top ? 1f : 0f), position, size);
            rect.pivot = new Vector2(0.5f, top ? 1f : 0.5f);
            Frame(rect, ButtonIdle, Hairline, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            Image target = rect.GetComponent<Image>();
            target.raycastTarget = true;
            button.targetGraphic = target;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(2.2f, 2.2f, 2.2f, 2.2f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.disabledColor = Color.white;
            button.colors = colors;
            label = Label("Label", rect, "", fontSize, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(label.rectTransform, rect);
            label.fontStyle = FontStyle.Bold;
            return button;
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            var eventSystem = new GameObject("EventSystem", typeof(EventSystem));
            eventSystem.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        // ------------------------------------------------------------------ Widgets
        /// <summary>Four hairline edges of a framed panel, recolourable as one.</summary>
        sealed class FrameLines
        {
            public readonly Image[] Edges;
            public FrameLines(Image[] edges) { Edges = edges; }
            public Color color { set { foreach (Image e in Edges) e.color = value; } }
        }

        /// <summary>Panel fill (an Image on the rect itself) plus four crisp hairline edges.</summary>
        static FrameLines Frame(RectTransform rect, Color fill, Color line, float thickness)
        {
            Image background = rect.GetComponent<Image>();
            if (background == null) background = rect.gameObject.AddComponent<Image>();
            background.color = fill;
            background.raycastTarget = false;
            var edges = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var edge = new GameObject("Hairline", typeof(RectTransform)).GetComponent<RectTransform>();
                edge.SetParent(rect, false);
                bool horizontal = i < 2;
                edge.anchorMin = i == 0 ? new Vector2(0f, 1f) : Vector2.zero;
                edge.anchorMax = i == 1 ? new Vector2(1f, 0f) : i == 2 ? new Vector2(0f, 1f) : Vector2.one;
                if (i == 3) edge.anchorMin = new Vector2(1f, 0f);
                edge.pivot = i == 0 ? new Vector2(0.5f, 1f) : i == 1 ? new Vector2(0.5f, 0f) : i == 2 ? new Vector2(0f, 0.5f) : new Vector2(1f, 0.5f);
                edge.anchoredPosition = Vector2.zero;
                edge.sizeDelta = horizontal ? new Vector2(0f, thickness) : new Vector2(thickness, 0f);
                edges[i] = AddImage(edge.gameObject, line);
                edges[i].raycastTarget = false;
            }
            return new FrameLines(edges);
        }

        static void Corner(RectTransform rect, Color accent)
        {
            RectTransform tick = Box("Corner", rect, new Vector2(0f, 1f), Vector2.zero, new Vector2(18f, 2f));
            AddImage(tick.gameObject, accent).raycastTarget = false;
            RectTransform tick2 = Box("Corner V", rect, new Vector2(0f, 1f), Vector2.zero, new Vector2(2f, 18f));
            AddImage(tick2.gameObject, accent).raycastTarget = false;
        }

        static RectTransform Bar(RectTransform parent, string name, Vector2 position, float width, float height, Color color, out Image fillImage)
        {
            RectTransform back = Box(name, parent, new Vector2(0f, 1f), position, new Vector2(width, height));
            AddImage(back.gameObject, new Color(1f, 1f, 1f, 0.08f)).raycastTarget = false;
            RectTransform fill = Stretch(new GameObject("Fill", typeof(RectTransform)).GetComponent<RectTransform>(), back);
            fillImage = AddImage(fill.gameObject, color);
            fillImage.raycastTarget = false;
            return fill;
        }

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

        static Image AddImage(GameObject go, Color color)
        {
            var image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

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
