using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>How a player hit was delivered; lets listeners avoid chain reactions (e.g. a blast kill does not blast again).</summary>
    public enum PlayerDamageSource { Bolt, Rail, DashWake, Blast, Melee, BondCombo, Concussion }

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

        /// <summary>Bonus shock damage dealt by a Bond Combo.</summary>
        public const float BondComboDamage = 45f;

        /// <summary>The most recently enabled hub (the live player), or null. Used by the static Bond Combo hook.</summary>
        public static PlayerCombatEvents Active { get; private set; }

        /// <summary>Raised for each Bond Combo burst (target, world point), whether or not the bonus damage was accepted.</summary>
        public static event Action<Health, Vector3> BondComboTriggered;
        public static int BondComboCount { get; private set; }

        private static Func<Health, float> meleeBonusMultiplier;

        [SerializeField] private Material comboMaterial;
        [SerializeField] private Color comboCyan = new Color(0.8f, 4.6f, 5.8f, 1f);
        [SerializeField] private Color comboAmber = new Color(6f, 3.4f, 0.8f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            BondComboTriggered = null;
            BondComboCount = 0;
            meleeBonusMultiplier = null;
        }

        private void OnEnable() => Active = this;

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        /// <summary>
        /// Integration/Combat hook: an extra Melee Blade damage multiplier per target (e.g. 2.5 for a staggered boss,
        /// 1 otherwise). Pass null to clear. Non-positive or invalid results count as 1.
        /// </summary>
        public static void SetMeleeBonusMultiplier(Func<Health, float> multiplier) => meleeBonusMultiplier = multiplier;

        /// <summary>The Melee bonus multiplier for a target (1 when no hook is set).</summary>
        public static float MeleeBonusFor(Health target)
        {
            if (meleeBonusMultiplier == null || target == null) return 1f;
            float m = meleeBonusMultiplier(target);
            return m > 0f && !float.IsInfinity(m) ? m : 1f;
        }

        /// <summary>
        /// Integration/Combat hook for when the Partner and the Operative strike the same enemy: deals
        /// <see cref="BondComboDamage"/> bonus shock damage to the target in any domain, with a cyan-amber burst and a
        /// combo chime (PlayerAudio). Reported through the live player's hub as <see cref="PlayerDamageSource.BondCombo"/>.
        /// Returns true when the bonus damage was accepted. Dead or missing targets do nothing.
        /// </summary>
        public static bool TriggerBondCombo(Health target, Vector3 hitPos)
        {
            if (target == null || target.IsDead) return false;
            PlayerCombatEvents hub = Active;
            bool accepted = hub != null
                ? hub.DealAnyDomain(target, BondComboDamage, hitPos, PlayerDamageSource.BondCombo)
                : target.TryDamageAnyDomain(BondComboDamage);
            BondComboCount++;
            Material mat = hub != null ? hub.comboMaterial : null;
            Color cyan = hub != null ? hub.comboCyan : new Color(0.8f, 4.6f, 5.8f, 1f);
            Color amber = hub != null ? hub.comboAmber : new Color(6f, 3.4f, 0.8f, 1f);
            Vector3 ground = new Vector3(hitPos.x, target.transform.position.y, hitPos.z);
            PlayerVfx.Ring("VFX_BondComboCyan", mat, cyan, ground, 1.6f, 0.14f, 0.3f);
            PlayerVfx.Ring("VFX_BondComboAmber", mat, amber, ground, 1.05f, 0.09f, 0.24f);
            PlayerVfx.Sparks(mat, amber, hitPos, Vector3.up, 10, 0.55f, 0.22f);
            BondComboTriggered?.Invoke(target, hitPos);
            return accepted;
        }

        /// <summary>
        /// Applies damage through Health.TryDamage and reports the result. Returns true when the hit was accepted.
        /// </summary>
        public bool Deal(Health target, float damage, DamageDomain domain, Vector3 point, PlayerDamageSource source)
        {
            if (target == null) return false;
            damage *= OutgoingMultiplierFor(target, source);
            bool wasAlive = !target.IsDead;
            if (!target.TryDamage(damage, domain)) return false;
            ReportHit(target, damage, point, source, wasAlive && target.IsDead);
            return true;
        }

        /// <summary>
        /// Like <see cref="Deal"/>, but through Health.TryDamageAnyDomain (Soul Overcharge, Bond Combo): hits a target of
        /// either domain.
        /// </summary>
        public bool DealAnyDomain(Health target, float damage, Vector3 point, PlayerDamageSource source)
        {
            if (target == null) return false;
            damage *= OutgoingMultiplierFor(target, source);
            bool wasAlive = !target.IsDead;
            if (!target.TryDamageAnyDomain(damage)) return false;
            ReportHit(target, damage, point, source, wasAlive && target.IsDead);
            return true;
        }

        /// <summary>
        /// Optional per-target damage multiplier applied by <see cref="Deal"/> / <see cref="DealAnyDomain"/> before the
        /// hit (e.g. Frost Rounds Lv 3 against chilled targets). Non-positive or invalid results count as 1.
        /// </summary>
        public Func<Health, PlayerDamageSource, float> OutgoingDamageMultiplier { get; set; }

        private float OutgoingMultiplierFor(Health target, PlayerDamageSource source)
        {
            if (OutgoingDamageMultiplier == null) return 1f;
            float m = OutgoingDamageMultiplier(target, source);
            return m > 0f && !float.IsInfinity(m) ? m : 1f;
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
