using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>The weapon-specific right-click skill.</summary>
    public enum AltSkill { RailPiercer, ConcussionBlast, WhirlwindSlash }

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

    /// <summary>Result of one Shotgun Concussion Blast.</summary>
    public readonly struct ConcussionBlast
    {
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly int TargetsHit;
        public readonly int KnockedBack;
        public readonly int StaggerImpulses;

        public ConcussionBlast(Vector3 origin, Vector3 direction, int targetsHit, int knockedBack, int staggerImpulses)
        {
            Origin = origin; Direction = direction; TargetsHit = targetsHit; KnockedBack = knockedBack; StaggerImpulses = staggerImpulses;
        }
    }

    /// <summary>Result of one Melee Blade Whirlwind Plasma Slash.</summary>
    public readonly struct WhirlwindSlash
    {
        public readonly Vector3 Origin;
        public readonly float Radius;
        public readonly int TargetsHit;
        /// <summary>Largest PlayerCombatEvents melee bonus among the accepted hits (1 = none).</summary>
        public readonly float MaxBonusMultiplier;
        public readonly bool SoulCharged;

        public WhirlwindSlash(Vector3 origin, float radius, int targetsHit, float maxBonusMultiplier, bool soulCharged)
        {
            Origin = origin; Radius = radius; TargetsHit = targetsHit; MaxBonusMultiplier = maxBonusMultiplier; SoulCharged = soulCharged;
        }
    }

    /// <summary>
    /// Right-click skill of the equipped weapon (PlayerShooter.CurrentWeapon), on one shared cooldown:
    /// <list type="bullet">
    /// <item>Handgun - Overcharged Rail Piercer: an instant rail that pierces every Physical target on its line (up to
    /// maxTargets), passes through other-domain actors and stops on any other solid collider. Raises <see cref="Fired"/>.</item>
    /// <item>Shotgun - Concussion Blast: a 60 degree close-mid shockwave cone that deals Physical damage, knocks mobile
    /// enemies back and sends an extra stagger impulse (2x stagger) to bosses. Raises <see cref="Concussed"/>.</item>
    /// <item>Melee Blade - Whirlwind Plasma Slash: a 360 degree spin that hits every Physical target around the operative
    /// (both domains during Soul Overcharge) through PlayerCombatEvents as Melee, so melee bonuses apply. Raises
    /// <see cref="Whirled"/>.</item>
    /// </list>
    /// Each skill costs Soul Energy (PlayerEnergyAmmo.AltFireCostFor); <see cref="SkillUsed"/> is raised for all three.
    /// </summary>
    public class PlayerAltFire : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform muzzle;
        [SerializeField] private PlayerAim aim;
        [SerializeField] private Health health;
        [Tooltip("Optional; DamageMultiplier applies to every skill.")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private PlayerGunRecoil recoil;
        [Tooltip("Picks the skill by the equipped weapon. Leave empty to use one on this object (none = Rail Piercer).")]
        [SerializeField] private PlayerShooter shooter;
        [Tooltip("Optional; Soul Energy spent per skill. Leave empty to use one on this object (none = free skills).")]
        [SerializeField] private PlayerEnergyAmmo energy;
        [Tooltip("Optional; Soul Overcharge makes the Whirlwind hit both domains.")]
        [SerializeField] private PlayerSoulLink soulLink;

        [Header("Shared")]
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;
        [SerializeField, Min(0.05f)] private float cooldown = 3.2f;

        [Header("Rail Piercer (Handgun)")]
        [SerializeField, Min(0f)] private float damage = 45f;
        [SerializeField, Min(1f)] private float range = 30f;
        [SerializeField, Min(0.01f)] private float radius = 0.3f;
        [SerializeField, Min(1)] private int maxTargets = 6;
        [SerializeField, Min(0f)] private float minConvergeDistance = 1f;

        [Header("Concussion Blast (Shotgun)")]
        [SerializeField, Min(0f)] private float blastDamage = 40f;
        [SerializeField, Min(0.5f)] private float blastReach = 6.5f;
        [SerializeField, Range(5f, 180f)] private float blastConeDegrees = 60f;
        [Tooltip("Knockback distance (m) for mobile enemies.")]
        [SerializeField, Min(0f)] private float knockbackDistance = 3.2f;
        [SerializeField, Min(0.02f)] private float knockbackDuration = 0.22f;
        [Tooltip("Stagger the blast builds, as a multiple of its damage (2 = twice what the damage alone gives).")]
        [SerializeField, Min(1f)] private float staggerImpulseMultiplier = 2f;
        [Tooltip("Damage that fills a boss stagger meter (BossStagger's default), used to size the extra impulse.")]
        [SerializeField, Min(1f)] private float staggerReferenceDamage = 70f;
        [Tooltip("A target with one of these components (by type name), a NavMeshAgent or a dynamic Rigidbody is mobile and gets knocked back.")]
        [SerializeField] private string[] mobileComponentNames = { "EnemyPursuer" };
        [SerializeField] private Color blastColor = new Color(7f, 3.4f, 0.9f, 1f);
        [SerializeField] private Color blastCoreColor = new Color(8f, 6.4f, 3.6f, 1f);
        [Tooltip("White-hot core of the shock cone and the muzzle spark burst.")]
        [SerializeField] private Color blastWhiteColor = new Color(9f, 8.6f, 7.8f, 1f);

        [Header("Whirlwind Plasma Slash (Melee Blade)")]
        [SerializeField, Min(0f)] private float whirlDamage = 50f;
        [SerializeField, Min(0.5f)] private float whirlRadius = 3.4f;
        [SerializeField, Min(0f)] private float whirlHeight = 1.1f;
        [SerializeField] private Color whirlCyan = new Color(0.9f, 5f, 6.2f, 1f);
        [SerializeField] private Color whirlGold = new Color(6.5f, 4.6f, 1.4f, 1f);
        [Tooltip("Spin of the Whirlwind trails (degrees per second).")]
        [SerializeField] private float whirlSpinSpeed = 1080f;

        [Header("Feel")]
        [SerializeField, Min(0f)] private float recoilKick = 0.16f;
        [SerializeField, Min(0f)] private float beamLife = 0.22f;
        [SerializeField] private Material beamMaterial;
        [SerializeField] private Color beamColor = new Color(9f, 4.2f, 1.1f, 1f);
        [SerializeField] private Color coreColor = new Color(12f, 11f, 9f, 1f);

        [SerializeField] private InputAction altFireAction = new InputAction("AltFire", InputActionType.Button, "<Mouse>/rightButton");

        private readonly RaycastHit[] hits = new RaycastHit[32];
        private readonly Collider[] overlap = new Collider[64];
        private readonly HashSet<Health> struck = new HashSet<Health>();
        private readonly List<KeyValuePair<Health, Vector3>> targets = new List<KeyValuePair<Health, Vector3>>();
        private PlayerCombatEvents combat;
        private float cooldownRemaining;

        public DamageDomain Domain => domain;
        /// <summary>Rail Piercer damage (base).</summary>
        public float Damage => damage;
        /// <summary>Rail Piercer damage after PlayerStats.DamageMultiplier and the Handgun's weapon level.</summary>
        public float EffectiveDamage => damage * DamageMultiplier * RunEconomy.GetWeaponPowerMultiplier(WeaponId.Handgun);
        public float BlastDamage => blastDamage;
        /// <summary>Concussion Blast damage after PlayerStats.DamageMultiplier and the Shotgun's weapon level.</summary>
        public float EffectiveBlastDamage => blastDamage * DamageMultiplier * RunEconomy.GetWeaponPowerMultiplier(WeaponId.Shotgun);
        /// <summary>Whirlwind Plasma Slash damage after PlayerStats.DamageMultiplier and the blade's weapon level.</summary>
        public float EffectiveWhirlDamage => whirlDamage * DamageMultiplier * RunEconomy.GetWeaponPowerMultiplier(WeaponId.MeleeBlade);
        public float BlastReach => blastReach;
        public float BlastConeDegrees => blastConeDegrees;
        public float KnockbackDistance => knockbackDistance;
        public float StaggerImpulseMultiplier => staggerImpulseMultiplier;
        public float WhirlDamage => whirlDamage;
        public float WhirlRadius => whirlRadius;
        public float Cooldown => cooldown;
        public float CooldownRemaining => cooldownRemaining;
        /// <summary>HUD: remaining cooldown fraction, 1 right after a skill, 0 when ready.</summary>
        public float AltFireCooldownNormalized => Mathf.Clamp01(cooldownRemaining / cooldown);
        public bool IsReady => cooldownRemaining <= 0f && (health == null || !health.IsDead);
        public WeaponId CurrentWeapon => shooter != null ? shooter.CurrentWeapon : WeaponId.Handgun;
        /// <summary>The skill a right-click uses now (by the equipped weapon).</summary>
        public AltSkill CurrentSkill => SkillFor(CurrentWeapon);
        /// <summary>Rail Piercer shots.</summary>
        public int ShotCount { get; private set; }
        public int ConcussionCount { get; private set; }
        public int WhirlwindCount { get; private set; }
        /// <summary>Every skill use.</summary>
        public int SkillCount { get; private set; }
        public RailShot LastShot { get; private set; }
        public ConcussionBlast LastConcussion { get; private set; }
        public WhirlwindSlash LastWhirlwind { get; private set; }

        private float DamageMultiplier => stats != null ? stats.DamageMultiplier : 1f;
        // Heavy Caliber: longer knockback and a bigger stagger impulse.
        private float ImpactMultiplier => stats != null ? PlayerUpgradeLevels.HeavyCaliberImpact(stats.LevelOf(PlayerUpgradeRun.HeavyCaliber)) : 1f;
        /// <summary>Concussion knockback distance after Heavy Caliber.</summary>
        public float EffectiveKnockbackDistance => knockbackDistance * ImpactMultiplier;
        /// <summary>Concussion targets skipped for knockback because they report IsKnockbackImmune.</summary>
        public int KnockbackImmuneSkips { get; private set; }

        /// <summary>Raised after each rail shot.</summary>
        public event Action<RailShot> Fired;
        /// <summary>Raised after each Concussion Blast.</summary>
        public event Action<ConcussionBlast> Concussed;
        /// <summary>Raised after each Whirlwind Plasma Slash.</summary>
        public event Action<WhirlwindSlash> Whirled;
        /// <summary>Raised after every skill use (camera, animator).</summary>
        public event Action<AltSkill> SkillUsed;
        /// <summary>Raised when the Concussion Blast sends an extra stagger impulse (target, meter fraction 0..1).</summary>
        public event Action<Health, float> StaggerImpulseSent;

        /// <summary>The right-click skill of a weapon.</summary>
        public static AltSkill SkillFor(WeaponId weapon) =>
            weapon == WeaponId.Shotgun ? AltSkill.ConcussionBlast : weapon == WeaponId.MeleeBlade ? AltSkill.WhirlwindSlash : AltSkill.RailPiercer;

        private void Awake()
        {
            if (aim == null) aim = GetComponent<PlayerAim>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (recoil == null) recoil = GetComponent<PlayerGunRecoil>();
            if (shooter == null) shooter = GetComponent<PlayerShooter>();
            if (energy == null) energy = GetComponent<PlayerEnergyAmmo>();
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (muzzle == null && shooter != null) muzzle = shooter.Muzzle;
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

        /// <summary>
        /// Uses the equipped weapon's skill if alive, off cooldown and the energy is there. Returns true when it fired.
        /// </summary>
        public bool TryFire()
        {
            if (!IsReady) return false;
            WeaponId weapon = CurrentWeapon;
            if (energy != null && !energy.TryConsumeAltFire(weapon)) return false;
            cooldownRemaining = cooldown;
            if (combat == null) combat = GetComponent<PlayerCombatEvents>();

            AltSkill skill = SkillFor(weapon);
            switch (skill)
            {
                case AltSkill.ConcussionBlast: FireConcussion(); break;
                case AltSkill.WhirlwindSlash: FireWhirlwind(); break;
                default: FireRail(); break;
            }
            SkillCount++;
            SkillUsed?.Invoke(skill);
            return true;
        }

        // ---------- Rail Piercer ----------

        private void FireRail()
        {
            Vector3 origin = MuzzlePosition();
            Vector3 dir = AimDirection(origin);
            float dmg = EffectiveDamage;
            float endDistance = range;
            int hitCount = 0;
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
                    if (accepted) hitCount++;
                    if (struck.Count >= maxTargets) { endDistance = hits[i].distance; break; }
                    continue;
                }
                endDistance = hits[i].distance; // wall / cover stops the rail
                break;
            }

            Vector3 end = origin + dir * endDistance;
            LastShot = new RailShot(origin, end, dir, hitCount);
            ShotCount++;

            if (recoil != null) recoil.AddKick(recoilKick, recoilKick * 1.3f);
            if (beamLife > 0f)
            {
                PlayerVfx.Line("VFX_RailBeam", beamMaterial, beamColor, new[] { origin, end }, 0.34f, beamLife);
                PlayerVfx.Line("VFX_RailCore", beamMaterial, coreColor, new[] { origin, end }, 0.11f, beamLife * 0.8f);
                if (endDistance < range) PlayerVfx.Sparks(beamMaterial, beamColor, end, -dir, 9, 0.5f, 0.22f);
            }
            Fired?.Invoke(LastShot);
        }

        // ---------- Concussion Blast ----------

        private void FireConcussion()
        {
            Vector3 origin = MuzzlePosition();
            Vector3 dir = AimDirection(origin);
            Vector3 centre = new Vector3(transform.position.x, origin.y, transform.position.z);
            float dmg = EffectiveBlastDamage;
            float half = blastConeDegrees * 0.5f;
            Transform ownerRoot = transform.root;

            CollectTargets(centre, blastReach, anyDomain: false, (to, dist) => dist <= 0.05f || Vector3.Angle(dir, to) <= half);

            int hitCount = 0, knocked = 0, impulses = 0;
            foreach (var t in targets)
            {
                Health target = t.Key;
                if (!HasLineOfSight(centre, t.Value, target.transform.root, ownerRoot)) continue;
                bool accepted = combat != null
                    ? combat.Deal(target, dmg, domain, t.Value, PlayerDamageSource.Concussion)
                    : target.TryDamage(dmg, domain);
                if (!accepted) continue;
                hitCount++;
                if (target.IsDead) continue;

                float extra = dmg * (staggerImpulseMultiplier * ImpactMultiplier - 1f) / staggerReferenceDamage;
                if (extra > 0f)
                {
                    // BossStagger (Combat) exposes AddStagger(float); a message keeps Player free of a Combat dependency.
                    target.SendMessage("AddStagger", extra, SendMessageOptions.DontRequireReceiver);
                    impulses++;
                    StaggerImpulseSent?.Invoke(target, extra);
                }

                Vector3 push = target.transform.position - centre; push.y = 0f;
                if (push.sqrMagnitude < 0.0001f) push = dir;
                // Damage and VFX still land; an IsKnockbackImmune target just is not moved.
                if (PlayerKnockbackImmunity.IsImmune(target)) { KnockbackImmuneSkips++; continue; }
                if (knockbackDistance > 0f && TryKnockBack(target, push.normalized)) knocked++;
            }

            LastConcussion = new ConcussionBlast(origin, dir, hitCount, knocked, impulses);
            ConcussionCount++;

            if (recoil != null) recoil.AddKick(recoilKick * 1.4f, recoilKick * 1.6f);
            Vector3 ground = new Vector3(centre.x, transform.position.y + 0.1f, centre.z);
            // Crisp expanding 60 degree shock cone: amber outer wedge, white-hot core wedge, trailing wave fronts.
            PlayerVfx.ShockCone("VFX_ConcussionWave", beamMaterial, blastColor, ground, dir, blastReach, blastConeDegrees, 0.3f, 0.3f);
            PlayerVfx.ShockCone("VFX_ConcussionWaveCore", beamMaterial, blastWhiteColor, ground + Vector3.up * 0.02f, dir, blastReach * 0.92f, blastConeDegrees * 0.94f, 0.12f, 0.22f);
            PlayerVfx.Arc("VFX_ConcussionFront", beamMaterial, blastCoreColor, ground, dir, blastReach * 0.62f, blastConeDegrees * 0.92f, 0.2f, 0.2f);
            PlayerVfx.Arc("VFX_ConcussionFront", beamMaterial, blastCoreColor, ground, dir, blastReach * 0.32f, blastConeDegrees * 0.85f, 0.14f, 0.16f);
            // Spark burst: a hot muzzle blast plus sparks thrown along the cone.
            PlayerVfx.Sparks(beamMaterial, blastWhiteColor, origin, dir, 18, 1.1f, 0.22f, "VFX_ConcussionSparks", 0.04f, 0.55f);
            for (int k = -1; k <= 1; k++)
            {
                Vector3 along = Quaternion.AngleAxis(k * half * 0.7f, Vector3.up) * dir;
                PlayerVfx.Sparks(beamMaterial, blastColor, ground + along * blastReach * 0.7f + Vector3.up * 0.3f, along, 7, 0.7f, 0.2f, "VFX_ConcussionSparks", 0.035f, 0.7f);
            }
            Concussed?.Invoke(LastConcussion);
        }

        private bool TryKnockBack(Health target, Vector3 direction)
        {
            GameObject go = target.gameObject;
            Rigidbody body = target.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                body.AddForce(direction * (EffectiveKnockbackDistance / knockbackDuration), ForceMode.VelocityChange);
                return true;
            }
            if (!IsMobile(go)) return false;
            PlayerKnockback.Apply(target.transform, direction, EffectiveKnockbackDistance, knockbackDuration);
            return true;
        }

        private bool IsMobile(GameObject go)
        {
            if (go.GetComponent<UnityEngine.AI.NavMeshAgent>() != null) return true;
            if (mobileComponentNames == null) return false;
            foreach (string n in mobileComponentNames)
                if (!string.IsNullOrEmpty(n) && go.GetComponent(n) != null) return true;
            return false;
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 to, Transform targetRoot, Transform ownerRoot)
        {
            Vector3 delta = to - from; delta.y = 0f;
            float dist = delta.magnitude;
            if (dist < 0.05f) return true;
            var ray = new Ray(new Vector3(from.x, from.y, from.z), delta / dist);
            RaycastHit[] blockers = Physics.RaycastAll(ray, dist, ~0, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit b in blockers)
            {
                Transform root = b.collider.transform.root;
                if (root == targetRoot || root == ownerRoot) continue;
                if (b.collider.GetComponentInParent<Health>() != null) continue; // other actors do not shield
                return false;
            }
            return true;
        }

        // ---------- Whirlwind Plasma Slash ----------

        private void FireWhirlwind()
        {
            Vector3 centre = transform.position + Vector3.up * whirlHeight;
            bool soul = soulLink != null && soulLink.IsSoulOvercharged;
            float dmg = EffectiveWhirlDamage;

            CollectTargets(centre, whirlRadius, soul, (to, dist) => true);

            int hitCount = 0;
            float maxBonus = 1f;
            foreach (var t in targets)
            {
                float bonus = PlayerCombatEvents.MeleeBonusFor(t.Key);
                float hit = dmg * bonus;
                bool accepted;
                if (soul)
                    accepted = combat != null
                        ? combat.DealAnyDomain(t.Key, hit, t.Value, PlayerDamageSource.Melee)
                        : t.Key.TryDamageAnyDomain(hit);
                else
                    accepted = combat != null
                        ? combat.Deal(t.Key, hit, domain, t.Value, PlayerDamageSource.Melee)
                        : t.Key.TryDamage(hit, domain);
                if (!accepted) continue;
                hitCount++;
                if (bonus > maxBonus) maxBonus = bonus;
            }

            LastWhirlwind = new WhirlwindSlash(centre, whirlRadius, hitCount, maxBonus, soul);
            WhirlwindCount++;

            Vector3 fwd = aim != null ? aim.AimDirection : transform.forward;
            Vector3 ground = new Vector3(centre.x, transform.position.y, centre.z);
            PlayerVfx.Ring("VFX_WhirlwindRing", beamMaterial, whirlCyan, ground, whirlRadius, 0.34f, 0.32f);
            PlayerVfx.Ring("VFX_WhirlwindRingGold", beamMaterial, whirlGold, ground, whirlRadius * 0.8f, 0.16f, 0.26f);
            // Dramatic dual spinning trail: a cyan blade trail and a gold one counter-rotating inside it.
            PlayerVfx.SpinTrail("VFX_WhirlwindTrailCyan", beamMaterial, whirlCyan, centre, fwd, whirlRadius * 0.95f, 300f, 0.32f, 0.34f, whirlSpinSpeed);
            PlayerVfx.SpinTrail("VFX_WhirlwindTrailGold", beamMaterial, whirlGold, centre + Vector3.down * 0.15f, -fwd, whirlRadius * 0.74f, 260f, 0.18f, 0.3f, -whirlSpinSpeed * 0.8f);
            PlayerVfx.Arc("VFX_WhirlwindSlash", beamMaterial, whirlCyan, centre, fwd, whirlRadius * 0.92f, 360f, 0.12f, 0.16f);
            foreach (var t in targets)
                PlayerVfx.Sparks(beamMaterial, whirlGold, t.Value, t.Value - centre, 8, 0.55f, 0.18f, "VFX_WhirlwindSparks");
            Whirled?.Invoke(LastWhirlwind);
        }

        // ---------- shared ----------

        /// <summary>
        /// Fills <see cref="targets"/> with every living Health (same domain, or any with anyDomain) whose collider is
        /// within reach on XZ and passes the filter (direction on XZ, distance). Damage is dealt after collection, so a
        /// kill that sets off another effect cannot change the list mid-loop.
        /// </summary>
        private void CollectTargets(Vector3 centre, float reach, bool anyDomain, Func<Vector3, float, bool> accept)
        {
            struck.Clear();
            targets.Clear();
            Transform ownerRoot = transform.root;
            int count = Physics.OverlapSphereNonAlloc(centre, reach + 0.5f, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlap[i];
                if (col == null || col.transform.root == ownerRoot) continue;
                Health h = col.GetComponentInParent<Health>();
                if (h == null || h.IsDead || (!anyDomain && h.Domain != domain) || struck.Contains(h)) continue;

                Vector3 closest = ClosestPoint(col, centre);
                Vector3 to = closest - centre; to.y = 0f;
                float dist = to.magnitude;
                if (dist > reach || !accept(to, dist)) continue;
                struck.Add(h);
                targets.Add(new KeyValuePair<Health, Vector3>(h, closest));
            }
        }

        private Vector3 MuzzlePosition() => muzzle != null ? muzzle.position : transform.position + Vector3.up;

        private Vector3 AimDirection(Vector3 origin)
        {
            Vector3 dir = aim != null ? aim.AimDirection : transform.forward;
            if (aim != null)
            {
                Vector3 toPoint = aim.AimPoint - origin;
                toPoint.y = 0f;
                if (toPoint.sqrMagnitude >= minConvergeDistance * minConvergeDistance) dir = toPoint.normalized;
            }
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
        }

        private static Vector3 ClosestPoint(Collider col, Vector3 point)
        {
            bool supported = col is BoxCollider || col is SphereCollider || col is CapsuleCollider
                             || (col is MeshCollider mc && mc.convex);
            return supported ? col.ClosestPoint(point) : col.bounds.ClosestPoint(point);
        }

        private sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
