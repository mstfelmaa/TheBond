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
    /// Top-left: operative HP, SECTOR · ZONE, Bond bar and tier, buff badges. Top-centre: sector title, the boss
    /// health bar while the sector boss is awake, the Sector 01 onboarding strip and the non-pausing radio comms
    /// banner. Top-right: remaining threats, then run RAM and saved CPU. Bottom-left: weapon slots. Bottom-centre: ability
    /// bar (RMB rail, dash, Q Bond Sync) and the arrival dialogue strip. In the world: floating "+12 RAM" / "+1 CPU" and
    /// "IMMUNE" cues (ArenaHud.Run.cs). Overlays: the buff-terminal card picker (three 2:3 sprite cards,
    /// pick cost, REROLL), the Esc pause menu (ArenaHud.Run.cs) and the end-of-sector card (ARENA CLEAR + reply,
    /// SIGNAL LOST, BODY SECURED, with CPU saved and ARMORY / MAIN MENU).
    /// Keys: 1 / 2 reply, 1 / 2 / 3 install a terminal card, R rerolls it, Esc closes the picker or toggles pause,
    /// R restarts after the sector ends, Enter continues.
    /// </summary>
    public partial class ArenaHud : MonoBehaviour
    {
        [Serializable]
        public struct CardArt
        {
            public string id;
            public Sprite sprite;
        }

        static readonly Color Ivory = new Color(0.93f, 0.91f, 0.86f);
        static readonly Color IvoryDim = new Color(0.93f, 0.91f, 0.86f, 0.85f);
        static readonly Color Hairline = new Color(0.95f, 0.93f, 0.88f, 1f);   // pearl-ivory 2 px border
        static readonly Color Obsidian = new Color(0.016f, 0.018f, 0.024f, 0.91f);   // 91% opaque near-black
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
        static readonly Color MemoryText = new Color(1f, 0.86f, 0.62f);
        /// <summary>Panel border thickness (px at 1080p), ability slot size and the badge row width.</summary>
        const float Border = 2f, SlotWidth = 250f, SlotHeight = 90f, SlotGap = 14f, BadgeRowWidth = 640f;
        /// <summary>Smallest font any HUD label uses at the 1920x1080 reference (secondary labels).</summary>
        public const int MinFontSize = 22;
        /// <summary>Compact header labels (top-left SECTOR · ZONE, top-centre sector title) sit under MinFontSize.</summary>
        public const int ZoneFontSize = 18, SectorTitleFontSize = 20;
        const float CardWidth = 940f, CardHeight = 560f;
        // Buff card row (design units; each card is laid out at a uniform scale, see LayoutCards).
        const float PickWidth = 360f, PickHeight = 540f, PickBand = 0.3f;
        /// <summary>Most cards the row can show at once (the terminal offers 3; 4 fits too).</summary>
        public const int MaxCards = 4;
        /// <summary>Card width target as a share of the canvas width, the gap between cards, and the safe areas the row
        /// keeps clear: side margins, the HP / Bond / badge block above, the hint and ability bar below.</summary>
        /// <summary>Card art height as a share of the card face. The art keeps its 2:3 sprite aspect and hangs from the
        /// top edge; at 0.88 the lowest emblem in the set (~78% down the sprite) ends above the band (top 70% of the card).</summary>
        public const float CardArtScale = 0.88f;
        public const float CardWidthShare = 0.23f, CardGap = 48f, CardSideMargin = 60f, CardTopReserve = 320f, CardBottomReserve = 170f;
        /// <summary>Seconds each radio comms line stays on the banner.</summary>
        public const float CommsSeconds = 4f;

        /// <summary>Seconds each arrival line stays on screen.</summary>
        public const float SecondsPerLine = 3.5f;

        [SerializeField] ArenaFlow flow;
        [SerializeField] CardArt[] cardArt = Array.Empty<CardArt>();

        Font font;
        // Status panel
        Text zoneText, healthText, bondText, tierText;
        RectTransform healthFill, bondFill;
        // Overload Shield (CORE PlayerUpgradeEffects.CurrentShield / MaxShield via WeaponAndReloadBridge): thin bar over HP.
        static readonly Color OperativeShieldFill = new Color(0.55f, 0.95f, 0.9f);
        RectTransform operativeShieldFill;
        GameObject operativeShieldBar;
        public bool OperativeShieldVisible => operativeShieldBar != null && operativeShieldBar.activeSelf;
        public float OperativeShieldFill01 => operativeShieldFill != null ? operativeShieldFill.anchorMax.x : 0f;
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
        Text railKey;
        FrameLines railFrame;
        bool lowEnergyPulse;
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
        // Comms banner and memory prompt
        RectTransform hudRoot;
        Text pickHint;
        Vector2 cardLayoutSize;
        int cardLayoutCount;
        GameObject commsGroup, memoryPrompt;
        Text memoryPromptText;
        Text commsText, commsChannel;
        MemoryNode[] memoryNodes = Array.Empty<MemoryNode>();
        readonly Queue<(string channel, NarrativeLine line)> commsQueue = new Queue<(string, NarrativeLine)>();
        float commsEnds;
        bool bossAnnounced;

        string[] arrivalTexts = Array.Empty<string>();
        IReadOnlyList<NarrativeLine> arrival;
        int arrivalIndex = -1;
        float arrivalLineEnds;
        PlayerStats stats;
        PlayerAltFire altFire;
        PlayerMotor motor;
        // Picker pause: player controls switched off while the terminal picker freezes time, and the frame they come back on.
        readonly List<Behaviour> pausedControls = new List<Behaviour>();
        bool pausedForPicker;
        int resumeControlsFrame = -1;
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
        /// <summary>The bottom RMB slot's key label ("RMB  RAIL" / "RMB  BLAST" / "RMB  SPIN" for the equipped weapon).</summary>
        /// <summary>RMB slot as "RMB  RAIL" / "RMB  BLAST" / "RMB  SPIN" (key badge + skill name).</summary>
        public string RmbAbilityLabel => railKey != null ? railCard.Badge.text + "  " + railKey.text : null;
        /// <summary>True while Soul Energy is under 20% and the RMB slot pulses amber.</summary>
        public bool LowEnergyPulse => lowEnergyPulse;
        /// <summary>The off-screen waypoint arrows on the HUD canvas.</summary>
        public OffscreenWaypoints Waypoints { get; private set; }

        /// <summary>RMB skill name of each weapon: Handgun rail, Shotgun concussion blast, Blade whirlwind spin.</summary>
        public static string RmbLabelFor(WeaponId weapon) => weapon switch
        {
            WeaponId.Shotgun => "RMB  BLAST",
            WeaponId.MeleeBlade => "RMB  SPIN",
            _ => "RMB  RAIL"
        };
        public float DashFill01 => dashFill != null ? dashFill.anchorMax.x : 0f;
        public float SyncFill01 => syncFill != null ? syncFill.anchorMax.x : 0f;
        public string SyncStateText => syncState != null ? syncState.text : null;
        public bool TerminalPickerVisible => picker != null && picker.activeSelf;
        /// <summary>True while the buff terminal picker holds the game paused (Time.timeScale 0, player controls off).</summary>
        public bool PausedForPicker => pausedForPicker;
        public BuffTerminal OpenTerminal => TerminalPickerVisible ? openTerminal : null;
        public bool MemoryPromptVisible => memoryPrompt != null && memoryPrompt.activeSelf;
        public bool CommsVisible => commsGroup != null && commsGroup.activeSelf;
        public string CommsText => CommsVisible ? commsText.text : null;
        public string CommsChannel => CommsVisible ? commsChannel.text : null;
        /// <summary>Comms lines sent to the banner this visit (oldest first, queued lines included), for tests.</summary>
        public List<string> CommsHistory { get; } = new List<string>();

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

        /// <summary>Card art for <paramref name="id"/>: serialized art, else Resources/CardArt/Card_{id}, else null.</summary>
        public Sprite SpriteFor(string id) => ArtFor(id);

        // ------------------------------------------------------------------ Lifecycle
        void Awake()
        {
            Time.timeScale = 1f;   // a fresh arena never starts frozen, whatever the last scene left behind
            font = UiFont.Load();
            BuildCanvas();
            EnsureEventSystem();
        }

        void OnEnable()
        {
            NarrativeRun.Bond.Changed += OnBondChanged;
            OnBondChanged(NarrativeRun.Bond.Value);
        }

        void OnDisable()
        {
            NarrativeRun.Bond.Changed -= OnBondChanged;
            ReleasePauses();
            UpdatePickerBlur(0f);
        }

        void OnDestroy()
        {
            CleanupPickerBlur();
            ReleasePauses();
            StopRunHud();
            StopSoulHud();
            StopOnboarding();
            if (stats != null) stats.StatusesChanged -= RefreshBadges;
            if (synergy != null) synergy.Changed -= OnSynergyChanged;
            if (zones != null)
            {
                foreach (ZoneDirector.Zone zone in zones.Zones)
                    if (zone.terminal != null) zone.terminal.OpenRequested -= ShowPicker;
                zones.GateOpened -= OnGateOpened;
            }
            foreach (MemoryNode memory in memoryNodes)
                if (memory != null) memory.Read -= OnMemoryRead;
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
            {
                foreach (ZoneDirector.Zone zone in zones.Zones)
                    if (zone.terminal != null) zone.terminal.OpenRequested += ShowPicker;
                zones.GateOpened += OnGateOpened;
            }
            memoryNodes = FindObjectsByType<MemoryNode>(FindObjectsSortMode.None);
            foreach (MemoryNode memory in memoryNodes) memory.Read += OnMemoryRead;
            RefreshBadges();
            OnSynergyChanged();
            StartRunHud();
            StartSoulHud();
            StartOnboarding();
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
                if (x > 0f && x + width > BadgeRowWidth) { x = 0f; y -= 40f; }
                Badge(text, accent, debuff, x, y, width);
                x += width + 6f;
            }
            if (stats != null)
                foreach (ActiveStatus status in stats.ActiveStatuses)
                {
                    // Acquired run buffs (and any other permanent buff) live in the Esc briefing's Active Run Buffs list,
                    // not under the status panel: the row is for timed combat statuses and debuffs only.
                    if (status.IsRunUpgrade || (float.IsInfinity(status.Remaining) && !status.IsDebuff)) continue;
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
                font = font, fontSize = MinFontSize, fontStyle = FontStyle.Bold, scaleFactor = 1f, richText = false,
                horizontalOverflow = HorizontalWrapMode.Overflow, verticalOverflow = VerticalWrapMode.Overflow,
                generateOutOfBounds = true, pivot = Vector2.zero, color = Color.white,
            };
            return Mathf.Ceil(new TextGenerator().GetPreferredWidth(text, settings)) + 22f;
        }

        void Badge(string text, Color accent, bool debuff, float x, float y, float width)
        {
            accent.a = 1f;
            RectTransform badge = Box("Badge", badgeRow, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(width, 34f));
            Frame(badge, debuff ? new Color(0.2f, 0.03f, 0.07f, 0.92f) : Obsidian, new Color(accent.r, accent.g, accent.b, 1f), Border);
            Text label = Crisp(Label("Label", badge, text, MinFontSize, Color.Lerp(accent, Color.white, 0.45f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(label.rectTransform, badge);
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

        // ------------------------------------------------------------------ Comms banner (never pauses play)
        /// <summary>Queues a radio line on the non-pausing comms banner.</summary>
        public void ShowComms(string channel, NarrativeLine line)
        {
            commsQueue.Enqueue((channel, line));
            CommsHistory.Add(line.Text);
            if (!commsGroup.activeSelf) NextComms();
        }

        void NextComms()
        {
            if (commsQueue.Count == 0) { commsGroup.SetActive(false); return; }
            var (channel, line) = commsQueue.Dequeue();
            commsChannel.text = channel;
            commsText.text = line.Text;
            commsText.color = SpeakerColor(line.Speaker);
            commsGroup.SetActive(true);
            commsEnds = Time.unscaledTime + CommsSeconds;
        }

        void OnGateOpened(int index) => ShowComms("PARTNER  //  COMMS",
            CampaignScript.GetComms(index == 0 ? CampaignScript.CommsCue.BreachGateOpen : CampaignScript.CommsCue.EscalationGateOpen));
        void OnMemoryRead(MemoryNode memory) => ShowComms("MEMORY FRAGMENT", memory.Line);

        void UpdateMemoryPrompt()
        {
            bool show = false;
            foreach (MemoryNode memory in memoryNodes)
                if (memory != null && !memory.IsRead && memory.PlayerInRange && !TerminalPickerVisible) { show = true; break; }
            if (memoryPrompt.activeSelf != show) memoryPrompt.SetActive(show);
        }

        // ------------------------------------------------------------------ Terminal picker
        void ShowPicker(BuffTerminal terminal)
        {
            if (flow != null && (flow.IsClear || flow.IsGameOver)) return;
            if (PauseMenuVisible) return;
            openTerminal = terminal;
            pickNotice.text = "";
            ShowCards(terminal.Offer);
            RefreshPickerEconomy();
            MarkPickerOpened();
            PauseForPicker();
        }

        /// <summary>Freezes gameplay while a card is chosen: time stops (enemies, projectiles, timers) and the
        /// player's controls are switched off so a card click can never fire a shot. The UI keeps working on unscaled time.</summary>
        void PauseForPicker()
        {
            pausedForPicker = true;
            Freeze();
        }

        /// <summary>Ends the picker's hold. Time comes back at once unless the pause menu still holds it; player controls
        /// come back the frame after (so the click that picked a card is not read as a shot), or at once when
        /// <paramref name="immediate"/> (disable, destroy, scene change).</summary>
        void ResumeFromPicker(bool immediate)
        {
            if (!pausedForPicker && pausedControls.Count == 0) return;
            pausedForPicker = false;
            Thaw(immediate);
        }

        /// <summary>Stops time and switches off move / fire / alt-fire / Bond Sync / aim / weapon switching.</summary>
        void Freeze()
        {
            resumeControlsFrame = -1;
            if (flow != null && flow.Player != null)
            {
                GameObject player = flow.Player.gameObject;
                foreach (Behaviour control in new Behaviour[]
                         {
                             player.GetComponent<PlayerMotor>(), player.GetComponent<PlayerShooter>(), player.GetComponent<PlayerAltFire>(),
                             player.GetComponent<PlayerBondSync>(), player.GetComponent<PlayerAim>(), player.GetComponent<PlayerWeaponLoadout>()
                         })
                    if (control != null && control.enabled && !pausedControls.Contains(control)) { control.enabled = false; pausedControls.Add(control); }
            }
            Time.timeScale = 0f;
        }

        /// <summary>Restores time and controls once neither the picker nor the pause menu holds them.</summary>
        void Thaw(bool immediate)
        {
            if (pausedForPicker || pausedForMenu) return;
            Time.timeScale = 1f;
            if (immediate) RestoreControls();
            else resumeControlsFrame = Time.frameCount + 1;
        }

        /// <summary>Drops every hold at once (disable, destroy).</summary>
        void ReleasePauses()
        {
            bool held = pausedForPicker || pausedForMenu || pausedControls.Count > 0;
            pausedForPicker = false;
            pausedForMenu = false;
            if (pauseMenu != null) pauseMenu.SetActive(false);
            if (held) Thaw(immediate: true);
        }

        void RestoreControls()
        {
            resumeControlsFrame = -1;
            foreach (Behaviour control in pausedControls) if (control != null) control.enabled = true;
            pausedControls.Clear();
        }

        /// <summary>Shows up to MaxCards cards on the picker without a terminal behind them (layout QA and tests);
        /// nothing installs until a terminal opens the picker.</summary>
        public void PreviewCards(IReadOnlyList<StatusEffect> cards)
        {
            openTerminal = null;
            pickNotice.text = "";
            ShowCards(cards);
            RefreshPickerEconomy();
            pickerOpenedAt = -10f;   // layout preview: shown settled, no open animation or guard
            ApplyReveal();
        }

        void ShowCards(IReadOnlyList<StatusEffect> offer)
        {
            for (int i = 0; i < pickButtons.Length; i++)
            {
                bool shown = i < offer.Count;
                pickButtons[i].gameObject.SetActive(shown);
                if (!shown) continue;
                StatusEffect card = offer[i];
                Color rim = UpgradeCardText.Rim(card.Id);
                pickRims[i].color = rim;
                pickTitles[i].text = card.Label;
                PaintCard(i, card, rim);
                pickCategories[i].text = $"[{i + 1}]  {UpgradeCardText.CategoryLabel(card.Id)}";
                pickCategories[i].color = rim;
            }
            picker.SetActive(true);
            Canvas.ForceUpdateCanvases();
            LayoutCards(Mathf.Min(offer.Count, pickButtons.Length));
        }

        /// <summary>Installs card 0, 1 or 2 from the open terminal (same as clicking it or pressing 1 / 2 / 3).</summary>
        public void PickTerminalCard(int index)
        {
            if (!TerminalPickerVisible || openTerminal == null) return;
            if (openTerminal.Install(index, stats)) { ClosePicker(); return; }
            if (index >= 0 && index < openTerminal.Offer.Count && RunEconomy.RunRam < BuffTerminal.NextPickCost)
                FlashPickNotice($"NOT ENOUGH RAM  ·  NEED {BuffTerminal.NextPickCost}, HAVE {RunEconomy.RunRam}");
        }

        /// <summary>REROLL: spends BuffTerminal.RerollCost RAM for three fresh unowned cards on the open terminal.</summary>
        public bool RerollTerminal()
        {
            if (!TerminalPickerVisible || openTerminal == null) return false;
            if (!openTerminal.Reroll())
            {
                FlashPickNotice(RunEconomy.RunRam < BuffTerminal.RerollCost
                    ? $"NOT ENOUGH RAM  ·  REROLL NEEDS {BuffTerminal.RerollCost}" : "NO FRESH CARDS LEFT");
                return false;
            }
            pickNotice.text = "";
            ShowCards(openTerminal.Offer);
            RefreshPickerEconomy();
            return true;
        }

        /// <summary>Closes the picker without installing (the terminal stays ready; E reopens it).</summary>
        public void ClosePicker()
        {
            picker.SetActive(false);
            UpdatePickerBlur(0f);
            openTerminal = null;
            ResumeFromPicker(immediate: false);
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
            if (resumeControlsFrame >= 0 && Time.frameCount >= resumeControlsFrame) RestoreControls();
            ApplyReveal();
            if (flow == null) return;
            UpdateRunHud();
            UpdateSoulHud();
            Health player = flow.Player;
            if (player != null)
            {
                float fraction = player.MaxHealth > 0f ? Mathf.Clamp01(player.CurrentHealth / player.MaxHealth) : 0f;
                healthFill.anchorMax = new Vector2(fraction, 1f);
                healthFillImage.color = fraction > 0.3f ? Ivory : Danger;
                healthText.text = $"{Mathf.CeilToInt(player.CurrentHealth)} / {Mathf.CeilToInt(player.MaxHealth)}";
            }
            Vector2 shield = WeaponAndReloadBridge.Shield(player != null ? player.gameObject : null);
            bool shieldOn = shield.y > 0f;
            if (operativeShieldBar.activeSelf != shieldOn) operativeShieldBar.SetActive(shieldOn);
            if (shieldOn) operativeShieldFill.anchorMax = new Vector2(Mathf.Clamp01(shield.x / shield.y), 1f);
            int zone = zones != null ? zones.CurrentZone : 1;
            int zoneCount = zones != null ? Mathf.Max(1, zones.ZoneCount) : 1;
            zoneText.text = $"SECTOR {Mathf.Max(1, flow.SectorNumber):00}  ·  ZONE {zone}/{zoneCount}";
            sectorText.text = flow.SectorTitle;
            physicalText.text = $"PHYSICAL  {flow.RemainingEnemies(DamageDomain.Physical)}";
            digitalText.text = $"DIGITAL  {flow.RemainingEnemies(DamageDomain.Digital)}";
            UpdateBoss();
            UpdateOnboarding();
            UpdateMemoryPrompt();
            if (TerminalPickerVisible && hudRoot.rect.size != cardLayoutSize) LayoutCards(cardLayoutCount);
            UpdateAbilities();
            if (commsGroup.activeSelf && Time.unscaledTime >= commsEnds) NextComms();

            if (stats != null && Time.unscaledTime >= nextBadgeTick)
            {
                nextBadgeTick = Time.unscaledTime + 0.25f;
                foreach (ActiveStatus status in stats.ActiveStatuses)
                    if (!float.IsInfinity(status.Remaining)) { RefreshBadges(); break; }
            }

            bool ended = flow.IsClear || flow.IsGameOver;
            if (ended && TerminalPickerVisible) ClosePicker();
            if (ended && PauseMenuVisible) ResumeFromPauseMenu();
            if (ended && commsGroup.activeSelf) { commsQueue.Clear(); commsGroup.SetActive(false); }
            if (ended && !overlay.activeSelf) ShowOverlay();
            if (!ended && subtitleStrip.activeSelf && Time.unscaledTime >= arrivalLineEnds)
                ShowArrivalLine(arrivalIndex + 1);
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            bool one = keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame;
            bool two = keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame;
            bool three = keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame;
            if (PauseMenuVisible)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) ResumeFromPauseMenu();
                return;
            }
            if (TerminalPickerVisible)
            {
                if (PickerInputLocked) { if (keyboard.escapeKey.wasPressedThisFrame) ClosePicker(); return; }
                if (one) SubmitCardInput(0);
                else if (two) SubmitCardInput(1);
                else if (three) SubmitCardInput(2);
                else if (keyboard.rKey.wasPressedThisFrame) RerollTerminal();
                else if (keyboard.escapeKey.wasPressedThisFrame) ClosePicker();
                return;
            }
            if (!ended)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) OpenPauseMenu();
                return;
            }
            if (OverlayInputLocked) return;   // missclick guard: no reply / Enter / R / M in the first 0.35 s
            if (flow.IsClear && !flow.ChoiceResolved)
            {
                if (one) SubmitReplyInput(0);
                else if (two) SubmitReplyInput(1);
            }
            if (keyboard.mKey.wasPressedThisFrame && ArmoryButtonVisible)
                flow.LoadMainMenu(openArmory: true);
            else if (keyboard.rKey.wasPressedThisFrame && (flow.IsGameOver || !flow.IsFinalSector))
                flow.Restart();
            else if (flow.IsClear && flow.ReadyToAdvance && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                flow.LoadNextSector();
        }

        void UpdateBoss()
        {
            bool active = zones != null && zones.BossActive;
            if (bossGroup.activeSelf != active) bossGroup.SetActive(active);
            UpdateBossIntro(active);
            if (active && !bossAnnounced && zones.CurrentZone >= zones.ZoneCount)
            {
                bossAnnounced = true;
                // Each sector's boss gets its own reaction; the channel follows who says it.
                NarrativeLine contact = CampaignScript.GetComms(CampaignScript.CommsCue.BossEngaged, flow != null ? flow.SectorNumber : 0);
                ShowComms(contact.Speaker == NarrativeSpeaker.Operative ? "OPERATIVE  //  CONTACT" : "PARTNER  //  CONTACT", contact);
            }
            if (!active) return;
            Health boss = zones.BossHealth;
            bossName.text = zones.BossDisplayName;
            bossFill.anchorMax = new Vector2(boss.MaxHealth > 0f ? Mathf.Clamp01(boss.CurrentHealth / boss.MaxHealth) : 0f, 1f);
            UpdateBossSoul();
            UpdateBossShield();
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
            string key = RmbLabelFor(RunEconomy.EquippedWeapon).Replace("RMB  ", "");
            if (railKey.text != key) railKey.text = key;
            // Low Soul Energy: the RMB slot (the skill that spends it) pulses amber under 20%.
            lowEnergyPulse = energyAmmo != null && energyAmmo.AmmoNormalized < 0.2f;
            float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);
            railKey.color = lowEnergyPulse ? Color.Lerp(Color.white, Amber, 0.45f + 0.55f * beat) : Color.white;
            railFrame.color = lowEnergyPulse ? new Color(Amber.r, Amber.g, Amber.b, 0.4f + 0.6f * beat) : Hairline;
            dashState.text = dash >= 1f ? "READY" : "";
            bool ready = bondSync != null && bondSync.IsSyncReady;
            syncState.text = ready ? "READY" : $"{Mathf.FloorToInt(sync * 100f)}%";
            float glow = ready ? 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
            syncFrame.color = ready ? new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f + 0.45f * glow) : Hairline;
            syncState.color = ready ? Cyan : IvoryDim;
            UpdateAbilityIcons(rail, dash, sync, ready);
        }

        void ShowOverlay()
        {
            overlay.SetActive(true);
            MarkOverlayOpened();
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
            SetArmory(!clear || final);
            if (!clear)
            {
                overlayTitle.text = "SIGNAL LOST";
                overlaySubtitle.text = "OPERATIVE DOWN";
                SetDialogue(flow.SectorNumber > 0 ? flow.DefeatLines : null);
                SetPrimary("RESTART", flow.Restart);
                SetSecondary(flow.SectorNumber > 1 ? "RETRY RUN" : null, flow.RetryRun);
                hintText.text = "[R] RESTART    [M] ARMORY / MAIN MENU";
            }
            else if (final)
            {
                overlayTitle.text = "BODY SECURED";
                overlaySubtitle.text = "MISSION COMPLETE";
                SetDialogue(flow.SectorNumber > 0 ? flow.EndingLines : null);
                SetPrimary("PLAY AGAIN", flow.LoadNextSector);
                SetSecondary(null, null);
                hintText.text = "[ENTER] PLAY AGAIN    [M] ARMORY / MAIN MENU";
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
            hudRoot = root;
            // PR #72's screen-edge arrows for off-screen terminals, caches, open gates and bosses.
            Waypoints = canvasObject.AddComponent<OffscreenWaypoints>();

            // Top-left: a lean operative status block: SECTOR · ZONE, then an HP row and a Bond row, each an icon, a thin
            // bar and a crisp number (the Bond tier sits under its bar). 91% obsidian, 2 px pearl-ivory border.
            RectTransform status = Box("Operative Status", root, new Vector2(0f, 1f), new Vector2(28f, -28f), new Vector2(480f, 160f));
            Frame(status, Obsidian, Hairline, Border);
            Corner(status, Cyan);
            zoneText = Crisp(Label("Zone", status, "", ZoneFontSize, Color.white, TextAnchor.MiddleLeft, new Vector2(18f, -12f), new Vector2(444f, 26f)));
            zoneText.lineSpacing = 1f;
            StatusIcon(status, "HP Icon", HudIconFactory.Icon.Health, new Vector2(18f, -54f), Ivory);
            healthFill = Bar(status, "HP Bar", new Vector2(58f, -66f), 270f, 8f, Ivory, out healthFillImage);
            operativeShieldFill = Bar(status, "Shield Bar", new Vector2(58f, -59f), 270f, 4f, OperativeShieldFill, out _);
            operativeShieldBar = operativeShieldFill.parent.gameObject;
            operativeShieldBar.GetComponent<Image>().color = new Color(1f, 0.82f, 0.4f, 0.28f);
            operativeShieldBar.SetActive(false);
            healthText = Crisp(Label("HP Value", status, "", 26, Color.white, TextAnchor.MiddleRight, new Vector2(-18f, -50f), new Vector2(156f, 36f), right: true));   // 26 px: "205 / 205" clears the HP bar
            StatusIcon(status, "Bond Icon", HudIconFactory.Icon.Bond, new Vector2(18f, -100f), Cyan);
            bondFill = Bar(status, "Bond Bar", new Vector2(58f, -112f), 270f, 8f, Cyan, out bondFillImage);
            foreach (float tick in new[] { 0.35f, 0.65f })
            {
                RectTransform t = Box("Tier Tick", status, new Vector2(0f, 1f), new Vector2(58f + 270f * tick, -108f), new Vector2(2f, 16f));
                AddImage(t.gameObject, new Color(Ivory.r, Ivory.g, Ivory.b, 0.7f)).raycastTarget = false;
            }
            bondText = Crisp(Label("Bond Value", status, NarrativeRun.Bond.Value.ToString(), 30, Cyan, TextAnchor.MiddleRight, new Vector2(-18f, -96f), new Vector2(130f, 36f), right: true));
            tierText = Crisp(Label("Bond Tier", status, "BALANCED", 22, IvoryDim, TextAnchor.MiddleLeft, new Vector2(58f, -124f), new Vector2(300f, 28f)));
            badgeRow = Box("Status Badges", root, new Vector2(0f, 1f), new Vector2(28f, -200f), new Vector2(BadgeRowWidth, 34f));

            // Top-centre: sector title, then the boss bar (zone 3), then comms.
            // Everything sits in the top 22% of the screen, clear of the player and the combat lane.
            sectorText = Crisp(Label("Sector", root, "", SectorTitleFontSize, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, -18f), new Vector2(740f, 28f), centre: true));
            RectTransform boss = Box("Boss Bar", root, new Vector2(0.5f, 1f), new Vector2(0f, -54f), new Vector2(740f, 82f));
            Frame(boss, Obsidian, Hairline, Border);
            bossName = Crisp(Label("Boss Name", boss, "", 30, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, -6f), new Vector2(720f, 36f), centre: true));
            bossFill = Bar(boss, "Boss Health", new Vector2(20f, -52f), 700f, 18f, Danger, out _);
            bossGroup = boss.gameObject;
            bossGroup.SetActive(false);

            // 900 px wide: the longest Electrolize comms line still fits on one line at 22 px.
            RectTransform comms = Box("Comms Banner", root, new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(900f, 80f));
            Frame(comms, Obsidian, Hairline, Border);
            RectTransform commsAccent = Box("Accent", comms, new Vector2(0f, 1f), Vector2.zero, new Vector2(6f, 80f));
            AddImage(commsAccent.gameObject, Cyan).raycastTarget = false;
            commsChannel = Crisp(Label("Channel", comms, "", 22, Cyan, TextAnchor.MiddleLeft, new Vector2(22f, -6f), new Vector2(860f, 28f)));
            commsText = Crisp(Label("Line", comms, "", 28, OperativeText, TextAnchor.MiddleLeft, new Vector2(22f, -36f), new Vector2(866f, 38f)));
            commsText.resizeTextForBestFit = true;
            commsText.resizeTextMinSize = 22;
            commsText.resizeTextMaxSize = 28;
            commsText.horizontalOverflow = HorizontalWrapMode.Wrap;
            commsGroup = comms.gameObject;
            commsGroup.SetActive(false);

            // Top-right: threats.
            // Tight 215 px box with 16 px padding: "PHYSICAL  9" / "DIGITAL  7" fill it without dead space.
            RectTransform threats = Box("Threats", root, new Vector2(1f, 1f), new Vector2(-28f, -28f), new Vector2(215f, 100f));
            Frame(threats, Obsidian, Hairline, Border);
            physicalText = Crisp(Label("Physical", threats, "", 28, Amber, TextAnchor.MiddleRight, new Vector2(-16f, -10f), new Vector2(183f, 36f), right: true));
            digitalText = Crisp(Label("Digital", threats, "", 28, Purple, TextAnchor.MiddleRight, new Vector2(-16f, -54f), new Vector2(183f, 36f), right: true));

            // Bottom-centre: ability bar.
            RectTransform abilities = Box("Ability Bar", root, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(3f * SlotWidth + 2f * SlotGap, SlotHeight));
            abilities.pivot = new Vector2(0.5f, 0f);
            railFill = IconAbilitySlot(abilities, "RMB", "RAIL", HudIconFactory.Icon.Rail, 0, Amber, out railKey, out railState, out railFrame, out railCard);
            dashFill = IconAbilitySlot(abilities, "SHIFT", "DASH", HudIconFactory.Icon.Dash, 1, Ivory, out _, out dashState, out _, out dashCard);
            syncFill = IconAbilitySlot(abilities, "Q", "BOND SYNC", HudIconFactory.Icon.Sync, 2, Cyan, out _, out syncState, out syncFrame, out syncCard);

            // Bottom-centre (above the abilities): arrival dialogue strip and the memory node prompt.
            RectTransform strip = Box("Dialogue Strip", root, new Vector2(0.5f, 0f), new Vector2(0f, 124f), new Vector2(1160f, 64f));
            strip.pivot = new Vector2(0.5f, 0f);
            Frame(strip, Obsidian, Hairline, Border);
            subtitleText = Crisp(Label("Line", strip, "", 28, OperativeText, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(subtitleText.rectTransform, strip);
            subtitleText.rectTransform.offsetMin = new Vector2(24f, 0f);
            subtitleText.rectTransform.offsetMax = new Vector2(-24f, 0f);
            subtitleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            subtitleStrip = strip.gameObject;
            subtitleStrip.SetActive(false);

            RectTransform memory = Box("Memory Prompt", root, new Vector2(0.5f, 0f), new Vector2(0f, 200f), new Vector2(480f, 52f));
            memory.pivot = new Vector2(0.5f, 0f);
            Frame(memory, Obsidian, MemoryText, Border);
            memoryPromptText = Crisp(Label("Prompt", memory, "[E]  READ MEMORY FRAGMENT", 24, MemoryText, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(memoryPromptText.rectTransform, memory);
            memoryPrompt = memory.gameObject;
            memoryPrompt.SetActive(false);

            BuildRunHud(root);
            BuildSoulHud(root);
            BuildOnboarding(root);
            BuildBossIntro(root);
            BuildPicker(root);
            BuildEndCard(root);
            BuildPauseMenu(root);
        }

        void StatusIcon(RectTransform parent, string name, HudIconFactory.Icon icon, Vector2 position, Color color)
        {
            RectTransform rect = Box(name, parent, new Vector2(0f, 1f), position, new Vector2(30f, 30f));
            Image image = AddImage(rect.gameObject, color);
            image.sprite = HudIconFactory.Get(icon);
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        /// <summary>Bold type with a dark outline and drop shadow so it reads over any floor or light.</summary>
        static Text Crisp(Text label)
        {
            label.fontStyle = FontStyle.Bold;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(3f, -3f);
            return label;
        }

        void BuildPicker(RectTransform root)
        {
            picker = Stretch(new GameObject("Terminal Picker", typeof(RectTransform)).GetComponent<RectTransform>(), root).gameObject;
            AddImage(picker, new Color(0.01f, 0.012f, 0.02f, 0.56f));
            var pickerRect = (RectTransform)picker.transform;
            // Header sits in the free strip between the status block (left) and the threats panel (right).
            Crisp(Label("Header", pickerRect, "BUFF TERMINAL  //  CHOOSE ONE", 28, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, -274f), new Vector2(560f, 36f), centre: true));
            pickButtons = new Button[MaxCards];
            pickArt = new Image[MaxCards];
            pickRims = new Image[MaxCards];
            pickTitles = new Text[MaxCards];
            pickEffects = new Text[MaxCards];
            pickCategories = new Text[MaxCards];
            pickGroups = new CanvasGroup[MaxCards];
            pickTiers = new Text[MaxCards];
            pickTierBacks = new Image[MaxCards];
            pickerGroup = picker.AddComponent<CanvasGroup>();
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
                colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);   // hover brightens the rim only; it never scales the card
                colors.selectedColor = colors.normalColor;
                colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
                button.colors = colors;
                button.transition = Selectable.Transition.ColorTint;
                button.onClick.AddListener(() => SubmitCardInput(index));
                pickButtons[i] = button;

                // Face: the card inside the 2 px rim, on a near-black backing.
                RectTransform face = Stretch(new GameObject("Face", typeof(RectTransform)).GetComponent<RectTransform>(), rim);
                face.offsetMin = new Vector2(2f, 2f);
                face.offsetMax = new Vector2(-2f, -2f);
                AddImage(face.gameObject, new Color(0.015f, 0.018f, 0.024f, 1f)).raycastTarget = false;

                // Art hangs from the top at its native 2:3 aspect (never stretched), sized so every emblem clears the band.
                RectTransform art = new GameObject("Art", typeof(RectTransform)).GetComponent<RectTransform>();
                art.SetParent(face, false);
                art.anchorMin = new Vector2(0.5f - CardArtScale / 2f, 1f - CardArtScale);
                art.anchorMax = new Vector2(0.5f + CardArtScale / 2f, 1f);
                art.offsetMin = art.offsetMax = Vector2.zero;
                pickArt[i] = AddImage(art.gameObject, Color.white);
                pickArt[i].preserveAspect = true;
                pickArt[i].raycastTarget = false;
                BuildCardPolish(i, rim, face);

                // Bottom 30% obsidian band with category, title and one-line effect, over the plain lower part of the art.
                RectTransform band = new GameObject("Band", typeof(RectTransform)).GetComponent<RectTransform>();
                band.SetParent(face, false);
                band.anchorMin = Vector2.zero;
                band.anchorMax = new Vector2(1f, PickBand);
                band.offsetMin = Vector2.zero;
                band.offsetMax = Vector2.zero;
                AddImage(band.gameObject, new Color(0.015f, 0.018f, 0.024f, 0.96f)).raycastTarget = false;
                RectTransform bandLine = Box("Band Line", band, new Vector2(0f, 1f), Vector2.zero, new Vector2(PickWidth - 4f, Border));
                AddImage(bandLine.gameObject, Hairline).raycastTarget = false;
                // Fixed one-line boxes inside the band; best fit keeps each line between 22 and 30 px (inside the 20-30 brief and the HUD 22 px floor).
                pickCategories[i] = CardLine(Crisp(Label("Category", band, "", MinFontSize, Cyan, TextAnchor.MiddleLeft, new Vector2(16f, -10f), new Vector2(PickWidth - 32f, 30f))), 22, 24);
                pickTitles[i] = CardLine(Crisp(Label("Title", band, "", 30, Color.white, TextAnchor.MiddleLeft, new Vector2(16f, -46f), new Vector2(PickWidth - 32f, 40f))), 22, 30);
                pickEffects[i] = CardLine(Crisp(Label("Effect", band, "", 24, Color.white, TextAnchor.MiddleLeft, new Vector2(16f, -96f), new Vector2(PickWidth - 32f, 40f))), 22, 26);
                rim.gameObject.SetActive(false);
            }
            BuildPickerEconomy(pickerRect);
            pickHint = Crisp(Label("Hint", pickerRect, "[1] [2] [3] INSTALL      [ESC] CLOSE", 24, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, 160f), new Vector2(900f, 32f), centre: true));
            RectTransform hintRect = pickHint.rectTransform;
            hintRect.anchorMin = hintRect.anchorMax = hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 126f);   // between the ability bar (top 110) and the card row (bottom 170)
            picker.SetActive(false);
        }

        /// <summary>A single-line card label: no wrap, no overflow, best fit between min and max px.</summary>
        static Text CardLine(Text text, int min, int max)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = min;
            text.resizeTextMaxSize = max;
            text.fontSize = max;
            return text;
        }

        /// <summary>
        /// Lays out <paramref name="count"/> cards centred in the safe area: each card is ~23% of the canvas width at a
        /// fixed 2:3 aspect with at least CardGap between cards, and the whole row scales down uniformly when the safe
        /// area is too short or too narrow, so 3 and 4 cards never overlap each other or the HUD.
        /// </summary>
        void LayoutCards(int count)
        {
            if (hudRoot == null || count <= 0) return;
            Rect canvas = hudRoot.rect;
            float availableWidth = canvas.width - 2f * CardSideMargin;
            float availableHeight = canvas.height - CardTopReserve - CardBottomReserve;
            float cardWidth = canvas.width * CardWidthShare;
            float scale = cardWidth / (PickWidth + 4f);
            scale = Mathf.Min(scale, availableHeight / (PickHeight + 4f));
            float rowWidth = count * (PickWidth + 4f) * scale + (count - 1) * CardGap;
            if (rowWidth > availableWidth)
                scale *= (availableWidth - (count - 1) * CardGap) / (count * (PickWidth + 4f) * scale);
            float step = (PickWidth + 4f) * scale + CardGap;
            float centreY = (CardBottomReserve - CardTopReserve) / 2f;   // middle of the safe band, relative to canvas centre
            for (int i = 0; i < count && i < pickButtons.Length; i++)
            {
                var rect = (RectTransform)pickButtons[i].transform;
                cardBaseScale[i] = new Vector3(scale, scale, 1f);
                cardBasePos[i] = new Vector2((i - (count - 1) / 2f) * step, centreY);
                rect.localScale = cardBaseScale[i];
                rect.anchoredPosition = cardBasePos[i];
            }
            ApplyReveal();
            cardLayoutSize = canvas.size;
            cardLayoutCount = count;
            pickHint.text = count == 4 ? "[1] [2] [3] [4] INSTALL      [ESC] CLOSE" : "[1] [2] [3] INSTALL      [R] REROLL      [ESC] CLOSE";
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
            overlaySubtitle = Label("Subtitle", card, "", MinFontSize, Ivory, TextAnchor.MiddleCenter, new Vector2(0f, -104f), new Vector2(CardWidth, 26f), centre: true);
            dialogueText = Label("Dialogue", card, "", 22, OperativeText, TextAnchor.UpperCenter, new Vector2(0f, -156f), new Vector2(780f, 220f), centre: true);
            dialogueText.horizontalOverflow = HorizontalWrapMode.Wrap;
            dialogueText.lineSpacing = 1.25f;
            dialogueText.supportRichText = true;
            promptText = Label("Prompt", card, "", 22, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -150f), new Vector2(780f, 34f), centre: true);
            promptText.horizontalOverflow = HorizontalWrapMode.Wrap;
            replyButtons = new Button[2];
            replyLabels = new Text[2];
            replyGroups = new CanvasGroup[2];
            replyBasePos = new Vector2[2];
            overlayCardGroup = card.gameObject.AddComponent<CanvasGroup>();
            for (int i = 0; i < 2; i++)
            {
                int index = i;
                replyBasePos[i] = new Vector2(0f, -200f - i * 58f);
                replyButtons[i] = MakeButton(card, $"Reply {i + 1}", replyBasePos[i], new Vector2(820f, 48f), MinFontSize, top: true, out replyLabels[i]);
                replyLabels[i].fontStyle = FontStyle.Normal;
                replyGroups[i] = replyButtons[i].gameObject.AddComponent<CanvasGroup>();
                replyButtons[i].onClick.AddListener(() => SubmitReplyInput(index));
            }
            reactionText = Label("Reaction", card, "", MinFontSize, Cyan, TextAnchor.UpperCenter, new Vector2(0f, -324f), new Vector2(820f, 30f), centre: true);
            reactionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            primaryButton = MakeButton(card, "Primary Button", new Vector2(-130f, 84f), new Vector2(240f, 52f), 24, top: false, out primaryLabel);
            primaryButton.onClick.AddListener(() => primaryAction?.Invoke());
            secondaryButton = MakeButton(card, "Restart Button", new Vector2(130f, 84f), new Vector2(240f, 52f), 24, top: false, out secondaryLabel);
            secondaryLabel.text = "RESTART";
            secondaryButton.onClick.AddListener(() => secondaryAction?.Invoke());
            armoryButton = MakeButton(card, "Armory Button", new Vector2(260f, 84f), new Vector2(300f, 52f), 22, top: false, out armoryLabel);
            armoryLabel.text = "ARMORY / MAIN MENU";
            armoryButton.onClick.AddListener(() => flow?.LoadMainMenu(openArmory: true));
            cpuSavedText = Crisp(Label("CPU Saved", card, "", 24, CpuGold, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(CardWidth, 30f), centre: true));
            RectTransform cpuRect = cpuSavedText.rectTransform;
            cpuRect.anchorMin = cpuRect.anchorMax = cpuRect.pivot = new Vector2(0.5f, 0f);
            cpuRect.anchoredPosition = new Vector2(0f, 128f);
            RectTransform hint = Box("Hint", card, new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(CardWidth, 30f));
            hint.pivot = new Vector2(0.5f, 0.5f);
            hintText = Label("Text", hint, "", MinFontSize, Ivory, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(hintText.rectTransform, hint);
            overlay.SetActive(false);
        }

        void LateUpdate()
        {
            if (overlay == null || !overlay.activeSelf) return;
            // Bottom row: the visible buttons (primary, secondary, armory) centred with 20 px gaps.
            var row = new List<RectTransform> { (RectTransform)primaryButton.transform };
            if (secondaryButton.gameObject.activeSelf) row.Add((RectTransform)secondaryButton.transform);
            if (armoryButton.gameObject.activeSelf) row.Add((RectTransform)armoryButton.transform);
            float total = -20f;
            foreach (RectTransform r in row) total += r.sizeDelta.x + 20f;
            float x = -total / 2f;
            foreach (RectTransform r in row)
            {
                r.anchoredPosition = new Vector2(x + r.sizeDelta.x / 2f, 84f);
                x += r.sizeDelta.x + 20f;
            }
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
