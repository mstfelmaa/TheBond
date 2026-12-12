using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Behaviour for catalog upgrades that are more than multipliers, read from PlayerStats.HasStatus:
    /// VolatileImpact (a Physical kill sets off a small kinetic blast), AdrenalineLoop (a kill grants a brief
    /// move-speed surge) and PhaseDash (the dash leaves a kinetic wake that damages Physical enemies along its path).
    /// Blast and wake hits go through PlayerCombatEvents; a blast kill never sets off another blast.
    /// </summary>
    public class PlayerUpgradeEffects : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private PlayerCombatEvents combat;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;

        [Header("Volatile Impact")]
        [SerializeField, Min(0.1f)] private float blastRadius = 2.6f;
        [SerializeField, Min(0f)] private float blastDamage = 30f;
        [SerializeField] private Color blastColor = new Color(7f, 3f, 0.8f, 1f);

        [Header("Phase Dash wake")]
        [SerializeField, Min(0.1f)] private float wakeRadius = 1.3f;
        [SerializeField, Min(0f)] private float wakeDamage = 20f;
        [SerializeField] private Color wakeColor = new Color(0.9f, 4.5f, 6f, 1f);

        [SerializeField] private Material vfxMaterial;

        private readonly Collider[] overlap = new Collider[48];
        private readonly HashSet<Health> struck = new HashSet<Health>();

        public float BlastRadius => blastRadius;
        public float BlastDamage => blastDamage;
        public float WakeRadius => wakeRadius;
        public float WakeDamage => wakeDamage;
        public int BlastCount { get; private set; }
        public int WakeCount { get; private set; }

        public event Action<Vector3, int> BlastTriggered;
        public event Action<Vector3, Vector3, int> WakeTriggered;

        private void Awake()
        {
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (combat == null) combat = GetComponent<PlayerCombatEvents>();
            if (motor == null) motor = GetComponent<PlayerMotor>();
        }

        private void OnEnable()
        {
            if (combat != null) combat.Killed += HandleKill;
            if (motor != null) motor.DashEnded += HandleDashEnded;
        }

        private void OnDisable()
        {
            if (combat != null) combat.Killed -= HandleKill;
            if (motor != null) motor.DashEnded -= HandleDashEnded;
        }

        private bool Has(string id) => stats != null && stats.HasStatus(id);

        private void HandleKill(Health target, Vector3 point, PlayerDamageSource source)
        {
            if (Has(PlayerUpgradeRun.AdrenalineLoop)) stats.AddStatus(PlayerStatusPresets.AdrenalineSurge);
            if (source != PlayerDamageSource.Blast && target != null && target.Domain == DamageDomain.Physical
                && Has(PlayerUpgradeRun.VolatileImpact))
                Blast(point, target);
        }

        /// <summary>Kinetic blast at point: damages living same-domain actors in blastRadius (not the player, not exclude).</summary>
        public int Blast(Vector3 point, Health exclude = null)
        {
            Vector3 center = new Vector3(point.x, transform.position.y + 0.9f, point.z);
            int hitCount = DamageInVolume(Physics.OverlapSphereNonAlloc(center, blastRadius, overlap, ~0, QueryTriggerInteraction.Ignore),
                exclude, blastDamage, PlayerDamageSource.Blast, point);
            BlastCount++;
            PlayerVfx.Ring("VFX_VolatileBlast", vfxMaterial, blastColor, new Vector3(point.x, transform.position.y, point.z), blastRadius, 0.2f, 0.3f);
            BlastTriggered?.Invoke(point, hitCount);
            return hitCount;
        }

        private void HandleDashEnded(Vector3 start, Vector3 end)
        {
            if (!Has(PlayerUpgradeRun.PhaseDash)) return;
            Vector3 up = Vector3.up * 0.9f;
            int count = Physics.OverlapCapsuleNonAlloc(start + up, end + up, wakeRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
            int hitCount = DamageInVolume(count, null, wakeDamage, PlayerDamageSource.DashWake, end);
            WakeCount++;
            PlayerVfx.Line("VFX_PhaseWake", vfxMaterial, wakeColor, new[] { start + Vector3.up * 0.1f, end + Vector3.up * 0.1f }, wakeRadius * 0.6f, 0.3f);
            PlayerVfx.Ring("VFX_PhaseWakeRing", vfxMaterial, wakeColor, end, wakeRadius * 1.3f, 0.12f, 0.25f);
            WakeTriggered?.Invoke(start, end, hitCount);
        }

        // Collects targets first, then deals damage: a kill inside the loop can set off another blast (re-entrant).
        private int DamageInVolume(int count, Health exclude, float damage, PlayerDamageSource source, Vector3 fallbackPoint)
        {
            struck.Clear();
            if (exclude != null) struck.Add(exclude);
            Transform ownerRoot = transform.root;
            var targets = new List<KeyValuePair<Health, Vector3>>();
            for (int i = 0; i < count; i++)
            {
                Collider col = overlap[i];
                if (col == null || col.transform.root == ownerRoot) continue;
                Health h = col.GetComponentInParent<Health>();
                if (h == null || h.IsDead || h.Domain != domain || !struck.Add(h)) continue;
                targets.Add(new KeyValuePair<Health, Vector3>(h, col.bounds.center));
            }
            int hitCount = 0;
            foreach (var t in targets)
            {
                bool accepted = combat != null ? combat.Deal(t.Key, damage, domain, t.Value, source) : t.Key.TryDamage(damage, domain);
                if (accepted) hitCount++;
            }
            return hitCount;
        }
    }
}
