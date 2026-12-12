using System;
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

        public StatusEffect(string id, string label, bool isDebuff, Color accent,
            float damage = 1f, float fireRate = 1f, float moveSpeed = 1f, float dashCooldown = 1f, float duration = 0f)
        {
            Id = id; Label = label; IsDebuff = isDebuff; AccentColor = accent;
            Damage = damage; FireRate = fireRate; MoveSpeed = moveSpeed; DashCooldown = dashCooldown; Duration = duration;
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
    }
}
