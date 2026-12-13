using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// A buff/debuff/upgrade definition. Multipliers are 1 for "no change"; statuses stack multiplicatively.
    /// FireRate > 1 fires faster; DashCooldown &lt; 1 dashes more often.
    /// </summary>
    [Serializable]
    public struct StatusEffect
    {
        public string Id;
        public string Label;
        public bool IsDebuff;
        public Color AccentColor;
        public float Damage;
        public float FireRate;
        public float MoveSpeed;
        public float DashCooldown;
        [Tooltip("Seconds; 0 or less = lasts until removed.")]
        public float Duration;
        [Tooltip("Flat max-health bonus applied once through Health.IncreaseMaxHealth (with an equal heal) when the status is added.")]
        public float MaxHealthBonus;

        public StatusEffect(string id, string label, bool isDebuff, Color accent,
            float damage = 1f, float fireRate = 1f, float moveSpeed = 1f, float dashCooldown = 1f, float duration = 0f,
            float maxHealthBonus = 0f)
        {
            Id = id; Label = label; IsDebuff = isDebuff; AccentColor = accent;
            Damage = damage; FireRate = fireRate; MoveSpeed = moveSpeed; DashCooldown = dashCooldown; Duration = duration;
            MaxHealthBonus = maxHealthBonus;
        }

        public StatusEffect WithDuration(float seconds) { var e = this; e.Duration = seconds; return e; }
    }

    /// <summary>Read-only view of an active status for HUD badges.</summary>
    public readonly struct ActiveStatus
    {
        public readonly string Id;
        public readonly string Label;
        public readonly bool IsDebuff;
        public readonly Color AccentColor;
        /// <summary>Seconds left, or +Infinity for statuses without a duration.</summary>
        public readonly float Remaining;
        /// <summary>True when the status is a run upgrade that carries across sectors.</summary>
        public readonly bool IsRunUpgrade;

        public ActiveStatus(StatusEffect e, float remaining, bool isRunUpgrade)
        {
            Id = e.Id; Label = e.Label; IsDebuff = e.IsDebuff; AccentColor = e.AccentColor;
            Remaining = remaining; IsRunUpgrade = isRunUpgrade;
        }
    }

    /// <summary>Ready-made statuses for upgrades and pickups. Integration can also build its own StatusEffects.</summary>
    public static class PlayerStatusPresets
    {
        public static readonly Color Gold = new Color(1f, 0.78f, 0.3f);
        public static readonly Color Cyan = new Color(0.35f, 0.95f, 1f);
        public static readonly Color Magenta = new Color(1f, 0.25f, 0.75f);

        public static StatusEffect DamageUp25 => new StatusEffect("dmg_up_25", "+25% DMG", false, Gold, damage: 1.25f);
        public static StatusEffect RapidDash => new StatusEffect("rapid_dash", "RAPID DASH", false, Cyan, dashCooldown: 0.6f);
        public static StatusEffect SyncBoost => new StatusEffect("sync_boost", "SYNC BOOST", false, Cyan, fireRate: 1.25f, moveSpeed: 1.1f);
        public static StatusEffect StaticDrift => new StatusEffect("static_drift", "STATIC DRIFT", true, Magenta, moveSpeed: 0.8f, fireRate: 0.85f);

        public static readonly Color Amber = new Color(1f, 0.6f, 0.2f);

        // ---------- 10-buff run catalog (Ids are the PlayerUpgradeRun constants) ----------
        // Offense
        public static StatusEffect RicochetRounds => new StatusEffect(PlayerUpgradeRun.RicochetRounds, "RICOCHET ROUNDS", false, Gold);
        public static StatusEffect PiercingRail => new StatusEffect(PlayerUpgradeRun.PiercingRail, "PIERCING RAIL", false, Gold);
        public static StatusEffect OverclockedCadence => new StatusEffect(PlayerUpgradeRun.OverclockedCadence, "OVERCLOCKED CADENCE", false, Gold, fireRate: 1.25f);
        public static StatusEffect VolatileImpact => new StatusEffect(PlayerUpgradeRun.VolatileImpact, "VOLATILE IMPACT", false, Amber);
        // Mobility / defense
        public static StatusEffect PhaseDash => new StatusEffect(PlayerUpgradeRun.PhaseDash, "PHASE DASH", false, Cyan, dashCooldown: 0.7f);
        public static StatusEffect KineticPlating => new StatusEffect(PlayerUpgradeRun.KineticPlating, "KINETIC PLATING", false, Gold, maxHealthBonus: 30f);
        public static StatusEffect AdrenalineLoop => new StatusEffect(PlayerUpgradeRun.AdrenalineLoop, "ADRENALINE LOOP", false, Amber);
        // Partner / Bond (registered for COMBAT/Integration queries; no player multipliers)
        public static StatusEffect TwinBeam => new StatusEffect(PlayerUpgradeRun.TwinBeam, "TWIN BEAM", false, Cyan);
        public static StatusEffect ResonanceCapacitor => new StatusEffect(PlayerUpgradeRun.ResonanceCapacitor, "RESONANCE CAPACITOR", false, Cyan);
        public static StatusEffect TetherSiphon => new StatusEffect(PlayerUpgradeRun.TetherSiphon, "TETHER SIPHON", false, Cyan);
        // Build-defining (level values in PlayerUpgradeLevels; multipliers here are Lv 1)
        public static readonly Color Frost = new Color(0.55f, 0.85f, 1f);
        public static StatusEffect FrostRounds => new StatusEffect(PlayerUpgradeRun.FrostRounds, "FROST ROUNDS", false, Frost);
        public static StatusEffect VampiricEdge => new StatusEffect(PlayerUpgradeRun.VampiricEdge, "VAMPIRIC EDGE", false, new Color(1f, 0.25f, 0.3f));
        public static StatusEffect OverloadShield => new StatusEffect(PlayerUpgradeRun.OverloadShield, "OVERLOAD SHIELD", false, Gold);
        public static StatusEffect SoulMagnet => new StatusEffect(PlayerUpgradeRun.SoulMagnet, "SOUL MAGNET", false, Cyan);
        public static StatusEffect HeavyCaliber => new StatusEffect(PlayerUpgradeRun.HeavyCaliber, "HEAVY CALIBER", false, Amber, damage: 1.18f);

        // ---------- timed statuses raised by player systems ----------
        /// <summary>Brief move-speed surge granted on a kill while AdrenalineLoop is active.</summary>
        public static StatusEffect AdrenalineSurge => AdrenalineSurgeAt(1);
        /// <summary>The kill surge at an AdrenalineLoop level (2 / 3 / 4 s, stronger speed bonus).</summary>
        public static StatusEffect AdrenalineSurgeAt(int level)
        {
            level = Mathf.Clamp(level, 1, PlayerUpgradeRun.MaxLevel);
            return new StatusEffect("adrenaline_surge", "ADRENALINE", false, Amber,
                moveSpeed: PlayerUpgradeLevels.AdrenalineSpeed(level), duration: PlayerUpgradeLevels.AdrenalineDuration(level));
        }
        /// <summary>Bond Sync overdrive at Mid/High Bond.</summary>
        public static StatusEffect SyncOverdrive => new StatusEffect("sync_overdrive", "SYNC OVERDRIVE", false, Cyan, damage: 1.3f, fireRate: 1.3f, moveSpeed: 1.15f, duration: 6f);
        /// <summary>Bond Sync overdrive at Low Bond: the Operative fights alone, harder.</summary>
        public static StatusEffect ColdProtocol => new StatusEffect("cold_protocol", "COLD PROTOCOL", false, Amber, damage: 1.6f, fireRate: 1.3f, moveSpeed: 1.15f, duration: 6f);

        /// <summary>Bright gold of the Perfect Reload reward.</summary>
        public static readonly Color PerfectGold = new Color(1f, 0.86f, 0.22f);
        /// <summary>Perfect Reload reward: +30% damage for 3 s (re-triggering refreshes it).</summary>
        public static StatusEffect PerfectReload => new StatusEffect("perfect_reload", "PERFECT RELOAD", false, PerfectGold, damage: 1.30f, duration: 3.0f);

        /// <summary>All fifteen catalog upgrades, in catalog order (offense, mobility/defense, partner/Bond, builds).</summary>
        public static IReadOnlyList<StatusEffect> Catalog => new[]
        {
            RicochetRounds, PiercingRail, OverclockedCadence, VolatileImpact,
            PhaseDash, KineticPlating, AdrenalineLoop,
            TwinBeam, ResonanceCapacitor, TetherSiphon,
            FrostRounds, VampiricEdge, OverloadShield, SoulMagnet, HeavyCaliber,
        };

        /// <summary>Catalog upgrade by Id; false if the Id is not in the catalog.</summary>
        public static bool TryGet(string id, out StatusEffect effect)
        {
            foreach (StatusEffect e in Catalog) if (e.Id == id) { effect = e; return true; }
            effect = default;
            return false;
        }
    }
}
