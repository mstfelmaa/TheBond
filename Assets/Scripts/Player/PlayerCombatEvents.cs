using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>How a player hit was delivered; lets listeners avoid chain reactions (e.g. a blast kill does not blast again).</summary>
    public enum PlayerDamageSource { Bolt, Rail, DashWake, Blast, Melee }

    /// <summary>
    /// Player-side combat hub: every player damage source (bolts, Rail Piercer, Phase Dash wake, Volatile Impact
    /// blast) reports accepted hits here. Bond Sync charge and kill-triggered upgrades listen to it.
    /// Uses only Health's public API; it never decides targets.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerCombatEvents : MonoBehaviour
    {
        /// <summary>Raised for each accepted hit: target, damage, world point, source.</summary>
        public event Action<Health, float, Vector3, PlayerDamageSource> HitLanded;
        /// <summary>Raised when a player hit kills its target.</summary>
        public event Action<Health, Vector3, PlayerDamageSource> Killed;
        /// <summary>Raised when a primary bolt ricochets (world point).</summary>
        public event Action<Vector3> Ricocheted;

        public int HitCount { get; private set; }
        public int KillCount { get; private set; }

        /// <summary>
        /// Applies damage through Health.TryDamage and reports the result. Returns true when the hit was accepted.
        /// </summary>
        public bool Deal(Health target, float damage, DamageDomain domain, Vector3 point, PlayerDamageSource source)
        {
            if (target == null) return false;
            bool wasAlive = !target.IsDead;
            if (!target.TryDamage(damage, domain)) return false;
            ReportHit(target, damage, point, source, wasAlive && target.IsDead);
            return true;
        }

        /// <summary>Reports a hit that was already applied (killed = this hit killed the target).</summary>
        public void ReportHit(Health target, float damage, Vector3 point, PlayerDamageSource source, bool killed)
        {
            HitCount++;
            HitLanded?.Invoke(target, damage, point, source);
            if (!killed) return;
            KillCount++;
            Killed?.Invoke(target, point, source);
        }

        public void ReportRicochet(Vector3 point) => Ricocheted?.Invoke(point);

        /// <summary>The hub on a shooter's root, or null.</summary>
        public static PlayerCombatEvents For(Transform shooter)
        {
            if (shooter == null) return null;
            PlayerCombatEvents hub = shooter.GetComponentInParent<PlayerCombatEvents>();
            if (hub == null) hub = shooter.root.GetComponentInChildren<PlayerCombatEvents>();
            return hub;
        }
    }
}
