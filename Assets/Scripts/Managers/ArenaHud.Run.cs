using System.Collections.Generic;
using System.Text;
using TheBond.Combat;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Roguelite layer of the HUD: run RAM and saved CPU readout, the weapon slots, floating loot / "partner only"
    /// cues, the Sector 01 onboarding strip, the picker's pick cost and REROLL, the end card's CPU SAVED and
    /// ARMORY / MAIN MENU, and the Esc pause menu (which shares the picker's time / controls hold).
    /// </summary>
    public partial class ArenaHud
    {
        static readonly Color CpuGold = new Color(1f, 0.8f, 0.36f);
        static readonly Color RamCyan = new Color(0.45f, 0.95f, 1f);
        static readonly Color Locked = new Color(0.55f, 0.56f, 0.6f);
        /// <summary>Seconds the Sector 01 onboarding strip stays up (non-blocking; it fades over the last second).</summary>
        public const float OnboardingSeconds = 8f;
        /// <summary>Seconds a floating loot / partner-only cue lives.</summary>
        public const float CueSeconds = 1.2f;
        const string VolumeKey = "TheBond.MasterVolume";
        const int CuePool = 12;

        // Economy readout and weapon slots
        Text ramText, cpuText, weaponText;
        Image ramIcon, cpuIcon;
        PlayerWeaponLoadout loadout;
        RunLoot runLoot;
        // Onboarding
        GameObject onboarding;
        CanvasGroup onboardingGroup, subtitleGroup;
        Text onboardingText;
        float onboardingEnds = -1f;
        // Floating cues
        RectTransform cueRoot;
        readonly List<(Text text, float born, float life, Vector2 from)> cues = new List<(Text, float, float, Vector2)>();
        readonly Queue<Text> freeCues = new Queue<Text>();
        // Picker economy
        Text pickHeader, pickNotice;
        Button rerollButton;
        Text rerollLabel;
        float pickNoticeEnds;
        // End card
        Button armoryButton;
        Text armoryLabel, cpuSavedText;
        // Pause menu
        GameObject pauseMenu;
        bool pausedForMenu;
        Slider volumeSlider;
        Text pauseDisplayLabel;
        Text volumeValue;
        Text pauseEquipped, pauseKeys, pauseActions, pauseNoBuffs, pauseBuffOverflow;
        sealed class PauseBuffRow
        {
            public GameObject Root;
            public Image Accent, BadgeBack;
            public Text Badge, Text;
        }
        readonly List<PauseBuffRow> pauseBuffRows = new List<PauseBuffRow>();
        const int PauseBuffRowsMax = 7;
        const float PauseBuffRowStep = 62f;

        // ------------------------------------------------------------------ Test-facing state
        /// <summary>Top-right economy numbers (icon + number only, e.g. "12").</summary>
        public string RamReadout => ramText != null ? ramText.text : null;
        public string CpuReadout => cpuText != null ? cpuText.text : null;
        public bool EconomyUsesIcons => ramIcon != null && ramIcon.sprite != null && cpuIcon != null && cpuIcon.sprite != null;
        /// <summary>Pause menu right column: one line per active buff, e.g. "LV.1  Ricochet Rounds — Bolts bounce once off cover".</summary>
        public string[] PauseBuffLines
        {
            get
            {
                var lines = new List<string>();
                foreach (PauseBuffRow row in pauseBuffRows)
                    if (row.Root.activeSelf) lines.Add(row.Badge.text + "  " + row.Text.text);
                return lines.ToArray();
            }
        }
        public string PauseEmptyBuffText => pauseNoBuffs != null && pauseNoBuffs.gameObject.activeSelf ? pauseNoBuffs.text : null;
        public string PauseEquippedText => pauseEquipped != null ? pauseEquipped.text : null;
        public string PauseControlsText => pauseActions != null ? pauseKeys.text + "\n" + pauseActions.text : null;
        /// <summary>Weapon slot line without rich-text tags, e.g. "1 PISTOL · 2 SHOTGUN · 3 BLADE".</summary>
        public string WeaponReadout => weaponText != null ? StripTags(weaponText.text) : null;
        public string WeaponReadoutRich => weaponText != null ? weaponText.text : null;
        public bool OnboardingVisible => onboarding != null && onboarding.activeSelf;
        public string OnboardingText => onboardingText != null ? onboardingText.text : null;
        public string PickHeaderText => pickHeader != null ? pickHeader.text : null;
        public string PickNoticeText => pickNotice != null && pickNotice.gameObject.activeSelf ? pickNotice.text : null;
        public string RerollButtonLabel => rerollButton != null && rerollButton.gameObject.activeSelf ? rerollLabel.text : null;
        public bool RerollButtonEnabled => rerollButton != null && rerollButton.interactable;
        public bool ArmoryButtonVisible => armoryButton != null && armoryButton.gameObject.activeSelf;
        public string ArmoryButtonLabel => ArmoryButtonVisible ? armoryLabel.text : null;
        public string CpuSavedText => cpuSavedText != null && cpuSavedText.gameObject.activeSelf ? cpuSavedText.text : null;
        public bool PauseMenuVisible => pauseMenu != null && pauseMenu.activeSelf;
        public float MasterVolumeSlider => volumeSlider != null ? volumeSlider.value : -1f;
        /// <summary>The Esc menu's display toggle label ("DISPLAY: FULLSCREEN" / "DISPLAY: WINDOWED").</summary>
        public string PauseDisplayButtonLabel => pauseDisplayLabel != null ? pauseDisplayLabel.text : null;
        /// <summary>Texts of the floating cues on screen now (oldest first).</summary>
        public string[] ActiveCues
        {
            get
            {
                var list = new List<string>();
                foreach (var cue in cues) list.Add(cue.text.text);
                return list.ToArray();
            }
        }

        /// <summary>Saved master volume (0-1), applied to AudioListener.volume.</summary>
        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            set
            {
                PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value));
                AudioListener.volume = Mathf.Clamp01(value);
            }
        }

        // ------------------------------------------------------------------ Lifecycle hooks (called from ArenaHud.cs)
        void StartRunHud()
        {
            GameDisplaySettings.ApplySaved();
            if (flow.Player != null) loadout = flow.Player.GetComponent<PlayerWeaponLoadout>();
            if (loadout != null) loadout.Switched += OnWeaponSwitched;
            RunEconomy.RamChanged += OnRamChanged;
            RunEconomy.CpuChanged += OnCpuChanged;
            RunEconomy.WeaponChanged += OnWeaponSwitched;
            runLoot = GetComponent<RunLoot>();
            if (runLoot != null)
            {
                runLoot.Banked += OnBanked;
                runLoot.PartnerOnlyHit += OnPartnerOnly;
            }
            OnRamChanged(RunEconomy.RunRam);
            OnCpuChanged(RunEconomy.SavedCpu);
            RefreshWeapons();
            if (flow.SectorNumber == 1)
            {
                onboarding.SetActive(true);
                onboardingEnds = Time.time + OnboardingSeconds;
            }
        }

        void StopRunHud()
        {
            if (loadout != null) loadout.Switched -= OnWeaponSwitched;
            RunEconomy.RamChanged -= OnRamChanged;
            RunEconomy.CpuChanged -= OnCpuChanged;
            RunEconomy.WeaponChanged -= OnWeaponSwitched;
            if (runLoot != null)
            {
                runLoot.Banked -= OnBanked;
                runLoot.PartnerOnlyHit -= OnPartnerOnly;
            }
        }

        void UpdateRunHud()
        {
            if (onboarding.activeSelf)
            {
                float left = onboardingEnds - Time.time;
                bool climax = zones != null && zones.ZoneCount > 1 && zones.CurrentZone >= zones.ZoneCount;
                bool hide = left <= 0f || climax || CommsVisible || flow.IsClear || flow.IsGameOver;
                if (hide) onboarding.SetActive(false);
                else onboardingGroup.alpha = Mathf.Clamp01(left);
            }
            UpdateCues();
            // The arrival dialogue strip steps back while an overlay (picker, pause menu) is up.
            if (subtitleGroup == null) subtitleGroup = subtitleStrip.AddComponent<CanvasGroup>();
            subtitleGroup.alpha = TerminalPickerVisible || PauseMenuVisible ? 0f : 1f;
            if (pickNotice.gameObject.activeSelf && Time.unscaledTime >= pickNoticeEnds)
            {
                pickNotice.gameObject.SetActive(false);
                pickHint.gameObject.SetActive(true);
            }
        }

        void OnRamChanged(int ram)
        {
            ramText.text = ram.ToString();
            if (TerminalPickerVisible) RefreshPickerEconomy();
        }

        void OnCpuChanged(int cpu) => cpuText.text = cpu.ToString();
        void OnWeaponSwitched(WeaponId _) => RefreshWeapons();

        /// <summary>"1 PISTOL · 2 SHOTGUN · 3 BLADE": the active weapon bright cyan, owned ones ivory, locked ones grey.</summary>
        void RefreshWeapons()
        {
            WeaponId active = loadout != null ? loadout.CurrentWeapon : RunEconomy.EquippedWeapon;
            var line = new StringBuilder();
            (WeaponId id, string name)[] slots = { (WeaponId.Handgun, "PISTOL"), (WeaponId.Shotgun, "SHOTGUN"), (WeaponId.MeleeBlade, "BLADE") };
            for (int i = 0; i < slots.Length; i++)
            {
                if (i > 0) line.Append("<color=#8A8C94>  ·  </color>");
                bool unlocked = RunEconomy.IsWeaponUnlocked(slots[i].id);
                Color c = slots[i].id == active ? Cyan : unlocked ? Ivory : Locked;
                line.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(i + 1).Append(' ').Append(slots[i].name).Append("</color>");
            }
            weaponText.text = line.ToString();
        }

        static string StripTags(string rich)
        {
            var plain = new StringBuilder();
            bool tag = false;
            foreach (char ch in rich)
            {
                if (ch == '<') tag = true;
                else if (ch == '>') tag = false;
                else if (!tag) plain.Append(ch);
            }
            return plain.ToString().Replace("  ·  ", " · ");
        }

        // ------------------------------------------------------------------ Floating cues
        static readonly Color HealthGreen = new Color(0.2f, 1f, 0.45f);

        /// <summary>Floating text for a banked pickup: "+12 RAM", "+1 CPU" or (COMBAT's health pickup) "+25 HP".</summary>
        public static string BankedText(LootKind kind, int amount) => (int)kind switch
        {
            RunLoot.HealthKind => $"+{amount} HP",
            (int)LootKind.Cpu => $"+{amount} CPU",
            _ => $"+{amount} RAM",
        };

        void OnBanked(LootKind kind, int amount, Vector3 at)
        {
            Color color = (int)kind == RunLoot.HealthKind ? HealthGreen : kind == LootKind.Cpu ? CpuGold : RamCyan;
            ShowCue(BankedText(kind, amount), color, at + Vector3.up * 1.2f, 30);
        }

        /// <summary>The cue a Physical shot through a Digital enemy raises.</summary>
        public const string ImmuneText = "IMMUNE";

        void OnPartnerOnly(Vector3 at) => ShowCue(ImmuneText, Purple, at + Vector3.up * 2.2f, 26);

        /// <summary>Shows a rising, fading label over world point <paramref name="world"/>.</summary>
        public void ShowCue(string text, Color color, Vector3 world, int size) => ShowCue(text, color, world, size, false);

        public void ShowCue(string text, Color color, Vector3 world, int size, bool bold)
        {
            Camera cam = Camera.main;
            Vector2 local = Vector2.zero;
            if (cam != null)
            {
                Vector3 screen = cam.WorldToScreenPoint(world);
                if (screen.z < 0f) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cueRoot, screen, null, out local);
            }
            Text label;
            if (freeCues.Count > 0) label = freeCues.Dequeue();
            else if (cues.Count >= CuePool) { label = cues[0].text; cues.RemoveAt(0); }
            else
            {
                label = Crisp(Label("Cue", cueRoot, "", size, color, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(520f, 40f), centre: true));
                RectTransform r = label.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            }
            label.text = text;
            label.fontSize = Mathf.Max(MinFontSize, size);
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color;
            label.rectTransform.anchoredPosition = local;
            label.gameObject.SetActive(true);
            cues.Add((label, Time.unscaledTime, CueSeconds, local));
        }

        void UpdateCues()
        {
            for (int i = cues.Count - 1; i >= 0; i--)
            {
                var (text, born, life, from) = cues[i];
                float t = (Time.unscaledTime - born) / life;
                if (t >= 1f)
                {
                    text.gameObject.SetActive(false);
                    freeCues.Enqueue(text);
                    cues.RemoveAt(i);
                    continue;
                }
                text.rectTransform.anchoredPosition = from + new Vector2(0f, 70f * t);
                Color c = text.color;
                c.a = t < 0.65f ? 1f : 1f - (t - 0.65f) / 0.35f;
                text.color = c;
            }
        }

        // ------------------------------------------------------------------ Layout
        void BuildRunHud(RectTransform root)
        {
            // Top-right, under the threats panel: run RAM and saved CPU. Tight 140 px box: icon at the left edge,
            // number right-aligned beside it.
            RectTransform economy = Box("Run Economy", root, new Vector2(1f, 1f), new Vector2(-28f, -140f), new Vector2(140f, 100f));
            Frame(economy, Obsidian, Hairline, Border);
            // Icon + number only: [chip] 12 and [processor] 4.
            ramIcon = EconomyIcon(economy, "RAM Icon", HudIconFactory.Icon.Ram, -10f, RamCyan);
            cpuIcon = EconomyIcon(economy, "CPU Icon", HudIconFactory.Icon.Cpu, -54f, CpuGold);
            ramText = EconomyValue(Crisp(Label("RAM", economy, "0", 30, RamCyan, TextAnchor.MiddleRight, new Vector2(-16f, -10f), new Vector2(68f, 36f), right: true)));
            cpuText = EconomyValue(Crisp(Label("CPU", economy, "0", 30, CpuGold, TextAnchor.MiddleRight, new Vector2(-16f, -54f), new Vector2(68f, 36f), right: true)));

            // Bottom-left, clear of the ability bar: weapon slots.
            RectTransform weapons = Box("Weapon Slots", root, new Vector2(0f, 0f), new Vector2(28f, 20f), new Vector2(416f, 90f));
            Frame(weapons, Obsidian, Hairline, Border);
            // Title row: the equipped weapon and its level ("PISTOL · LV.1"), Soul Energy readout on the right.
            Crisp(Label("Title", weapons, "WEAPON", 22, Ivory, TextAnchor.MiddleLeft, new Vector2(16f, -8f), new Vector2(176f, 28f))).fontStyle = FontStyle.Bold;
            weaponText = Crisp(Label("Slots", weapons, "", MinFontSize, Ivory, TextAnchor.MiddleLeft, new Vector2(16f, -42f), new Vector2(384f, 36f)));
            weaponText.resizeTextForBestFit = true;
            weaponText.resizeTextMinSize = 16;
            weaponText.resizeTextMaxSize = MinFontSize;
            weaponText.supportRichText = true;

            // Top-centre, between the status block and the threats panel (the boss bar's slot, empty at the start of
            // Sector 01): onboarding strip. It steps aside for comms and the boss.
            RectTransform strip = Box("Onboarding Strip", root, new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(720f, 112f));
            Frame(strip, Obsidian, Cyan, Border);
            onboardingGroup = strip.gameObject.AddComponent<CanvasGroup>();
            onboardingGroup.blocksRaycasts = false;
            onboardingGroup.interactable = false;
            onboardingText = Crisp(Label("Controls", strip, "WASD MOVE  ·  MOUSE AIM  ·  LMB FIRE\nRMB SKILL  ·  SHIFT / SPACE DASH  ·  Q BOND SYNC\n1/2/3 / SCROLL WEAPON  ·  ESC PAUSE",
                22, Ivory, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(onboardingText.rectTransform, strip);
            onboardingText.lineSpacing = 1.1f;
            onboarding = strip.gameObject;
            onboarding.SetActive(false);

            // Floating cues layer (under the overlays).
            cueRoot = Stretch(new GameObject("World Cues", typeof(RectTransform)).GetComponent<RectTransform>(), root);
        }

        /// <summary>Big counts (4+ digits) shrink instead of running into the icon.</summary>
        static Text EconomyValue(Text text)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = MinFontSize;
            text.resizeTextMaxSize = 30;
            return text;
        }

        Image EconomyIcon(RectTransform parent, string name, HudIconFactory.Icon icon, float y, Color color)
        {
            RectTransform rect = Box(name, parent, new Vector2(0f, 1f), new Vector2(16f, y), new Vector2(36f, 36f));
            Image image = AddImage(rect.gameObject, color);
            image.sprite = HudIconFactory.Get(icon);
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        void BuildPickerEconomy(RectTransform pickerRect)
        {
            pickHeader = pickerRect.Find("Header").GetComponent<Text>();
            pickHeader.rectTransform.sizeDelta = new Vector2(980f, 36f);
            rerollButton = MakeButton(pickerRect, "Reroll Button", new Vector2(560f, 140f), new Vector2(300f, 48f), 22, top: false, out rerollLabel);
            rerollButton.onClick.AddListener(() => RerollTerminal());
            pickNotice = Crisp(Label("Notice", pickerRect, "", 24, Danger, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(900f, 32f), centre: true));
            RectTransform n = pickNotice.rectTransform;
            n.anchorMin = n.anchorMax = n.pivot = new Vector2(0.5f, 0f);
            n.anchoredPosition = new Vector2(0f, 126f);
            pickNotice.gameObject.SetActive(false);
        }

        /// <summary>Header shows what the next pick costs and the RAM on hand; REROLL shows its price and whether it can run.</summary>
        void RefreshPickerEconomy()
        {
            int cost = BuffTerminal.NextPickCost;
            pickHeader.text = cost == 0
                ? $"BUFF TERMINAL  //  FIRST PICK FREE  ·  RAM {RunEconomy.RunRam}"
                : $"BUFF TERMINAL  //  PICK {cost} RAM  ·  RAM {RunEconomy.RunRam}";
            pickHeader.color = cost == 0 || RunEconomy.RunRam >= cost ? Color.white : Danger;
            bool terminal = openTerminal != null;
            rerollButton.gameObject.SetActive(terminal);
            rerollLabel.text = $"REROLL ({BuffTerminal.RerollCost} RAM)";
            bool can = terminal && openTerminal.CanReroll;
            rerollButton.interactable = can;
            rerollLabel.color = can ? Color.white : new Color(1f, 1f, 1f, 0.4f);
        }

        void FlashPickNotice(string text)
        {
            pickNotice.text = text;
            pickNotice.gameObject.SetActive(true);
            pickHint.gameObject.SetActive(false);
            pickNoticeEnds = Time.unscaledTime + 2.2f;
        }

        /// <summary>End card: CPU saved this run and the ARMORY / MAIN MENU button (game over and victory only).</summary>
        void SetArmory(bool show)
        {
            armoryButton.gameObject.SetActive(show);
            cpuSavedText.gameObject.SetActive(show);
            if (show) cpuSavedText.text = $"+{RunLoot.CpuThisRun} CPU SAVED  ·  {RunEconomy.SavedCpu} CPU IN THE ARMORY";
        }

        // ------------------------------------------------------------------ Pause menu
        /// <summary>Opens the Esc pause menu: time stops and player controls go off (shared with the picker hold).
        /// Not while the picker or the end card is up.</summary>
        public bool OpenPauseMenu()
        {
            if (flow == null || PauseMenuVisible || TerminalPickerVisible || flow.IsClear || flow.IsGameOver) return false;
            pausedForMenu = true;
            volumeSlider.SetValueWithoutNotify(MasterVolume);
            volumeValue.text = $"{Mathf.RoundToInt(MasterVolume * 100f)}%";
            RefreshPauseDisplayLabel();
            RefreshPauseBriefing();
            pauseMenu.SetActive(true);
            Freeze();
            return true;
        }

        /// <summary>Closes the pause menu; time comes back now, controls the next frame.</summary>
        public void ResumeFromPauseMenu()
        {
            if (!pausedForMenu && !PauseMenuVisible) return;
            pausedForMenu = false;
            pauseMenu.SetActive(false);
            Thaw(immediate: false);
        }

        public void SetMasterVolume(float value)
        {
            MasterVolume = value;
            if (volumeValue != null) volumeValue.text = $"{Mathf.RoundToInt(MasterVolume * 100f)}%";
            if (volumeSlider != null) volumeSlider.SetValueWithoutNotify(MasterVolume);
        }

        /// <summary>Esc menu DISPLAY button: flips fullscreen / windowed (saved) and relabels at once.</summary>
        public void TogglePauseFullscreen()
        {
            GameDisplaySettings.ToggleFullscreen();
            RefreshPauseDisplayLabel();
        }

        void RefreshPauseDisplayLabel()
        {
            if (pauseDisplayLabel != null) pauseDisplayLabel.text = "DISPLAY: " + GameDisplaySettings.DisplayModeName;
        }

        /// <summary>Weapon skill lines for the briefing (RMB per weapon).</summary>
        public static readonly (WeaponId weapon, string name, string skill, string line)[] WeaponSkills =
        {
            (WeaponId.Handgun, "PISTOL", "RAIL PIERCER", "pierces a line"),
            (WeaponId.Shotgun, "SHOTGUN", "CONCUSSION BLAST", "knockback"),
            (WeaponId.MeleeBlade, "BLADE", "WHIRLWIND PLASMA SLASH", "all-round spin"),
        };

        void BuildPauseMenu(RectTransform root)
        {
            const float w = 1360f, h = 800f, col = 700f, colRight = 500f;   // Electrolize: the widest briefing line needs ~520 px
            pauseMenu = Stretch(new GameObject("Pause Menu", typeof(RectTransform)).GetComponent<RectTransform>(), root).gameObject;
            AddImage(pauseMenu, new Color(0.01f, 0.012f, 0.02f, 0.78f));
            RectTransform card = Box("Card", (RectTransform)pauseMenu.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            card.pivot = new Vector2(0.5f, 0.5f);
            Frame(card, ObsidianSolid, Hairline, 1f);
            RectTransform accent = Box("Accent", card, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(w, 3f));
            AddImage(accent.gameObject, Cyan).raycastTarget = false;
            Text title = Label("Title", card, "PAUSED  //  TACTICAL BRIEFING", 44, Cyan, TextAnchor.MiddleCenter, new Vector2(0f, -22f), new Vector2(w, 60f), centre: true);
            title.fontStyle = FontStyle.Bold;

            // Settings row: master volume slider + readout, then the fullscreen / windowed toggle.
            Crisp(Label("Volume Title", card, "MASTER VOLUME", 22, Ivory, TextAnchor.MiddleLeft, new Vector2(-460f, -96f), new Vector2(240f, 30f), centre: true));
            volumeSlider = BuildSlider(card, new Vector2(-100f, -96f), new Vector2(420f, 20f));
            volumeSlider.onValueChanged.AddListener(SetMasterVolume);
            volumeValue = Crisp(Label("Volume Value", card, "100%", 22, Cyan, TextAnchor.MiddleRight, new Vector2(170f, -96f), new Vector2(120f, 30f), centre: true));
            Button display = MakeButton(card, "Pause Display Button", new Vector2(430f, -88f), new Vector2(300f, 44f), 22, top: true, out pauseDisplayLabel);
            display.onClick.AddListener(TogglePauseFullscreen);
            RefreshPauseDisplayLabel();
            RectTransform divider = Box("Divider", card, new Vector2(0.5f, 1f), new Vector2(100f, -140f), new Vector2(2f, 520f));
            divider.pivot = new Vector2(0.5f, 1f);
            AddImage(divider.gameObject, new Color(Hairline.r, Hairline.g, Hairline.b, 0.35f)).raycastTarget = false;

            // Left column: controls and weapon skills.
            RectTransform left = Box("Controls Column", card, new Vector2(0f, 1f), new Vector2(40f, -140f), new Vector2(col, 520f));
            Crisp(Label("Controls Title", left, "CONTROLS  &  WEAPON SKILLS", 24, IvoryDim, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(col, 32f)));
            pauseEquipped = Crisp(Label("Equipped", left, "", 24, Cyan, TextAnchor.MiddleLeft, new Vector2(0f, -40f), new Vector2(col, 32f)));
            pauseKeys = Label("Keys", left, "", 22, CpuGold, TextAnchor.UpperLeft, new Vector2(0f, -86f), new Vector2(160f, 420f));
            pauseKeys.fontStyle = FontStyle.Bold;
            pauseKeys.lineSpacing = 1.15f;
            pauseActions = Label("Actions", left, "", 22, OperativeText, TextAnchor.UpperLeft, new Vector2(166f, -86f), new Vector2(col - 166f, 420f));
            pauseActions.lineSpacing = 1.15f;

            // Right column: the run's active buffs with tier badges.
            RectTransform right = Box("Buffs Column", card, new Vector2(1f, 1f), new Vector2(-40f, -140f), new Vector2(colRight, 520f));
            Crisp(Label("Buffs Title", right, "ACTIVE RUN BUFFS", 24, IvoryDim, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(colRight, 32f), right: true));
            for (int i = 0; i < PauseBuffRowsMax; i++)
            {
                RectTransform row = Box($"Buff Row {i + 1}", right, new Vector2(1f, 1f), new Vector2(0f, -44f - i * PauseBuffRowStep), new Vector2(colRight, 56f));
                AddImage(row.gameObject, new Color(1f, 1f, 1f, 0.04f)).raycastTarget = false;
                var entry = new PauseBuffRow { Root = row.gameObject };
                entry.Accent = AddImage(Box("Accent", row, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 56f)).gameObject, Cyan);
                entry.Accent.raycastTarget = false;
                RectTransform badge = Box("Tier Badge", row, new Vector2(0f, 1f), new Vector2(12f, -13f), new Vector2(76f, 30f));
                entry.BadgeBack = AddImage(badge.gameObject, Cyan);
                entry.BadgeBack.raycastTarget = false;
                entry.Badge = Label("Tier", badge, "LV.1", 22, new Color(0.02f, 0.02f, 0.03f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
                Stretch(entry.Badge.rectTransform, badge);
                entry.Badge.fontStyle = FontStyle.Bold;
                entry.Text = Label("Buff", row, "", 22, OperativeText, TextAnchor.MiddleLeft, new Vector2(100f, -2f), new Vector2(colRight - 110f, 52f));
                entry.Text.horizontalOverflow = HorizontalWrapMode.Wrap;
                entry.Text.verticalOverflow = VerticalWrapMode.Truncate;
                entry.Text.resizeTextForBestFit = true;
                entry.Text.resizeTextMinSize = 22;
                entry.Text.resizeTextMaxSize = 22;
                entry.Text.supportRichText = true;
                row.gameObject.SetActive(false);
                pauseBuffRows.Add(entry);
            }
            pauseNoBuffs = Label("No Buffs", right, "No buffs acquired yet", 22, IvoryDim, TextAnchor.MiddleLeft, new Vector2(0f, -48f), new Vector2(colRight, 32f), right: true);
            pauseBuffOverflow = Label("More Buffs", right, "", 22, IvoryDim, TextAnchor.MiddleLeft, new Vector2(0f, -44f - PauseBuffRowsMax * PauseBuffRowStep), new Vector2(colRight, 30f), right: true);

            Button resume = MakeButton(card, "Pause Resume Button", new Vector2(-270f, 74f), new Vector2(240f, 52f), 24, top: false, out Text resumeLabel);
            resumeLabel.text = "RESUME";
            resume.onClick.AddListener(ResumeFromPauseMenu);
            Button restart = MakeButton(card, "Pause Restart Button", new Vector2(0f, 74f), new Vector2(260f, 52f), 24, top: false, out Text restartLabel);
            restartLabel.text = "RESTART SECTOR";
            restart.onClick.AddListener(() => { pausedForMenu = false; flow?.Restart(); });
            Button menu = MakeButton(card, "Pause Main Menu Button", new Vector2(270f, 74f), new Vector2(240f, 52f), 24, top: false, out Text menuLabel);
            menuLabel.text = "MAIN MENU";
            menu.onClick.AddListener(() => { pausedForMenu = false; flow?.LoadMainMenu(); });
            RectTransform hint = Box("Hint", card, new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(w, 30f));
            hint.pivot = new Vector2(0.5f, 0.5f);
            Text hintLabel = Label("Text", hint, "[ESC] RESUME", MinFontSize, Ivory, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(hintLabel.rectTransform, hint);
            pauseMenu.SetActive(false);
        }

        /// <summary>Fills the briefing: equipped weapon, control lines with every RMB weapon skill, and the run's buffs.</summary>
        void RefreshPauseBriefing()
        {
            WeaponId equipped = RunEconomy.EquippedWeapon;
            var keys = new StringBuilder();
            var lines = new StringBuilder();
            void Row(string key, string line)
            {
                if (keys.Length > 0) { keys.Append('\n'); lines.Append('\n'); }
                keys.Append(key);
                lines.Append(line);
            }
            Row("WASD", "Move  ·  MOUSE aim");
            Row("LMB", "Fire the equipped weapon");
            foreach (var (weapon, name, skill, line) in WeaponSkills)
            {
                bool active = weapon == equipped;
                string text = $"{name}: {skill} — {line}";
                Row(weapon == WeaponId.Handgun ? "RMB" : "", active ? $"<color=#{ColorUtility.ToHtmlStringRGB(Cyan)}>{text}</color>" : text);
                if (active) pauseEquipped.text = $"EQUIPPED: {WeaponAndReloadBridge.LevelLabel(weapon)}  ·  RMB {skill}";
            }
            Row("SPACE / SHIFT", "Dash  ·  near partner: Soul Dash");
            Row("Q", "Bond Sync — synced partner strike");
            Row("1 / 2 / 3", "Switch weapon  ·  SCROLL cycles");
            Row("R", "Reload / Perfect Reload (gold zone: +30% DMG)");
            Row("LMB (Blade)", "Slash & Deflect Enemy Shots");
            Row("ESC", "Resume");
            pauseKeys.text = keys.ToString();
            pauseActions.supportRichText = true;
            pauseActions.text = lines.ToString();

            IReadOnlyList<StatusEffect> buffs = PlayerUpgradeRun.Upgrades;
            for (int i = 0; i < pauseBuffRows.Count; i++)
            {
                PauseBuffRow row = pauseBuffRows[i];
                bool shown = i < buffs.Count;
                row.Root.SetActive(shown);
                if (!shown) continue;
                StatusEffect buff = buffs[i];
                int level = Mathf.Max(1, UpgradeLevels.LevelOf(buff.Id));
                Color rim = UpgradeCardText.Rim(buff.Id);
                row.Accent.color = rim;
                row.BadgeBack.color = rim;
                row.Badge.text = $"LV.{level}";
                string effect = UpgradeCardText.Effect(buff.Id, level);
                row.Text.text = effect.Length > 0 ? $"<b>{buff.Label}</b>\n<color=#{ColorUtility.ToHtmlStringRGB(IvoryDim)}>{effect}</color>" : $"<b>{buff.Label}</b>";
            }
            pauseNoBuffs.gameObject.SetActive(buffs.Count == 0);
            int more = buffs.Count - pauseBuffRows.Count;
            pauseBuffOverflow.text = more > 0 ? $"+{more} MORE" : "";
        }

        Slider BuildSlider(RectTransform parent, Vector2 position, Vector2 size)
        {
            RectTransform rect = Box("Master Volume Slider", parent, new Vector2(0.5f, 1f), position, size);
            rect.pivot = new Vector2(0.5f, 0.5f);
            AddImage(rect.gameObject, new Color(1f, 1f, 1f, 0.1f));
            RectTransform fillArea = Stretch(new GameObject("Fill Area", typeof(RectTransform)).GetComponent<RectTransform>(), rect);
            RectTransform fill = Stretch(new GameObject("Fill", typeof(RectTransform)).GetComponent<RectTransform>(), fillArea);
            AddImage(fill.gameObject, Cyan).raycastTarget = false;
            RectTransform handleArea = Stretch(new GameObject("Handle Area", typeof(RectTransform)).GetComponent<RectTransform>(), rect);
            handleArea.offsetMin = new Vector2(10f, 0f);
            handleArea.offsetMax = new Vector2(-10f, 0f);
            var handle = new GameObject("Handle", typeof(RectTransform)).GetComponent<RectTransform>();
            handle.SetParent(handleArea, false);
            handle.anchorMin = new Vector2(0f, 0f);
            handle.anchorMax = new Vector2(0f, 1f);
            handle.sizeDelta = new Vector2(20f, 14f);
            Image handleImage = AddImage(handle.gameObject, Ivory);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(MasterVolume);
            return slider;
        }
    }
}
