using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>Result of one Melee Blade slash.</summary>
    public readonly struct MeleeSlash
    {
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly int TargetsHit;
        /// <summary>Largest PlayerCombatEvents melee bonus among the accepted hits (1 = none).</summary>
        public readonly float MaxBonusMultiplier;
        /// <summary>True when a hit landed with a stagger bonus above <see cref="PlayerShooter.StaggerFlareThreshold"/>.</summary>
        public bool IsStaggerStrike => MaxBonusMultiplier > PlayerShooter.StaggerFlareThreshold;

        public MeleeSlash(Vector3 origin, Vector3 direction, int targetsHit) : this(origin, direction, targetsHit, 1f) { }

        public MeleeSlash(Vector3 origin, Vector3 direction, int targetsHit, float maxBonusMultiplier)
        {
            Origin = origin; Direction = direction; TargetsHit = targetsHit; MaxBonusMultiplier = maxBonusMultiplier;
        }
    }

    /// <summary>
    /// Left-click (hold) attacks with the current primary weapon, along PlayerAim's direction:
    /// Handgun = one physical bolt; Shotgun = a flat cone of physical pellets (bolts);
    /// Melee Blade = a forward slash arc that hits every same-domain Health in reach, with a short lunge.
    /// <see cref="Fired"/> is raised once per gun shot (with the centre pellet for the Shotgun), so recoil, muzzle
    /// flash, audio and the Animator react once; <see cref="LastVolley"/> holds every pellet. The Melee Blade raises
    /// <see cref="Slashed"/> instead. PlayerWeaponLoadout sets the weapon.
    /// </summary>
    public class PlayerShooter : MonoBehaviour
    {
        [SerializeField] private PlayerProjectile projectilePrefab;
        [SerializeField] private Transform muzzle;
        [SerializeField] private PlayerAim aim;
        [SerializeField] private Health health;
        [Tooltip("Optional; multiplies damage and fire rate. Leave empty to use one on this object.")]
        [SerializeField] private PlayerStats stats;
        [Tooltip("Optional; blade hits are reported here (Bond Sync, kill upgrades). Leave empty to use one on this object.")]
        [SerializeField] private PlayerCombatEvents combat;
        [Tooltip("Optional; used for the blade lunge. Leave empty to use one on this object.")]
        [SerializeField] private PlayerMotor motor;
        [Tooltip("Optional; Soul Energy spent per attack. Leave empty to use one on this object (none = free attacks).")]
        [SerializeField] private PlayerEnergyAmmo energy;
        [Tooltip("Optional; Soul Overcharge makes attacks hit both domains. Leave empty to use one on this object.")]
        [SerializeField] private PlayerSoulLink soulLink;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;
        [SerializeField] private WeaponId weapon = WeaponId.Handgun;

        [Header("Handgun")]
        [SerializeField, Min(0f)] private float damage = 18f;
        [SerializeField, Min(0.01f)] private float fireInterval = 0.2f;
        [Tooltip("Aim points closer to the muzzle than this use the body's aim direction instead of converging.")]
        [SerializeField, Min(0f)] private float minConvergeDistance = 1f;

        [Header("Shotgun")]
        [SerializeField, Min(1)] private int pelletCount = 5;
        [Tooltip("Total horizontal cone, edge to edge (degrees).")]
        [SerializeField, Range(0f, 90f)] private float spreadDegrees = 40f;
        [SerializeField, Min(0f)] private float pelletDamage = 10f;
        [Tooltip("Max pellet travel (m): a close-quarters punch, never a sniper.")]
        [SerializeField, Min(0.5f)] private float shotgunRange = 8f;
        [SerializeField, Min(0.01f)] private float shotgunInterval = 0.62f;

        [Header("Melee Blade")]
        [SerializeField, Min(0.1f)] private float bladeReach = 2.9f;
        [SerializeField, Range(1f, 360f)] private float bladeArcDegrees = 110f;
        [SerializeField, Min(0f)] private float bladeDamage = 36f;
        [SerializeField, Min(0.01f)] private float bladeInterval = 0.34f;
        [Tooltip("Height of the slash above the feet (metres).")]
        [SerializeField, Min(0f)] private float bladeHeight = 1.1f;
        [SerializeField, Min(0f)] private float lungeDistance = 0.35f;
        [SerializeField, Min(0.01f)] private float lungeDuration = 0.08f;
        [Tooltip("Optional base material for the slash arc (HDR unlit).")]
        [SerializeField] private Material slashMaterial;
        [SerializeField] private Color slashColor = new Color(0.9f, 4.8f, 6f, 1f);
        [SerializeField] private Color slashCoreColor = new Color(4.2f, 4.4f, 4.6f, 1f);
        [Tooltip("Golden-white flare for blade hits on staggered targets (melee bonus > 1.5x).")]
        [SerializeField] private Color staggerFlareColor = new Color(7f, 5.6f, 2.2f, 1f);
        [SerializeField] private Color staggerFlareCoreColor = new Color(7.5f, 7.2f, 6.4f, 1f);

        [Header("Damage falloff (path distance from the muzzle)")]
        [Tooltip("Handgun bolts deal full damage up to this distance (m).")]
        [SerializeField, Min(0f)] private float handgunFullDamageRange = 10f;
        [Tooltip("Handgun bolts reach their minimum damage at this distance (m) and stay there beyond it.")]
        [SerializeField, Min(0f)] private float handgunMinDamageRange = 22f;
        [SerializeField, Range(0f, 1f)] private float handgunMinDamageMultiplier = 0.6f;
        [Tooltip("Shotgun pellets deal full damage up to this distance (m); the minimum is reached at the Shotgun range.")]
        [SerializeField, Min(0f)] private float shotgunFullDamageRange = 4f;
        [SerializeField, Range(0f, 1f)] private float shotgunMinDamageMultiplier = 0.4f;

        [Header("Pistol muzzle sparks")]
        [SerializeField] private Color pistolSparkColor = new Color(7.5f, 5.8f, 2.6f, 1f);
        [SerializeField, Range(0, 16)] private int pistolSparkCount = 5;

        [Header("Shotgun muzzle sparks")]
        [SerializeField] private Color shotgunSparkColor = new Color(6.5f, 3.8f, 1.1f, 1f);
        [SerializeField, Range(0, 24)] private int shotgunSparkCount = 9;

        [SerializeField] private InputAction fireAction = new InputAction("Fire", InputActionType.Button, "<Mouse>/leftButton");

        private readonly List<PlayerProjectile> lastVolley = new List<PlayerProjectile>();
        private readonly Collider[] overlap = new Collider[64];
        private readonly HashSet<Health> struck = new HashSet<Health>();
        private readonly List<KeyValuePair<Health, Vector3>> slashTargets = new List<KeyValuePair<Health, Vector3>>();
        private float nextFireTime;

        public DamageDomain Domain => domain;
        public Transform Muzzle => muzzle;
        public WeaponId CurrentWeapon => weapon;
        /// <summary>Handgun bolt damage (base).</summary>
        public float Damage => damage;
        /// <summary>Handgun interval (base).</summary>
        public float FireInterval => fireInterval;
        public int PelletCount => pelletCount;
        public float SpreadDegrees => spreadDegrees;
        public float PelletDamage => pelletDamage;
        /// <summary>Max travel of a Shotgun pellet (m).</summary>
        public float ShotgunRange => shotgunRange;
        public float HandgunFullDamageRange => handgunFullDamageRange;
        public float HandgunMinDamageRange => handgunMinDamageRange;
        public float HandgunMinDamageMultiplier => handgunMinDamageMultiplier;
        public float ShotgunFullDamageRange => shotgunFullDamageRange;
        public float ShotgunMinDamageMultiplier => shotgunMinDamageMultiplier;
        public float BladeReach => bladeReach;
        public float BladeArcDegrees => bladeArcDegrees;
        public float BladeDamage => bladeDamage;
        /// <summary>Damage per Handgun shot after PlayerStats.DamageMultiplier and the Handgun's weapon level.</summary>
        public float EffectiveDamage => damage * DamageMultiplier * RunEconomy.GetWeaponPowerMultiplier(WeaponId.Handgun);
        /// <summary>Damage per Shotgun pellet after PlayerStats.DamageMultiplier and the Shotgun's weapon level.</summary>
        public float EffectivePelletDamage => pelletDamage * DamageMultiplier * RunEconomy.GetWeaponPowerMultiplier(WeaponId.Shotgun);
        /// <summary>Melee Blade slash damage after PlayerStats.DamageMultiplier and the blade's weapon level.</summary>
        public float EffectiveBladeDamage => bladeDamage * DamageMultiplier * RunEconomy.GetWeaponPowerMultiplier(WeaponId.MeleeBlade);
        /// <summary>Base seconds between attacks for a weapon.</summary>
        public float BaseInterval(WeaponId w) => w == WeaponId.Shotgun ? shotgunInterval : w == WeaponId.MeleeBlade ? bladeInterval : fireInterval;
        /// <summary>Seconds between attacks of the current weapon after PlayerStats.FireRateMultiplier (higher rate = shorter).</summary>
        public float EffectiveFireInterval => BaseInterval(weapon) / (stats != null ? stats.FireRateMultiplier : 1f);
        /// <summary>Extra targets each bolt or pellet passes through (PiercingRail: 1 / 2 / 3 by level).</summary>
        public int BoltPierce => stats != null ? PlayerUpgradeLevels.PierceCount(stats.LevelOf(PlayerUpgradeRun.PiercingRail)) : 0;
        /// <summary>Wall/cover bounces per bolt or pellet (RicochetRounds: 1 / 2 / 3 by level).</summary>
        public int BoltBounces => stats != null ? PlayerUpgradeLevels.RicochetBounces(stats.LevelOf(PlayerUpgradeRun.RicochetRounds)) : 0;
        /// <summary>Every projectile from the last gun shot (5 pellets for the Shotgun, 1 bolt for the Handgun).</summary>
        public IReadOnlyList<PlayerProjectile> LastVolley => lastVolley;
        public int SlashCount { get; private set; }
        /// <summary>Melee bonus above which a blade hit counts as a stagger strike (golden-white flare + crunch).</summary>
        public const float StaggerFlareThreshold = 1.5f;
        public int StaggerFlareCount { get; private set; }
        public int ShotgunSparkCount { get; private set; }
        public int PistolSparkCount { get; private set; }
        /// <summary>True while Soul Overcharge makes attacks hit Physical and Digital enemies.</summary>
        public bool IsSoulCharged => soulLink != null && soulLink.IsSoulOvercharged;
        public PlayerEnergyAmmo Energy => energy;

        private float DamageMultiplier => stats != null ? stats.DamageMultiplier : 1f;

        /// <summary>Raised once per gun shot with the spawned (centre) projectile.</summary>
        public event Action<PlayerProjectile> Fired;
        /// <summary>Raised after each Melee Blade slash.</summary>
        public event Action<MeleeSlash> Slashed;
        /// <summary>Raised (before Slashed) when a slash lands on a staggered target (melee bonus &gt; 1.5x).</summary>
        public event Action<MeleeSlash> StaggerStruck;
        /// <summary>Raised when the primary weapon changes.</summary>
        public event Action<WeaponId> WeaponSet;

        private void Awake()
        {
            if (aim == null) aim = GetComponent<PlayerAim>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (combat == null) combat = GetComponent<PlayerCombatEvents>();
            if (motor == null) motor = GetComponent<PlayerMotor>();
            if (energy == null) energy = GetComponent<PlayerEnergyAmmo>();
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (fireAction.bindings.Count == 0) fireAction.AddBinding("<Mouse>/leftButton");
        }

        private void OnEnable() => fireAction.Enable();
        private void OnDisable() => fireAction.Disable();

        private void Update()
        {
            if (fireAction.IsPressed()) TryAttack();
        }

        /// <summary>Switches the primary weapon. The attack cooldown carries over, so switching never skips it.</summary>
        public void SetWeapon(WeaponId newWeapon)
        {
            if (weapon == newWeapon) return;
            weapon = newWeapon;
            WeaponSet?.Invoke(weapon);
        }

        /// <summary>Attacks with the current weapon if alive and off cooldown. Returns true if it attacked.</summary>
        public bool TryAttack()
        {
            if (weapon == WeaponId.MeleeBlade) return TrySlash();
            return TryFire() != null;
        }

        /// <summary>
        /// Fires the current gun (Handgun bolt or Shotgun spread) if alive and off cooldown. Returns the (centre)
        /// projectile, or null. With the Melee Blade equipped this slashes instead and returns null.
        /// </summary>
        public PlayerProjectile TryFire()
        {
            if (weapon == WeaponId.MeleeBlade) { TrySlash(); return null; }
            if (projectilePrefab == null || !Ready()) return null;
            if (energy != null && !energy.TryConsume(weapon)) return null;
            nextFireTime = Time.time + EffectiveFireInterval;
            lastVolley.Clear();

            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up;
            Vector3 dir = AimDirectionFrom(origin);
            PlayerProjectile centre;
            if (weapon == WeaponId.Shotgun)
            {
                int n = Mathf.Max(1, pelletCount);
                centre = null;
                for (int i = 0; i < n; i++)
                {
                    float angle = n == 1 ? 0f : Mathf.Lerp(-spreadDegrees * 0.5f, spreadDegrees * 0.5f, i / (float)(n - 1));
                    PlayerProjectile p = Spawn(origin, Quaternion.AngleAxis(angle, Vector3.up) * dir, EffectivePelletDamage);
                    p.SetMaxRange(shotgunRange);
                    p.SetFalloff(shotgunFullDamageRange, shotgunRange, shotgunMinDamageMultiplier);
                    if (i == n / 2) centre = p;
                }
            }
            else
            {
                centre = Spawn(origin, dir, EffectiveDamage);
                centre.SetFalloff(handgunFullDamageRange, handgunMinDamageRange, handgunMinDamageMultiplier);
            }

            if (weapon == WeaponId.Shotgun && shotgunSparkCount > 0)
            {
                PlayerVfx.Sparks(slashMaterial, shotgunSparkColor, origin, dir, shotgunSparkCount, 0.5f, 0.09f, "VFX_ShotgunMuzzleSparks");
                ShotgunSparkCount++;
            }
            else if (weapon == WeaponId.Handgun && pistolSparkCount > 0)
            {
                // Short, thin, tightly focused streaks: a crisp pistol muzzle spit.
                PlayerVfx.Sparks(slashMaterial, pistolSparkColor, origin, dir, pistolSparkCount, 0.34f, 0.06f, "VFX_PistolMuzzleSparks", 0.018f, 0.35f);
                PistolSparkCount++;
            }

            Fired?.Invoke(centre);
            return centre;
        }

        /// <summary>Slashes with the Melee Blade if it is equipped, alive and off cooldown. Returns true if it slashed.</summary>
        public bool TrySlash()
        {
            if (weapon != WeaponId.MeleeBlade || !Ready()) return false;
            if (energy != null && !energy.TryConsume(weapon)) return false;
            nextFireTime = Time.time + EffectiveFireInterval;

            Vector3 forward = aim != null ? aim.AimDirection : transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 origin = transform.position + Vector3.up * bladeHeight;

            int hitCount = SlashTargets(origin, forward, out float maxBonus);
            if (motor != null) motor.Lunge(forward, lungeDistance, lungeDuration);

            bool soul = IsSoulCharged;
            Color outer = soul ? soulLink.OverchargeColor : slashColor;
            Color core = soul ? soulLink.OverchargeGold : slashCoreColor;
            PlayerVfx.Arc(soul ? "VFX_BladeSlashSoul" : "VFX_BladeSlash", slashMaterial, outer, origin, forward, bladeReach * 0.92f, bladeArcDegrees, soul ? 0.28f : 0.22f, 0.16f);
            PlayerVfx.Arc(soul ? "VFX_BladeSlashSoulCore" : "VFX_BladeSlashCore", slashMaterial, core, origin, forward, bladeReach * 0.78f, bladeArcDegrees * 0.86f, 0.07f, 0.12f);

            var slash = new MeleeSlash(origin, forward, hitCount, maxBonus);
            if (slash.IsStaggerStrike)
            {
                StaggerFlareCount++;
                PlayerVfx.Arc("VFX_StaggerSlashFlare", slashMaterial, staggerFlareColor, origin, forward, bladeReach, bladeArcDegrees * 1.08f, 0.42f, 0.22f);
                PlayerVfx.Arc("VFX_StaggerSlashFlareCore", slashMaterial, staggerFlareCoreColor, origin, forward, bladeReach * 0.85f, bladeArcDegrees * 0.9f, 0.16f, 0.18f);
                foreach (Vector3 p in staggerPoints)
                {
                    PlayerVfx.Ring("VFX_StaggerImpact", slashMaterial, staggerFlareColor, new Vector3(p.x, transform.position.y, p.z), 1.1f, 0.12f, 0.2f);
                    PlayerVfx.Sparks(slashMaterial, staggerFlareCoreColor, p, p - origin, 12, 0.7f, 0.2f, "VFX_StaggerSparks");
                }
                StaggerStruck?.Invoke(slash);
            }
            SlashCount++;
            Slashed?.Invoke(slash);
            return true;
        }

        private bool Ready() => !(health != null && health.IsDead) && Time.time >= nextFireTime;

        private Vector3 AimDirectionFrom(Vector3 origin)
        {
            Vector3 dir = aim != null ? aim.AimDirection : transform.forward;
            if (aim != null)
            {
                // The muzzle sits off-centre (right hand), so aim from the muzzle at the aim point
                // instead of firing parallel to the body's aim line. Fall back for very close points.
                Vector3 toPoint = aim.AimPoint - origin;
                toPoint.y = 0f;
                if (toPoint.sqrMagnitude >= minConvergeDistance * minConvergeDistance) dir = toPoint.normalized;
            }
            return dir;
        }

        private PlayerProjectile Spawn(Vector3 origin, Vector3 dir, float shotDamage)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
            PlayerProjectile shot = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(dir, Vector3.up));
            shot.Launch(transform, dir, domain, shotDamage, BoltPierce, BoltBounces);
            if (IsSoulCharged) shot.MakeSoulCharged(soulLink.OverchargeColor, soulLink.OverchargeGold);
            lastVolley.Add(shot);
            return shot;
        }

        // Collects every living same-domain Health whose collider reaches into the arc, then deals damage
        // (a kill can set off Volatile Impact, which must not change the list mid-loop).
        private readonly List<Vector3> staggerPoints = new List<Vector3>();

        private int SlashTargets(Vector3 origin, Vector3 forward, out float maxBonus)
        {
            maxBonus = 1f;
            staggerPoints.Clear();
            struck.Clear();
            slashTargets.Clear();
            Transform ownerRoot = transform.root;
            float half = bladeArcDegrees * 0.5f;
            bool anyDomain = IsSoulCharged;
            int count = Physics.OverlapSphereNonAlloc(origin, bladeReach + 0.5f, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlap[i];
                if (col == null || col.transform.root == ownerRoot) continue;
                Health h = col.GetComponentInParent<Health>();
                if (h == null || h.IsDead || (!anyDomain && h.Domain != domain) || struck.Contains(h)) continue;

                Vector3 closest = ClosestPoint(col, origin);
                Vector3 to = closest - origin; to.y = 0f;
                float dist = to.magnitude;
                if (dist > bladeReach) continue;
                if (dist > 0.05f && Vector3.Angle(forward, to) > half) continue;
                struck.Add(h);
                slashTargets.Add(new KeyValuePair<Health, Vector3>(h, closest));
            }

            int hits = 0;
            foreach (var t in slashTargets)
            {
                float bonus = PlayerCombatEvents.MeleeBonusFor(t.Key);
                float dmg = EffectiveBladeDamage * bonus;
                bool accepted;
                if (anyDomain)
                    accepted = combat != null
                        ? combat.DealAnyDomain(t.Key, dmg, t.Value, PlayerDamageSource.Melee)
                        : t.Key.TryDamageAnyDomain(dmg);
                else
                    accepted = combat != null
                        ? combat.Deal(t.Key, dmg, domain, t.Value, PlayerDamageSource.Melee)
                        : t.Key.TryDamage(dmg, domain);
                if (!accepted) continue;
                hits++;
                if (bonus > maxBonus) maxBonus = bonus;
                if (bonus > StaggerFlareThreshold) staggerPoints.Add(t.Value);
            }
            return hits;
        }

        private static Vector3 ClosestPoint(Collider col, Vector3 point)
        {
            bool supported = col is BoxCollider || col is SphereCollider || col is CapsuleCollider
                             || (col is MeshCollider mc && mc.convex);
            return supported ? col.ClosestPoint(point) : col.bounds.ClosestPoint(point);
        }
    }
}
