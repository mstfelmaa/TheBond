using TheBond.Shared;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Code-built uGUI title screen: STILL ME, a tagline, PLAY (fresh run, loads Sector 01), ARMORY (spend saved CPU on
    /// permanent weapon unlocks and pick the starting weapon), CONTROLS (overlay) and QUIT. Enter plays, Esc closes an overlay.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        static readonly Color Cyan = new Color(0.3f, 0.93f, 1f);
        static readonly Color Gold = new Color(1f, 0.74f, 0.32f);
        static readonly Color TextDim = new Color(0.8f, 0.78f, 0.74f);
        static readonly Color Ivory = new Color(0.93f, 0.91f, 0.86f);
        static readonly Color Danger = new Color(1f, 0.38f, 0.3f);
        static readonly Color ButtonIdle = new Color(0.3f, 0.93f, 1f, 0.16f);

        [SerializeField] string firstScene = "StartCorridor";   // the quiet Awakening Chamber before Sector 01

        /// <summary>Set before loading the menu (end card "ARMORY / MAIN MENU") to open the armory straight away.</summary>
        public static bool OpenArmoryOnLoad;

        /// <summary>The armory's weapons, in the order shown, with their display names.</summary>
        public static readonly (WeaponId weapon, string name, string blurb)[] ArmoryWeapons =
        {
            (WeaponId.Handgun, "PISTOL", "Reliable bolt sidearm. Always unlocked."),
            (WeaponId.Shotgun, "SHOTGUN", "Wide pellet spread for close crowds."),
            (WeaponId.MeleeBlade, "MELEE BLADE", "Heavy arc slash. Get close, hit hard."),
        };

        Font font;
        GameObject controlsOverlay, armoryOverlay, settingsOverlay;
        Button playButton, armoryButton, controlsButton, quitButton, settingsButton;
        Slider settingsVolume;
        Text settingsVolumeValue, settingsDisplayLabel, settingsResetLabel, settingsNotice;
        bool resetArmed;
        public const string ResetProgressLabel = "RESET PROGRESS", ConfirmResetLabel = "CONFIRM RESET?";
        Text armoryCpu, armoryNotice;
        Text[] weaponStatus;
        Text[] weaponActionLabels;
        Button[] weaponActions;
        Image[] weaponRows;
        Text[] weaponLevels, weaponPower, weaponUpgradeLabels;
        Image[][] weaponPips;
        Button[] weaponUpgrades;

        /// <summary>Pips in each armory row's level bar (the weapon max level).</summary>
        public const int ArmoryPipCount = 5;
        static readonly Color PipOff = new Color(0.93f, 0.91f, 0.86f, 0.14f);

        public string FirstScene => firstScene;
        public bool ControlsVisible => controlsOverlay != null && controlsOverlay.activeSelf;
        public bool ArmoryVisible => armoryOverlay != null && armoryOverlay.activeSelf;
        public string ArmoryCpuText => armoryCpu != null ? armoryCpu.text : null;
        /// <summary>Status line and action button label of armory row <paramref name="i"/> (ArmoryWeapons order), for tests.</summary>
        public string ArmoryStatus(int i) => weaponStatus[i].text;
        public string ArmoryAction(int i) => weaponActions[i].gameObject.activeSelf ? weaponActionLabels[i].text : null;
        public Button ArmoryButton => armoryButton;
        /// <summary>Armory row <paramref name="i"/>: "LV.1 / 5" or "LV.5 MAX".</summary>
        public string ArmoryLevelText(int i) => weaponLevels[i].text;
        /// <summary>Armory row <paramref name="i"/>: "POWER 52%" .. "POWER 100%".</summary>
        public string ArmoryPowerText(int i) => weaponPower[i].text;
        /// <summary>Lit pips in armory row <paramref name="i"/>'s level bar.</summary>
        public int ArmoryPipsFilled(int i)
        {
            int lit = 0;
            foreach (Image pip in weaponPips[i]) if (pip.gameObject.activeSelf && pip.color != PipOff) lit++;
            return lit;
        }
        public int ArmoryPipsShown(int i)
        {
            int shown = 0;
            foreach (Image pip in weaponPips[i]) if (pip.gameObject.activeSelf) shown++;
            return shown;
        }
        /// <summary>Upgrade button label of row <paramref name="i"/> ("UPGRADE · 3 CPU" / "MAXED"), null when hidden.</summary>
        public string ArmoryUpgradeLabel(int i) => weaponUpgrades[i].gameObject.activeSelf ? weaponUpgradeLabels[i].text : null;
        public bool ArmoryUpgradeInteractable(int i) => weaponUpgrades[i].gameObject.activeSelf && weaponUpgrades[i].interactable;
        public string ArmoryNoticeText => armoryNotice != null ? armoryNotice.text : null;
        public Button PlayButton => playButton;
        public Button ControlsButton => controlsButton;
        public Button QuitButton => quitButton;
        public Button SettingsButton => settingsButton;
        public bool SettingsVisible => settingsOverlay != null && settingsOverlay.activeSelf;
        /// <summary>The settings overlay's MASTER VOLUME slider (0-1, "TheBond.MasterVolume").</summary>
        public Slider SettingsVolumeSlider => settingsVolume;
        public string SettingsVolumeText => settingsVolumeValue != null ? settingsVolumeValue.text : null;
        /// <summary>The settings overlay's DISPLAY MODE button label ("FULLSCREEN" / "WINDOWED").</summary>
        public string SettingsDisplayLabel => settingsDisplayLabel != null ? settingsDisplayLabel.text : null;
        /// <summary>The SAVE DATA button label: "RESET PROGRESS", or "CONFIRM RESET?" once armed.</summary>
        public string SettingsResetLabel => settingsResetLabel != null ? settingsResetLabel.text : null;
        /// <summary>The settings notice line under SAVE DATA (blank by default).</summary>
        public string SettingsNoticeText => settingsNotice != null ? settingsNotice.text : null;

        void Awake()
        {
            Time.timeScale = 1f;
            GameDisplaySettings.ApplySaved();
            font = UiFont.Load();
            BuildCanvas();
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var eventSystem = new GameObject("EventSystem", typeof(EventSystem));
                eventSystem.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            RefreshArmory();
            if (OpenArmoryOnLoad)
            {
                OpenArmoryOnLoad = false;
                armoryOverlay.SetActive(true);
            }
        }

        void OnEnable() => RunEconomy.CpuChanged += OnCpuChanged;
        void OnDisable() => RunEconomy.CpuChanged -= OnCpuChanged;
        void OnCpuChanged(int _) => RefreshArmory();

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame && SettingsVisible) ToggleSettings();
            else if (keyboard.escapeKey.wasPressedThisFrame && ControlsVisible) ToggleControls();
            else if (keyboard.escapeKey.wasPressedThisFrame && ArmoryVisible) ToggleArmory();
            else if (ArmoryVisible)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) ArmoryActivate(0);
                else if (keyboard.digit2Key.wasPressedThisFrame) ArmoryActivate(1);
                else if (keyboard.digit3Key.wasPressedThisFrame) ArmoryActivate(2);
                return;
            }
            else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) Play();
        }

        /// <summary>Starts a fresh run at Sector 01.</summary>
        public void Play()
        {
            NarrativeRun.ResetRun();
            SceneManager.LoadScene(firstScene);
        }

        public void ToggleControls() => controlsOverlay.SetActive(!controlsOverlay.activeSelf);

        /// <summary>Opens / closes the SETTINGS overlay (volume + display mode), synced with the saved values on open.</summary>
        public void ToggleSettings()
        {
            bool open = !settingsOverlay.activeSelf;
            DisarmReset();   // closing or reopening always drops a half-made reset
            if (open) RefreshSettings();
            settingsOverlay.SetActive(open);
        }

        /// <summary>Test-facing alias of the RESET PROGRESS button.</summary>
        public void ClickSettingsReset() => ClickResetProgress();

        /// <summary>RESET PROGRESS, two clicks: the first only arms ("CONFIRM RESET?"), the second wipes saved CPU, weapon
        /// unlocks, levels and the loadout (Handgun) plus the run. Volume and display mode are kept.</summary>
        public void ClickResetProgress()
        {
            if (!resetArmed)
            {
                resetArmed = true;
                settingsResetLabel.text = ConfirmResetLabel;
                settingsNotice.color = Danger;
                settingsNotice.text = "Click again to wipe saved CPU, weapon unlocks and levels.";
                return;
            }
            RunEconomy.ResetMetaForTests();
            NarrativeRun.ResetRun();
            RefreshArmory();
            resetArmed = false;
            settingsResetLabel.text = ResetProgressLabel;
            settingsNotice.color = Cyan;
            settingsNotice.text = "PROGRESS RESET.";
            RefreshSettings();
        }

        void DisarmReset()
        {
            resetArmed = false;
            if (settingsResetLabel != null) settingsResetLabel.text = ResetProgressLabel;
            if (settingsNotice != null) settingsNotice.text = "";
        }

        public void SetSettingsVolume(float value)
        {
            GameDisplaySettings.MasterVolume = value;
            RefreshSettings();
        }

        /// <summary>DISPLAY MODE button: flips fullscreen / windowed (saved) and relabels at once.</summary>
        public void ToggleSettingsFullscreen()
        {
            GameDisplaySettings.ToggleFullscreen();
            RefreshSettings();
        }

        void RefreshSettings()
        {
            float volume = GameDisplaySettings.MasterVolume;
            settingsVolume.SetValueWithoutNotify(volume);
            settingsVolumeValue.text = $"{Mathf.RoundToInt(volume * 100f)}%";
            settingsDisplayLabel.text = GameDisplaySettings.DisplayModeName;
        }

        public void ToggleArmory()
        {
            armoryNotice.text = "";
            RefreshArmory();
            armoryOverlay.SetActive(!armoryOverlay.activeSelf);
        }

        /// <summary>The armory row's action: unlock with saved CPU, or equip it as the starting weapon. True if it did either.</summary>
        public bool ArmoryActivate(int index)
        {
            if (index < 0 || index >= ArmoryWeapons.Length) return false;
            var (weapon, name, _) = ArmoryWeapons[index];
            bool done;
            if (!RunEconomy.IsWeaponUnlocked(weapon))
            {
                int cost = RunEconomy.GetWeaponCost(weapon);
                done = RunEconomy.TryUnlockWeapon(weapon);
                if (done) RunEconomy.TryEquipWeapon(weapon);
                armoryNotice.text = done ? $"{name} UNLOCKED AND EQUIPPED" : $"NEED {cost} CPU  ·  YOU HAVE {RunEconomy.SavedCpu}";
                armoryNotice.color = done ? Cyan : new Color(1f, 0.45f, 0.4f);
            }
            else
            {
                done = RunEconomy.TryEquipWeapon(weapon);
                armoryNotice.text = done ? $"{name} EQUIPPED" : "";
                armoryNotice.color = Cyan;
            }
            RefreshArmory();
            return done;
        }

        /// <summary>Armory row's UPGRADE: spends saved CPU through RunEconomy (CORE) for the next weapon level.</summary>
        public bool ArmoryUpgrade(int index)
        {
            if (index < 0 || index >= ArmoryWeapons.Length) return false;
            var (weapon, name, _) = ArmoryWeapons[index];
            bool done = false;
            Color bad = new Color(1f, 0.45f, 0.4f);
            if (!RunEconomy.IsWeaponUnlocked(weapon))
            {
                armoryNotice.text = $"UNLOCK {name} FIRST";
                armoryNotice.color = bad;
            }
            else if (WeaponAndReloadBridge.IsWeaponMaxed(weapon))
            {
                armoryNotice.text = $"{name} IS MAXED";
                armoryNotice.color = Gold;
            }
            else if (!WeaponAndReloadBridge.HasWeaponLevels)
            {
                armoryNotice.text = "WEAPON UPGRADES OFFLINE";
                armoryNotice.color = bad;
            }
            else
            {
                int cost = WeaponAndReloadBridge.GetWeaponUpgradeCost(weapon);
                done = WeaponAndReloadBridge.TryUpgradeWeapon(weapon);
                armoryNotice.text = done
                    ? $"{name} UPGRADED TO LV.{WeaponAndReloadBridge.GetWeaponLevel(weapon)}"
                    : $"NEED {cost} CPU · YOU HAVE {RunEconomy.SavedCpu}";
                armoryNotice.color = done ? Cyan : bad;
            }
            RefreshArmory();
            return done;
        }

        void RefreshArmory()
        {
            if (armoryCpu == null) return;
            armoryCpu.text = $"SAVED CPU  {RunEconomy.SavedCpu}";
            WeaponId equipped = RunEconomy.EquippedWeapon;
            for (int i = 0; i < ArmoryWeapons.Length; i++)
            {
                WeaponId weapon = ArmoryWeapons[i].weapon;
                bool unlocked = RunEconomy.IsWeaponUnlocked(weapon);
                bool isEquipped = unlocked && weapon == equipped;
                int cost = RunEconomy.GetWeaponCost(weapon);
                weaponStatus[i].text = isEquipped ? "EQUIPPED" : unlocked ? "UNLOCKED" : $"LOCKED  ·  {cost} CPU";
                weaponStatus[i].color = isEquipped ? Cyan : unlocked ? Ivory : Gold;
                weaponActions[i].gameObject.SetActive(!isEquipped);
                weaponActionLabels[i].text = unlocked ? "EQUIP" : $"UNLOCK  {cost} CPU";
                bool affordable = unlocked || RunEconomy.SavedCpu >= cost;
                weaponActions[i].interactable = affordable;
                weaponActionLabels[i].color = affordable ? Color.white : new Color(1f, 1f, 1f, 0.4f);
                weaponRows[i].color = isEquipped ? new Color(0.3f, 0.93f, 1f, 0.12f) : new Color(0.93f, 0.91f, 0.86f, 0.05f);

                // Level: "LV.2 / 5" + lit pips + power, then UPGRADE · X CPU (or MAXED) for unlocked weapons.
                int max = WeaponAndReloadBridge.MaxWeaponLevel;
                int level = WeaponAndReloadBridge.GetWeaponLevel(weapon);
                bool maxed = level >= max;
                weaponLevels[i].text = maxed ? $"LV.{level} MAX" : $"LV.{level} / {max}";
                weaponLevels[i].color = !unlocked ? TextDim : maxed ? Gold : Ivory;
                weaponPower[i].text = $"POWER {WeaponAndReloadBridge.PowerPercent(level)}%";
                weaponPower[i].color = unlocked ? Cyan : TextDim;
                Color lit = !unlocked ? new Color(0.93f, 0.91f, 0.86f, 0.4f) : maxed ? Gold : Cyan;
                for (int p = 0; p < weaponPips[i].Length; p++)
                {
                    weaponPips[i][p].gameObject.SetActive(p < max);
                    weaponPips[i][p].color = p < level ? lit : PipOff;
                }
                int upgradeCost = WeaponAndReloadBridge.GetWeaponUpgradeCost(weapon);
                bool canUpgrade = unlocked && !maxed && WeaponAndReloadBridge.HasWeaponLevels && RunEconomy.SavedCpu >= upgradeCost;
                weaponUpgrades[i].gameObject.SetActive(unlocked);
                weaponUpgradeLabels[i].text = maxed ? "MAXED" : !WeaponAndReloadBridge.HasWeaponLevels ? "UPGRADES OFFLINE" : $"UPGRADE · {upgradeCost} CPU";
                weaponUpgrades[i].interactable = canUpgrade;
                weaponUpgradeLabels[i].color = maxed ? Gold : canUpgrade ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            }
        }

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

            Text title = Label("Title", root, "STILL ME", 132, Gold, new Vector2(120f, 300f), new Vector2(900f, 150f));
            title.fontStyle = FontStyle.Bold;
            // 440 px wide inside the 820 px shade: two balanced lines ("...out of the / tower that split you."), never
            // past the shade or the screen edge. At 620 px the last word "you." was left alone on line two.
            Text tagline = Label("Tagline", root, "Two halves of one mind. One way out of the tower that split you.", 23, TextDim, new Vector2(124f, 200f), new Vector2(440f, 76f));
            tagline.horizontalOverflow = HorizontalWrapMode.Wrap;
            tagline.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform rule = Rect("Rule", root, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(124f, 150f), new Vector2(120f, 3f));
            rule.pivot = new Vector2(0f, 0.5f);
            Image(rule.gameObject, Cyan);

            playButton = MenuButton(root, "PLAY", new Vector2(124f, 60f), Play);
            armoryButton = MenuButton(root, "ARMORY", new Vector2(124f, -16f), ToggleArmory);
            controlsButton = MenuButton(root, "CONTROLS", new Vector2(124f, -92f), ToggleControls);
            settingsButton = MenuButton(root, "SETTINGS", new Vector2(124f, -168f), ToggleSettings);
            quitButton = MenuButton(root, "QUIT", new Vector2(124f, -244f), Quit);
            Label("Hint", root, "[ENTER] PLAY", 16, new Color(TextDim.r, TextDim.g, TextDim.b, 0.7f), new Vector2(124f, -322f), new Vector2(400f, 24f));

            // Controls overlay: a clean two-column table laid out by a VerticalLayoutGroup (one row per control).
            controlsOverlay = Rect("Controls Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            Image(controlsOverlay, new Color(0.01f, 0.012f, 0.02f, 0.78f));
            RectTransform card = Rect("Card", (RectTransform)controlsOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 720f));
            Image(card.gameObject, new Color(0.025f, 0.03f, 0.04f, 0.96f));
            Hairlines(card, new Color(0.93f, 0.91f, 0.86f, 0.5f));
            RectTransform accent = Rect("Accent", card, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f));
            accent.pivot = new Vector2(0.5f, 1f);
            Image(accent.gameObject, Cyan);
            Text header = Label("Header", card, "CONTROLS", 36, Ivory, new Vector2(0f, 300f), new Vector2(600f, 56f), TextAnchor.MiddleCenter);
            header.fontStyle = FontStyle.Bold;

            RectTransform table = Rect("Controls Table", card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(560f, 500f));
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
                // Long actions wrap onto two lines in a taller row; the rest stay compact so ten rows fit the card.
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = action.Length > 24 ? 64f : 42f;
                Image(row.gameObject, new Color(0.93f, 0.91f, 0.86f, 0.05f));
                var rowLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                rowLayout.padding = new RectOffset(18, 18, 0, 0);
                rowLayout.spacing = 24f;
                rowLayout.childAlignment = TextAnchor.MiddleLeft;
                rowLayout.childControlWidth = true;
                rowLayout.childControlHeight = true;
                rowLayout.childForceExpandWidth = false;
                rowLayout.childForceExpandHeight = true;
                Text keyCell = Cell(row, "Key", key, Gold, TextAnchor.MiddleRight, 170f);
                keyCell.fontStyle = FontStyle.Bold;
                Cell(row, "Action", action, Ivory, TextAnchor.MiddleLeft, 320f);
            }
            Button close = MenuButton(card, "BACK", new Vector2(0f, -290f), ToggleControls, centred: true);
            ((RectTransform)close.transform).sizeDelta = new Vector2(240f, 52f);
            Label("Hint", card, "[ESC] BACK", 15, TextDim, new Vector2(0f, -334f), new Vector2(300f, 22f), TextAnchor.MiddleCenter);
            controlsOverlay.SetActive(false);
            BuildSettings(root);
            BuildArmory(root);
        }

        // Settings: a compact card with MASTER VOLUME (slider + %) and DISPLAY MODE (fullscreen / windowed), and BACK.
        void BuildSettings(RectTransform root)
        {
            settingsOverlay = Rect("Settings Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            Image(settingsOverlay, new Color(0.01f, 0.012f, 0.02f, 0.78f));
            RectTransform card = Rect("Card", (RectTransform)settingsOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 500f));
            Image(card.gameObject, new Color(0.025f, 0.03f, 0.04f, 0.96f));
            Hairlines(card, new Color(0.93f, 0.91f, 0.86f, 0.5f));
            RectTransform accent = Rect("Accent", card, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f));
            accent.pivot = new Vector2(0.5f, 1f);
            Image(accent.gameObject, Cyan);
            Label("Header", card, "SETTINGS", 36, Ivory, new Vector2(0f, 196f), new Vector2(600f, 56f), TextAnchor.MiddleCenter).fontStyle = FontStyle.Bold;

            Label("Volume Title", card, "MASTER VOLUME", 22, Gold, new Vector2(-170f, 128f), new Vector2(260f, 32f), TextAnchor.MiddleLeft).fontStyle = FontStyle.Bold;
            settingsVolumeValue = Label("Volume Value", card, "100%", 22, Cyan, new Vector2(250f, 128f), new Vector2(100f, 32f), TextAnchor.MiddleRight);
            settingsVolume = SettingsSlider(card, new Vector2(0f, 88f), new Vector2(560f, 20f));
            settingsVolume.onValueChanged.AddListener(SetSettingsVolume);

            Label("Display Title", card, "DISPLAY MODE", 22, Gold, new Vector2(-170f, 20f), new Vector2(260f, 32f), TextAnchor.MiddleLeft).fontStyle = FontStyle.Bold;
            Button display = MenuButton(card, "FULLSCREEN", new Vector2(160f, 20f), ToggleSettingsFullscreen, centred: true);
            display.name = "Display Mode Button";
            ((RectTransform)display.transform).sizeDelta = new Vector2(240f, 52f);
            settingsDisplayLabel = display.GetComponentInChildren<Text>();
            settingsDisplayLabel.fontSize = 24;

            // Row 3: SAVE DATA, a destructive action, so the button is tinted crimson with a danger edge.
            Label("Save Title", card, "SAVE DATA", 22, Gold, new Vector2(-170f, -56f), new Vector2(260f, 32f), TextAnchor.MiddleLeft).fontStyle = FontStyle.Bold;
            Button reset = MenuButton(card, ResetProgressLabel, new Vector2(160f, -56f), ClickResetProgress, centred: true);
            reset.name = "Reset Progress Button";
            ((RectTransform)reset.transform).sizeDelta = new Vector2(240f, 52f);
            reset.GetComponent<Image>().color = new Color(Danger.r, Danger.g, Danger.b, 0.16f);
            reset.transform.Find("Edge").GetComponent<Image>().color = Danger;
            settingsResetLabel = reset.GetComponentInChildren<Text>();
            settingsResetLabel.fontSize = 22;
            settingsNotice = Label("Notice", card, "", 20, Danger, new Vector2(0f, -110f), new Vector2(620f, 30f), TextAnchor.MiddleCenter);

            Button close = MenuButton(card, "BACK", new Vector2(0f, -166f), ToggleSettings, centred: true);
            ((RectTransform)close.transform).sizeDelta = new Vector2(240f, 52f);
            Label("Hint", card, "[ESC] BACK", 15, TextDim, new Vector2(0f, -212f), new Vector2(300f, 22f), TextAnchor.MiddleCenter);
            RefreshSettings();
            settingsOverlay.SetActive(false);
        }

        Slider SettingsSlider(RectTransform parent, Vector2 position, Vector2 size)
        {
            RectTransform rect = Rect("Master Volume Slider", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
            Image(rect.gameObject, new Color(0.93f, 0.91f, 0.86f, 0.12f));
            RectTransform fillArea = Rect("Fill Area", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            RectTransform fill = Rect("Fill", fillArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Image(fill.gameObject, Cyan);
            RectTransform handleArea = Rect("Handle Area", rect, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24f, 0f));
            RectTransform handle = Rect("Handle", handleArea, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(24f, 16f));
            Image handleImage = Image(handle.gameObject, Ivory);
            var slider = rect.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            return slider;
        }

        // Armory: saved CPU, one row per weapon (name, blurb, status, UNLOCK / EQUIP), and BACK.
        void BuildArmory(RectTransform root)
        {
            armoryOverlay = Rect("Armory Overlay", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            Image(armoryOverlay, new Color(0.01f, 0.012f, 0.02f, 0.82f));
            RectTransform card = Rect("Card", (RectTransform)armoryOverlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 680f));
            Image(card.gameObject, new Color(0.025f, 0.03f, 0.04f, 0.96f));
            Hairlines(card, new Color(0.93f, 0.91f, 0.86f, 0.5f));
            RectTransform accent = Rect("Accent", card, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f));
            accent.pivot = new Vector2(0.5f, 1f);
            Image(accent.gameObject, Gold);
            Label("Header", card, "ARMORY", 40, Ivory, new Vector2(0f, 290f), new Vector2(760f, 56f), TextAnchor.MiddleCenter).fontStyle = FontStyle.Bold;
            armoryCpu = Label("Saved CPU", card, "", 28, Gold, new Vector2(0f, 246f), new Vector2(760f, 40f), TextAnchor.MiddleCenter);
            armoryCpu.fontStyle = FontStyle.Bold;
            Label("Note", card, "CPU survives death. Your equipped weapon starts every run.", 20, TextDim,
                new Vector2(0f, 210f), new Vector2(760f, 30f), TextAnchor.MiddleCenter);

            int n = ArmoryWeapons.Length;
            weaponStatus = new Text[n];
            weaponActions = new Button[n];
            weaponActionLabels = new Text[n];
            weaponRows = new Image[n];
            weaponLevels = new Text[n];
            weaponPower = new Text[n];
            weaponUpgradeLabels = new Text[n];
            weaponUpgrades = new Button[n];
            weaponPips = new Image[n][];
            for (int i = 0; i < n; i++)
            {
                int index = i;
                var (_, name, blurb) = ArmoryWeapons[i];
                RectTransform row = Rect("Weapon " + name, card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 128f - i * 120f), new Vector2(900f, 108f));
                weaponRows[i] = Image(row.gameObject, new Color(0.93f, 0.91f, 0.86f, 0.05f));
                Text label = RowLabel(row, "Name", $"[{i + 1}]  {name}", 28, Color.white, new Vector2(22f, 26f), new Vector2(300f, 36f));
                label.fontStyle = FontStyle.Bold;
                weaponStatus[i] = RowLabel(row, "Status", "", 20, Ivory, new Vector2(22f, -4f), new Vector2(300f, 28f));
                weaponStatus[i].fontStyle = FontStyle.Bold;
                RowLabel(row, "Blurb", blurb, 18, TextDim, new Vector2(22f, -32f), new Vector2(380f, 26f));

                // Level column: LV.1 / 5, five crisp pips, power %.
                weaponLevels[i] = RowLabel(row, "Level", "", 22, Ivory, new Vector2(420f, 26f), new Vector2(200f, 30f));
                weaponLevels[i].fontStyle = FontStyle.Bold;
                weaponPips[i] = new Image[ArmoryPipCount];
                for (int p = 0; p < ArmoryPipCount; p++)
                {
                    RectTransform pip = Rect("Pip " + (p + 1), row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(420f + p * 40f, -2f), new Vector2(34f, 8f));
                    pip.pivot = new Vector2(0f, 0.5f);
                    weaponPips[i][p] = Image(pip.gameObject, PipOff);
                    weaponPips[i][p].raycastTarget = false;
                }
                weaponPower[i] = RowLabel(row, "Power", "", 18, Cyan, new Vector2(420f, -30f), new Vector2(200f, 26f));
                weaponPower[i].fontStyle = FontStyle.Bold;

                // Buttons, stacked on the right: EQUIP / UNLOCK on top, UPGRADE · X CPU under it.
                weaponActions[i] = RowButton(row, "Action", () => ArmoryActivate(index), 24f, out weaponActionLabels[i]);
                weaponUpgrades[i] = RowButton(row, "Upgrade", () => ArmoryUpgrade(index), -26f, out weaponUpgradeLabels[i]);
            }
            armoryNotice = Label("Notice", card, "", 22, Cyan, new Vector2(0f, -236f), new Vector2(760f, 30f), TextAnchor.MiddleCenter);
            Button back = MenuButton(card, "BACK", new Vector2(0f, -288f), ToggleArmory, centred: true);
            ((RectTransform)back.transform).sizeDelta = new Vector2(240f, 52f);
            armoryOverlay.SetActive(false);
        }

        Button RowButton(RectTransform row, string name, UnityEngine.Events.UnityAction action, float y, out Text label)
        {
            Button button = MenuButton(row, name, Vector2.zero, action, centred: true);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-16f, y);
            rect.sizeDelta = new Vector2(230f, 44f);
            label = button.GetComponentInChildren<Text>();
            label.fontSize = 20;
            return button;
        }

        Text RowLabel(RectTransform row, string name, string text, int size, Color color, Vector2 position, Vector2 box)
        {
            RectTransform rect = Rect(name, row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), position, box);
            rect.pivot = new Vector2(0f, 0.5f);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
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
            ("SPACE / SHIFT", "Dash"), ("Q", "Bond Sync"), ("1 / 2 / 3", "Switch Weapon"),
            ("R", "Reload / Perfect Reload (gold zone: +30% DMG)"), ("LMB (Blade)", "Slash & Deflect Enemy Shots"), ("ESC", "Pause"),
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
