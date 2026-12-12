using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>Result of one Rail Piercer shot.</summary>
    public readonly struct RailShot
    {
        public readonly Vector3 Origin;
        public readonly Vector3 End;
        public readonly Vector3 Direction;
        public readonly int TargetsHit;

        public RailShot(Vector3 origin, Vector3 end, Vector3 direction, int targetsHit)
        {
            Origin = origin; End = end; Direction = direction; TargetsHit = targetsHit;
        }
    }

    /// <summary>
    /// Right-click "Overcharged Rail Piercer": a cooldown-based instant rail that pierces every same-domain
    /// (Physical) target along its line, up to maxTargets, passes through other-domain actors and stops on any
    /// other solid collider. Heavy recoil and an amber-white beam; camera shake and audio listen to Fired.
    /// </summary>
    public class PlayerAltFire : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform muzzle;
        [SerializeField] private PlayerAim aim;
        [SerializeField] private Health health;
        [Tooltip("Optional; DamageMultiplier applies to the rail too.")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private PlayerGunRecoil recoil;

        [Header("Rail")]
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;
        [SerializeField, Min(0f)] private float damage = 60f;
        [SerializeField, Min(0.05f)] private float cooldown = 1.6f;
        [SerializeField, Min(1f)] private float range = 30f;
        [SerializeField, Min(0.01f)] private float radius = 0.3f;
        [SerializeField, Min(1)] private int maxTargets = 6;
        [SerializeField, Min(0f)] private float minConvergeDistance = 1f;

        [Header("Feel")]
        [SerializeField, Min(0f)] private float recoilKick = 0.16f;
        [SerializeField, Min(0f)] private float beamLife = 0.22f;
        [SerializeField] private Material beamMaterial;
        [SerializeField] private Color beamColor = new Color(9f, 4.2f, 1.1f, 1f);
        [SerializeField] private Color coreColor = new Color(12f, 11f, 9f, 1f);

        [SerializeField] private InputAction altFireAction = new InputAction("AltFire", InputActionType.Button, "<Mouse>/rightButton");

        private readonly RaycastHit[] hits = new RaycastHit[32];
        private readonly HashSet<Health> struck = new HashSet<Health>();
        private PlayerCombatEvents combat;
        private float cooldownRemaining;

        public DamageDomain Domain => domain;
        public float Damage => damage;
        public float EffectiveDamage => damage * (stats != null ? stats.DamageMultiplier : 1f);
        public float Cooldown => cooldown;
        public float CooldownRemaining => cooldownRemaining;
        /// <summary>HUD: remaining cooldown fraction, 1 right after firing, 0 when ready.</summary>
        public float AltFireCooldownNormalized => Mathf.Clamp01(cooldownRemaining / cooldown);
        public bool IsReady => cooldownRemaining <= 0f && (health == null || !health.IsDead);
        public int ShotCount { get; private set; }
        public RailShot LastShot { get; private set; }

        /// <summary>Raised after each rail shot.</summary>
        public event Action<RailShot> Fired;

        private void Awake()
        {
            if (aim == null) aim = GetComponent<PlayerAim>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (recoil == null) recoil = GetComponent<PlayerGunRecoil>();
            if (muzzle == null)
            {
                PlayerShooter shooter = GetComponent<PlayerShooter>();
                if (shooter != null) muzzle = shooter.Muzzle;
            }
            combat = GetComponent<PlayerCombatEvents>();
            if (altFireAction.bindings.Count == 0) altFireAction.AddBinding("<Mouse>/rightButton");
        }

        private void OnEnable() => altFireAction.Enable();
        private void OnDisable() => altFireAction.Disable();

        private void Update()
        {
            if (cooldownRemaining > 0f) cooldownRemaining = Mathf.Max(0f, cooldownRemaining - Time.deltaTime);
            if (altFireAction.WasPressedThisFrame()) TryFire();
        }

        /// <summary>Fires the rail if alive and off cooldown. Returns true when it fired.</summary>
        public bool TryFire()
        {
            if (!IsReady) return false;
            cooldownRemaining = cooldown;

            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            Vector3 dir = aim != null ? aim.AimDirection : transform.forward;
            if (aim != null)
            {
                Vector3 toPoint = aim.AimPoint - origin;
                toPoint.y = 0f;
                if (toPoint.sqrMagnitude >= minConvergeDistance * minConvergeDistance) dir = toPoint.normalized;
            }
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;

            if (combat == null) combat = GetComponent<PlayerCombatEvents>();
            float dmg = EffectiveDamage;
            float endDistance = range;
            int targets = 0;
            struck.Clear();
            Transform ownerRoot = transform.root;

            int count = Physics.SphereCastNonAlloc(origin, radius, dir, hits, range, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, 0, count, HitDistanceComparer.Instance);
            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.root == ownerRoot) continue;
                Health target = col.GetComponentInParent<Health>();
                if (target != null)
                {
                    if (target.Domain != domain || !struck.Add(target)) continue; // other domain: pass through
                    Vector3 p = hits[i].distance > 0f ? hits[i].point : origin;
                    bool accepted = combat != null
                        ? combat.Deal(target, dmg, domain, p, PlayerDamageSource.Rail)
                        : target.TryDamage(dmg, domain);
                    if (accepted) targets++;
                    if (struck.Count >= maxTargets) { endDistance = hits[i].distance; break; }
                    continue;
                }
                endDistance = hits[i].distance; // wall / cover stops the rail
                break;
            }

            Vector3 end = origin + dir * endDistance;
            LastShot = new RailShot(origin, end, dir, targets);
            ShotCount++;

            if (recoil != null) recoil.AddKick(recoilKick, recoilKick * 1.3f);
            if (beamLife > 0f)
            {
                PlayerVfx.Line("VFX_RailBeam", beamMaterial, beamColor, new[] { origin, end }, 0.34f, beamLife);
                PlayerVfx.Line("VFX_RailCore", beamMaterial, coreColor, new[] { origin, end }, 0.11f, beamLife * 0.8f);
                if (endDistance < range) PlayerVfx.Sparks(beamMaterial, beamColor, end, -dir, 9, 0.5f, 0.22f);
            }
            Fired?.Invoke(LastShot);
            return true;
        }

        private sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
