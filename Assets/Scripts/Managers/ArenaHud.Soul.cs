using TheBond.Enemies;
using TheBond.Partner;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Soul layer of the HUD: the Soul Energy ammo bar (bright cyan near the partner), the Last Stand status
    /// (LAST CHANCE READY / PARTNER OFFLINE Xs), the Soul Overcharge badge and timer, the boss stagger sub-bar
    /// (flashing STAGGERED — MELEE x2.5!), the dual TWIN VANGUARD health bars, and the Last Stand / Bond Combo cues.
    /// </summary>
    public partial class ArenaHud
    {
        static readonly Color EnergyDim = new Color(0.35f, 0.93f, 1f, 0.45f);
        static readonly Color OverchargeGold = new Color(1f, 0.82f, 0.4f);
        static readonly Color StaggerAmber = new Color(1f, 0.72f, 0.2f);

        PlayerEnergyAmmo energyAmmo;
        PlayerSoulLink soulLink;
        PlayerLastStand lastStand;
        PartnerAutoAttack partnerAttack;

        Text energyText, lastStandText, overchargeText;
        RectTransform energyFill, overchargeFill;
        Image energyFillImage;
        GameObject overchargeBox;
        RectTransform staggerBack, staggerFill;
        Image staggerFillImage;
        RectTransform twinBack0, twinBack1, twinFill0, twinFill1, singleBossBack;
        BossStagger bossStagger, twinStagger;
        bool soulBound;

        // Reload (CORE's PlayerEnergyAmmo.IsReloading / ReloadProgress01, read through WeaponAndReloadBridge).
        public const string ReloadingEnergyText = "RELOADING...";
        static readonly Color ReloadAmber = new Color(1f, 0.6f, 0.15f);
        GameObject reloadTag;
        Text reloadTagText, weaponTitle;
        RectTransform reloadTagFill;
        bool wasReloading;

        /// <summary>True while the Soul Energy bar shows the amber/gold reload state.</summary>
        public bool EnergyReloading { get; private set; }
        public bool ReloadCueVisible => reloadTag != null && reloadTag.activeSelf;
        public string ReloadCueText => reloadTagText != null ? reloadTagText.text : null;
        /// <summary>Weapon box title: the equipped weapon and its level, e.g. "PISTOL · LV.1".</summary>
        public string WeaponLevelText => weaponTitle != null ? weaponTitle.text : null;

        public float EnergyFill01 => energyFill != null ? energyFill.anchorMax.x : 0f;
        public bool EnergyBright => energyFillImage != null && energyFillImage.color == Cyan;
        public string EnergyText => energyText != null ? energyText.text : null;
        public string LastStandText => lastStandText != null ? lastStandText.text : null;
        public bool OverchargeVisible => overchargeBox != null && overchargeBox.activeSelf;
        public string OverchargeText => overchargeText != null ? overchargeText.text : null;
        public bool StaggerBarVisible => staggerBack != null && staggerBack.gameObject.activeInHierarchy;
        public float StaggerFill01 => staggerFill != null ? staggerFill.anchorMax.x : 0f;
        public bool TwinBarsVisible => twinBack0 != null && twinBack0.gameObject.activeInHierarchy;
        // ---------------------------------------------------------- Boss shield / rebirth (COMBAT, resolved by reflection)
        public const string ShieldText = "DIGITAL SHIELD — BREAK TO STOP REGEN!";
        public const string RebirthText = "PHASE 2 — REPLICA REBIRTH!";
        public const float RebirthFlashSeconds = 3.5f;
        static readonly Color ShieldCyan = new Color(0.3f, 0.95f, 1f);
        RectTransform shieldBack, shieldFill;
        Health shieldOwner;
        readonly System.Collections.Generic.List<(Component source, System.Reflection.PropertyInfo active, System.Reflection.PropertyInfo fraction,
            System.Reflection.PropertyInfo current, System.Reflection.PropertyInfo max)> shieldSources =
            new System.Collections.Generic.List<(Component, System.Reflection.PropertyInfo, System.Reflection.PropertyInfo, System.Reflection.PropertyInfo, System.Reflection.PropertyInfo)>();
        readonly System.Collections.Generic.List<(Component source, System.Reflection.PropertyInfo prop)> rebirthSources =
            new System.Collections.Generic.List<(Component, System.Reflection.PropertyInfo)>();
        bool rebirthSeen;
        float rebirthUntil = -1f, nextShieldScan;

        public bool ShieldBarVisible => shieldBack != null && shieldBack.gameObject.activeInHierarchy;
        public float ShieldFill01 => shieldFill != null ? shieldFill.anchorMax.x : 0f;
        public bool RebirthFlashing => Time.unscaledTime < rebirthUntil;

        // ---------------------------------------------------------- Perfect Reload / Katana Deflect (via BondMechanicsBridge)
        public const string PerfectWindowText = "RELOAD [R]!";
        public const string PerfectReloadText = "PERFECT RELOAD! +30% DMG";
        public const string DeflectText = "DEFLECT!";
        static readonly Color PerfectGold = new Color(1f, 0.86f, 0.3f);
        GameObject boundPlayer;
        bool mechanicsBound;

        /// <summary>True while the Soul Energy bar shows the gold perfect reload window ("RELOAD [R]!").</summary>
        public bool PerfectWindowShown { get; private set; }
        /// <summary>PERFECT RELOAD cues / DEFLECT call-outs shown this sector (tests).</summary>
        public int PerfectReloadCues { get; private set; }
        public int DeflectCallouts { get; private set; }

        public float TwinFill01(int index) => index == 0 ? (twinFill0 != null ? twinFill0.anchorMax.x : 0f) : (twinFill1 != null ? twinFill1.anchorMax.x : 0f);

        void StartSoulHud()
        {
            Health player = flow.Player;
            if (player != null)
            {
                energyAmmo = player.GetComponent<PlayerEnergyAmmo>();
                soulLink = player.GetComponent<PlayerSoulLink>();
                lastStand = player.GetComponent<PlayerLastStand>();
            }
            if (synergy != null)
            {
                partnerAttack = synergy.Partner;
                synergy.PartnerKnockedOffline += OnPartnerKnockedOffline;
                synergy.BondComboFired += OnBondComboFired;
                soulBound = true;
            }
            BondMechanicsBridge.PerfectReload += OnPerfectReload;
            BondMechanicsBridge.Deflect += OnDeflect;
            boundPlayer = player != null ? player.gameObject : null;
            BondMechanicsBridge.Bind(boundPlayer);
            mechanicsBound = true;
            UpdateSoulHud();
        }

        void StopSoulHud()
        {
            if (mechanicsBound)
            {
                BondMechanicsBridge.PerfectReload -= OnPerfectReload;
                BondMechanicsBridge.Deflect -= OnDeflect;
                BondMechanicsBridge.Unbind(boundPlayer);
                mechanicsBound = false;
            }
            if (!soulBound || synergy == null) return;
            synergy.PartnerKnockedOffline -= OnPartnerKnockedOffline;
            synergy.BondComboFired -= OnBondComboFired;
            soulBound = false;
        }

        void OnPerfectReload()
        {
            PerfectReloadCues++;
            Health player = flow != null ? flow.Player : null;
            Vector3 at = player != null ? player.transform.position + Vector3.up * 2.8f : Vector3.zero;
            ShowCue(PerfectReloadText, PerfectGold, at, 34, bold: true);
        }

        void OnDeflect(Vector3 position, int count)
        {
            DeflectCallouts++;
            FloatingDamageNumbers.ShowCallout(position + Vector3.up * 1.6f, DeflectText, PerfectGold);
        }

        void OnPartnerKnockedOffline(float seconds)
        {
            Health player = flow != null ? flow.Player : null;
            Vector3 at = player != null ? player.transform.position + Vector3.up * 2.6f : Vector3.zero;
            ShowCue($"LAST CHANCE — PARTNER OFFLINE {Mathf.CeilToInt(seconds)}s", Cyan, at, 30);
        }

        void OnBondComboFired(Health target, Vector3 point) => ShowCue("BOND COMBO!", OverchargeGold, point + Vector3.up * 1.4f, 32);

        public const string RecoveryText = "+28 HP RECOVERY";
        /// <summary>Times the carried-HP recovery toast was shown this sector (tests).</summary>
        public int RecoveryToasts { get; private set; }

        void UpdateSoulHud()
        {
            // Carried HP from the last sector (+28 recovery, never a full heal): a brief green toast over the operative.
            if (flow != null && flow.RecoveryToastPending && flow.Player != null)
            {
                flow.RecoveryToastPending = false;
                RecoveryToasts++;
                ShowCue(RecoveryText, HealthGreen, flow.Player.transform.position + Vector3.up * 2.4f, 32);
            }
            if (weaponTitle != null)
            {
                string title = WeaponAndReloadBridge.LevelLabel(loadout != null ? loadout.CurrentWeapon : RunEconomy.EquippedWeapon);
                if (weaponTitle.text != title) weaponTitle.text = title;
            }
            bool reloading = energyFill != null && (energyAmmo != null || WeaponAndReloadBridge.ReloadOverride.HasValue)
                && WeaponAndReloadBridge.IsReloading(energyAmmo);
            if (reloading)
            {
                // Empty mag / 3 s no-fire reload: the bar refills with the reload, pulsing amber to gold.
                float progress = WeaponAndReloadBridge.ReloadProgress01(energyAmmo);
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
                Color tint = Color.Lerp(ReloadAmber, OverchargeGold, pulse);
                energyFill.anchorMax = new Vector2(progress, 1f);
                energyFillImage.color = tint;
                energyText.text = ReloadingEnergyText;
                energyText.color = tint;
                reloadTag.SetActive(true);
                reloadTagText.text = $"RELOADING  {Mathf.RoundToInt(progress * 100f)}%";
                reloadTagText.color = tint;
                reloadTagFill.anchorMax = new Vector2(progress, 1f);
                if (!wasReloading && flow != null && flow.Player != null)
                    ShowCue("RELOADING", ReloadAmber, flow.Player.transform.position + Vector3.up * 2.4f, 28);
            }
            else if (reloadTag != null && reloadTag.activeSelf) reloadTag.SetActive(false);
            wasReloading = reloading;
            EnergyReloading = reloading;
            if (!reloading && energyAmmo != null && energyFill != null)
            {
                float ammo = energyAmmo.AmmoNormalized;
                bool near = energyAmmo.IsNearPartner;
                energyFill.anchorMax = new Vector2(ammo, 1f);
                energyFillImage.color = near ? Cyan : EnergyDim;
                energyText.text = $"SOUL ENERGY  {Mathf.RoundToInt(ammo * 100f)}%";
                energyText.color = near ? Cyan : IvoryDim;
            }

            // Perfect reload window (CORE): the bar flashes bright gold and asks for R.
            bool perfect = energyFill != null && BondMechanicsBridge.IsInPerfectReloadWindow(energyAmmo);
            if (perfect)
            {
                bool flash = Mathf.Repeat(Time.unscaledTime, 0.24f) < 0.14f;
                Color tint = flash ? Color.white : PerfectGold;
                energyFillImage.color = tint;
                energyText.text = PerfectWindowText;
                energyText.color = PerfectGold;
                if (reloadTag != null && reloadTag.activeSelf)
                {
                    reloadTagText.text = PerfectWindowText;
                    reloadTagText.color = PerfectGold;
                }
            }
            PerfectWindowShown = perfect;

            if (lastStandText != null)
            {
                if (partnerAttack != null && partnerAttack.IsOffline)
                {
                    lastStandText.text = $"PARTNER OFFLINE  {Mathf.CeilToInt(partnerAttack.OfflineRemaining)}s";
                    lastStandText.color = Danger;
                }
                else if (lastStand != null && lastStand.LastStandAvailable)
                {
                    lastStandText.text = "LAST CHANCE READY";
                    lastStandText.color = Cyan;
                }
                else
                {
                    lastStandText.text = lastStand != null ? "LAST CHANCE USED" : "";
                    lastStandText.color = IvoryDim;
                }
            }

            if (overchargeBox != null)
            {
                bool on = soulLink != null && soulLink.IsSoulOvercharged;
                if (overchargeBox.activeSelf != on) overchargeBox.SetActive(on);
                if (on)
                {
                    overchargeText.text = "SOUL OVERCHARGE  " + soulLink.SoulOverchargeRemaining.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s";
                    overchargeFill.anchorMax = new Vector2(soulLink.SoulOverchargeNormalized, 1f);
                }
            }
        }

        // Called by UpdateBoss while a boss is awake: dual twin bars, the stagger sub-bar and the STAGGERED call-out.
        void UpdateBossSoul()
        {
            Health boss = zones.BossHealth;
            Health second = zones.IsTwinFight ? zones.TwinHealth : null;
            if (bossStagger == null && boss != null) bossStagger = boss.GetComponent<BossStagger>();
            if (twinStagger == null && second != null) twinStagger = second.GetComponent<BossStagger>();

            bool twin = second != null;
            if (singleBossBack.gameObject.activeSelf == twin) singleBossBack.gameObject.SetActive(!twin);
            if (twinBack0.gameObject.activeSelf != twin)
            {
                twinBack0.gameObject.SetActive(twin);
                twinBack1.gameObject.SetActive(twin);
            }
            if (twin)
            {
                twinFill0.anchorMax = new Vector2(Fraction(boss), 1f);
                twinFill1.anchorMax = new Vector2(Fraction(second), 1f);
                // The combined bar (BossFill01) tracks the pair's total health.
                float max = (boss != null ? boss.MaxHealth : 0f) + second.MaxHealth;
                float cur = (boss != null && !boss.IsDead ? boss.CurrentHealth : 0f) + (second.IsDead ? 0f : second.CurrentHealth);
                bossFill.anchorMax = new Vector2(max > 0f ? Mathf.Clamp01(cur / max) : 0f, 1f);
            }

            // Stagger: the living boss with the most stagger build-up (a twin pair shares the sub-bar).
            BossStagger shown = Pick(bossStagger, boss, twinStagger, second);
            bool hasStagger = shown != null;
            if (staggerBack.gameObject.activeSelf != hasStagger) staggerBack.gameObject.SetActive(hasStagger);
            if (!hasStagger) return;
            bool staggered = shown.IsStaggered;
            float fill = staggered ? (shown.StaggerDuration > 0f ? Mathf.Clamp01(shown.StaggerRemaining / shown.StaggerDuration) : 1f) : shown.Stagger01;
            staggerFill.anchorMax = new Vector2(fill, 1f);
            bool flash = Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.3f;
            staggerFillImage.color = staggered ? (flash ? Color.white : StaggerAmber) : StaggerAmber;
            if (staggered)
            {
                bossName.text = "STAGGERED — MELEE x2.5!";
                bossName.color = flash ? StaggerAmber : Color.white;
            }
            else bossName.color = Color.white;
        }

        /// <summary>COMBAT's phase shield (any boss component with a bool IsShieldActive, e.g. BossPhaseShield) shows a cyan
        /// bar and the shield call-out; a boss component reporting HasRebirthed (BossReplica) flashes the phase 2 banner.
        /// Both are found by reflection so the HUD compiles before COMBAT ships them.</summary>
        void UpdateBossShield()
        {
            Health boss = zones.BossHealth;
            // Re-scan when the boss changes and every half second (COMBAT may add or swap the parts at runtime).
            if (boss != shieldOwner || Time.unscaledTime >= nextShieldScan)
            {
                bool newBoss = boss != shieldOwner;
                shieldOwner = boss;
                nextShieldScan = Time.unscaledTime + 0.5f;
                shieldSources.Clear();
                rebirthSources.Clear();
                if (boss != null)
                    foreach (Component c in boss.GetComponents<MonoBehaviour>())
                    {
                        if (c == null) continue;
                        System.Type t = c.GetType();
                        var active = t.GetProperty("IsShieldActive");
                        if (active != null && active.PropertyType == typeof(bool))
                            shieldSources.Add((c, active, FloatProp(t, "ShieldNormalized", "Shield01", "ShieldFraction"),
                                FloatProp(t, "ShieldCurrent", "CurrentShield"), FloatProp(t, "ShieldMaxHealth", "MaxShield")));
                        var rebirth = t.GetProperty("HasRebirthed");
                        if (rebirth != null && rebirth.PropertyType == typeof(bool)) rebirthSources.Add((c, rebirth));
                    }
                // Only a rebirth seen happening flashes the banner: a boss already reborn when found does not.
                if (newBoss)
                {
                    rebirthSeen = false;
                    foreach (var (source, prop) in rebirthSources) if ((bool)prop.GetValue(source)) rebirthSeen = true;
                }
            }

            // The first shield that is up drives the bar.
            int up = -1;
            if (boss != null && !boss.IsDead)
                for (int i = 0; i < shieldSources.Count; i++)
                    if (shieldSources[i].source != null && (bool)shieldSources[i].active.GetValue(shieldSources[i].source)) { up = i; break; }
            bool shielded = up >= 0;
            if (shieldBack.gameObject.activeSelf != shielded) shieldBack.gameObject.SetActive(shielded);
            if (shielded)
            {
                var (source, _, fraction, current, max) = shieldSources[up];
                float fill = 1f;
                if (fraction != null) fill = System.Convert.ToSingle(fraction.GetValue(source));
                else if (current != null && max != null)
                {
                    float m = System.Convert.ToSingle(max.GetValue(source));
                    fill = m > 0f ? System.Convert.ToSingle(current.GetValue(source)) / m : 1f;
                }
                shieldFill.anchorMax = new Vector2(Mathf.Clamp01(fill), 1f);
                bool staggeredNow = bossStagger != null && bossStagger.IsStaggered;
                if (!staggeredNow)
                {
                    bossName.text = ShieldText;
                    bossName.color = ShieldCyan;
                }
            }

            if (!rebirthSeen)
                foreach (var (source, prop) in rebirthSources)
                    if (source != null && (bool)prop.GetValue(source))
                    {
                        rebirthSeen = true;
                        rebirthUntil = Time.unscaledTime + RebirthFlashSeconds;
                        break;
                    }
            if (RebirthFlashing)
            {
                bool flash = Mathf.Repeat(Time.unscaledTime, 0.4f) < 0.25f;
                bossName.text = RebirthText;
                bossName.color = flash ? Danger : Color.white;
            }
        }

        static System.Reflection.PropertyInfo FloatProp(System.Type t, params string[] names)
        {
            foreach (string n in names)
            {
                var p = t.GetProperty(n);
                if (p != null && (p.PropertyType == typeof(float) || p.PropertyType == typeof(int))) return p;
            }
            return null;
        }

        static float Fraction(Health h) => h == null || h.IsDead || h.MaxHealth <= 0f ? 0f : Mathf.Clamp01(h.CurrentHealth / h.MaxHealth);

        static BossStagger Pick(BossStagger a, Health ha, BossStagger b, Health hb)
        {
            bool aOk = a != null && ha != null && !ha.IsDead;
            bool bOk = b != null && hb != null && !hb.IsDead;
            if (aOk && bOk)
            {
                if (a.IsStaggered != b.IsStaggered) return a.IsStaggered ? a : b;
                return a.Stagger01 >= b.Stagger01 ? a : b;
            }
            return aOk ? a : bOk ? b : null;
        }

        // ------------------------------------------------------------------ Layout
        void BuildSoulHud(RectTransform root)
        {
            // Soul Energy: a thin bar along the bottom of the weapon slots box, with its readout on the title row.
            var weapons = (RectTransform)root.Find("Weapon Slots");
            if (weapons != null)
            {
                energyText = Crisp(Label("Soul Energy", weapons, "SOUL ENERGY  100%", MinFontSize, IvoryDim, TextAnchor.MiddleRight,
                    new Vector2(-16f, -8f), new Vector2(224f, 28f), right: true));
                energyText.resizeTextForBestFit = true;
                energyText.resizeTextMinSize = 16;
                energyText.resizeTextMaxSize = MinFontSize;
                energyFill = Bar(weapons, "Soul Energy Bar", new Vector2(16f, -80f), 384f, 6f, EnergyDim, out energyFillImage);
                weaponTitle = weapons.Find("Title") != null ? weapons.Find("Title").GetComponent<Text>() : null;

                // Reload cue: a crisp amber tag sitting on top of the weapon box, shown only while reloading.
                RectTransform tag = Box("Reload Cue", root, new Vector2(0f, 0f), new Vector2(28f, 118f), new Vector2(260f, 40f));
                Frame(tag, Obsidian, ReloadAmber, Border);
                reloadTagFill = Bar(tag, "Reload Progress", new Vector2(2f, -34f), 256f, 4f, ReloadAmber, out _);
                reloadTagText = Crisp(Label("Text", tag, "RELOADING", 22, ReloadAmber, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
                Stretch(reloadTagText.rectTransform, tag);
                reloadTagText.fontStyle = FontStyle.Bold;
                reloadTag = tag.gameObject;
                reloadTag.SetActive(false);
            }

            // Top-right, under the run economy: Last Stand status, then the Soul Overcharge badge (only while it lasts).
            RectTransform stand = Box("Last Stand Status", root, new Vector2(1f, 1f), new Vector2(-28f, -252f), new Vector2(300f, 48f));
            Frame(stand, Obsidian, Hairline, Border);
            lastStandText = Crisp(Label("Status", stand, "LAST CHANCE READY", MinFontSize, Cyan, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(lastStandText.rectTransform, stand);

            RectTransform over = Box("Soul Overcharge", root, new Vector2(1f, 1f), new Vector2(-28f, -312f), new Vector2(300f, 60f));
            Frame(over, Obsidian, OverchargeGold, Border);
            overchargeText = Crisp(Label("Label", over, "SOUL OVERCHARGE", MinFontSize, OverchargeGold, TextAnchor.MiddleCenter, new Vector2(0f, -6f), new Vector2(280f, 30f), centre: true));
            overchargeFill = Bar(over, "Timer", new Vector2(14f, -42f), 272f, 6f, OverchargeGold, out _);
            overchargeBox = over.gameObject;
            overchargeBox.SetActive(false);

            // Boss bar: a stagger sub-bar under the health bar, and dual bars for a twin pair.
            RectTransform boss = (RectTransform)bossGroup.transform;
            singleBossBack = (RectTransform)bossFill.parent;
            staggerFill = Bar(boss, "Boss Stagger", new Vector2(20f, -73f), 700f, 6f, StaggerAmber, out staggerFillImage);
            staggerBack = (RectTransform)staggerFill.parent;
            staggerBack.gameObject.SetActive(false);
            twinFill0 = Bar(boss, "Twin Health A", new Vector2(20f, -52f), 345f, 18f, Danger, out _);
            twinFill1 = Bar(boss, "Twin Health B", new Vector2(375f, -52f), 345f, 18f, Purple, out _);
            twinBack0 = (RectTransform)twinFill0.parent;
            twinBack1 = (RectTransform)twinFill1.parent;
            twinBack0.gameObject.SetActive(false);
            twinBack1.gameObject.SetActive(false);
            shieldFill = Bar(boss, "Boss Shield", new Vector2(20f, -83f), 700f, 6f, ShieldCyan, out _);
            shieldBack = (RectTransform)shieldFill.parent;
            shieldBack.gameObject.SetActive(false);
        }
    }
}
