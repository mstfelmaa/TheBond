using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>
    /// Left-click (hold) fires physical projectiles along PlayerAim's direction.
    /// </summary>
    public class PlayerShooter : MonoBehaviour
    {
        [SerializeField] private PlayerProjectile projectilePrefab;
        [SerializeField] private Transform muzzle;
        [SerializeField] private PlayerAim aim;
        [SerializeField] private Health health;
        [Tooltip("Optional; multiplies damage and fire rate. Leave empty to use one on this object.")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;
        [SerializeField, Min(0f)] private float damage = 25f;
        [SerializeField, Min(0.01f)] private float fireInterval = 0.2f;
        [Tooltip("Aim points closer to the muzzle than this use the body's aim direction instead of converging.")]
        [SerializeField, Min(0f)] private float minConvergeDistance = 1f;
        [SerializeField] private InputAction fireAction = new InputAction("Fire", InputActionType.Button, "<Mouse>/leftButton");

        private float nextFireTime;

        public DamageDomain Domain => domain;
        public Transform Muzzle => muzzle;
        public float Damage => damage;
        public float FireInterval => fireInterval;
        /// <summary>Damage per shot after PlayerStats.DamageMultiplier.</summary>
        public float EffectiveDamage => damage * (stats != null ? stats.DamageMultiplier : 1f);
        /// <summary>Seconds between shots after PlayerStats.FireRateMultiplier (higher rate = shorter interval).</summary>
        public float EffectiveFireInterval => fireInterval / (stats != null ? stats.FireRateMultiplier : 1f);
        /// <summary>Extra targets each bolt passes through (PiercingRail adds 1).</summary>
        public int BoltPierce => stats != null && stats.HasStatus(PlayerUpgradeRun.PiercingRail) ? 1 : 0;
        /// <summary>Wall/cover bounces per bolt (RicochetRounds adds 1).</summary>
        public int BoltBounces => stats != null && stats.HasStatus(PlayerUpgradeRun.RicochetRounds) ? 1 : 0;

        /// <summary>Raised with the spawned projectile after each shot.</summary>
        public event Action<PlayerProjectile> Fired;

        private void Awake()
        {
            if (aim == null) aim = GetComponent<PlayerAim>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (fireAction.bindings.Count == 0) fireAction.AddBinding("<Mouse>/leftButton");
        }

        private void OnEnable() => fireAction.Enable();
        private void OnDisable() => fireAction.Disable();

        private void Update()
        {
            if (fireAction.IsPressed()) TryFire();
        }

        /// <summary>Fires one shot if alive and off cooldown. Returns the projectile, or null.</summary>
        public PlayerProjectile TryFire()
        {
            if (projectilePrefab == null || (health != null && health.IsDead) || Time.time < nextFireTime) return null;
            nextFireTime = Time.time + EffectiveFireInterval;

            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            Vector3 dir = aim != null ? aim.AimDirection : transform.forward;
            if (aim != null)
            {
                // The muzzle sits off-centre (right hand), so aim from the muzzle at the aim point
                // instead of firing parallel to the body's aim line. Fall back for very close points.
                Vector3 toPoint = aim.AimPoint - origin;
                toPoint.y = 0f;
                if (toPoint.sqrMagnitude >= minConvergeDistance * minConvergeDistance) dir = toPoint.normalized;
            }
            PlayerProjectile shot = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(dir, Vector3.up));
            shot.Launch(transform, dir, domain, EffectiveDamage, BoltPierce, BoltBounces);
            Fired?.Invoke(shot);
            return shot;
        }
    }
}
