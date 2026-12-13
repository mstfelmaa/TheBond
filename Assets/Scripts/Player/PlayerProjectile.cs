using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Straight-moving projectile using sphere casts, so it needs no Rigidbody, tags or layers.
    /// Damages a Health in its own domain. Passes through actors of the other domain (e.g. digital
    /// enemies) without damaging them, ignores its owner, and stops on any other solid collider.
    /// Upgrades: <c>pierce</c> extra same-domain targets (PiercingRail) and <c>bounces</c> off non-actor
    /// colliders such as walls and cover (RicochetRounds), with a spark burst. Accepted hits are reported to the
    /// owner's PlayerCombatEvents when there is one.
    /// Optional distance falloff (<see cref="SetFalloff"/>): full damage up to a range, then a linear drop to a floor
    /// multiplier, measured along the travelled path (ricochets included) from the spawn point.
    /// </summary>
    public class PlayerProjectile : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 30f;
        [SerializeField, Min(0f)] private float damage = 25f;
        [SerializeField, Min(0.01f)] private float radius = 0.15f;
        [SerializeField, Min(0.05f)] private float lifetime = 1.5f;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;
        [Tooltip("If true, the shot flies through actors of the other domain instead of stopping on them.")]
        [SerializeField] private bool passThroughOtherDomain = true;
        [Tooltip("Optional base material for ricochet sparks (HDR unlit).")]
        [SerializeField] private Material sparkMaterial;
        [SerializeField] private Color sparkColor = new Color(6f, 3.6f, 1.2f, 1f);

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private Transform owner;
        private Vector3 direction = Vector3.forward;
        private float age;
        private float maxRange = float.PositiveInfinity;
        private float travelled;
        private float falloffStart = float.PositiveInfinity;
        private float falloffEnd = float.PositiveInfinity;
        private float falloffMin = 1f;
        private int piercesLeft;
        private int bouncesLeft;
        private PlayerCombatEvents combat;
        private readonly HashSet<Health> struck = new HashSet<Health>();

        public DamageDomain Domain => domain;
        public float Damage => damage;
        public Vector3 Direction => direction;
        public int PiercesLeft => piercesLeft;
        public int BouncesLeft => bouncesLeft;
        public int Bounces { get; private set; }
        public int TargetsHit { get; private set; }
        /// <summary>Maximum distance (m) this shot travels before it fades (Infinity = lifetime only).</summary>
        public float MaxRange => maxRange;
        /// <summary>Distance (m) travelled so far, ricochets included.</summary>
        public float Travelled => travelled;
        /// <summary>True when <see cref="SetFalloff"/> gave this shot a distance falloff.</summary>
        public bool HasFalloff => falloffMin < 1f && !float.IsPositiveInfinity(falloffStart);
        /// <summary>Distance (m) up to which the shot deals full damage.</summary>
        public float FalloffStart => falloffStart;
        /// <summary>Distance (m) at which the falloff reaches its floor.</summary>
        public float FalloffEnd => falloffEnd;
        /// <summary>Damage multiplier at and beyond <see cref="FalloffEnd"/>.</summary>
        public float FalloffMinMultiplier => falloffMin;
        /// <summary>Damage the last struck target was offered, after falloff.</summary>
        public float LastHitDamage { get; private set; }
        /// <summary>Path distance (m) from the spawn point at the last struck target.</summary>
        public float LastHitDistance { get; private set; }
        /// <summary>Soul Overcharge: hits actors of either domain (Health.TryDamageAnyDomain).</summary>
        public bool IsSoulCharged { get; private set; }

        /// <summary>
        /// Turns this shot into a Soul-charged one (call after Launch): it damages Physical and Digital actors alike and
        /// glows cyan (body) / gold (trail).
        /// </summary>
        public void MakeSoulCharged(Color cyan, Color gold)
        {
            IsSoulCharged = true;
            var block = new MaterialPropertyBlock();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is TrailRenderer trail)
                {
                    trail.startColor = gold;
                    trail.endColor = new Color(cyan.r, cyan.g, cyan.b, 0f);
                    continue;
                }
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", cyan);
                block.SetColor("_Color", cyan);
                block.SetColor("_EmissionColor", gold);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>Caps the shot's travel distance (call after Launch), e.g. short-range Shotgun pellets.</summary>
        public void SetMaxRange(float meters) => maxRange = meters > 0f ? meters : float.PositiveInfinity;

        /// <summary>
        /// Distance falloff (call after Launch): 100% damage from 0 to <paramref name="fullDamageRange"/>, then linear
        /// down to <paramref name="minMultiplier"/> at <paramref name="minDamageRange"/>, clamped there beyond it.
        /// </summary>
        public void SetFalloff(float fullDamageRange, float minDamageRange, float minMultiplier)
        {
            falloffStart = Mathf.Max(0f, fullDamageRange);
            falloffEnd = Mathf.Max(falloffStart, minDamageRange);
            falloffMin = Mathf.Clamp01(minMultiplier);
        }

        /// <summary>Damage multiplier at a path distance (m) from the spawn point.</summary>
        public float FalloffMultiplierAt(float distance)
        {
            if (!HasFalloff || distance <= falloffStart) return 1f;
            if (distance >= falloffEnd || falloffEnd <= falloffStart) return falloffMin;
            return Mathf.Lerp(1f, falloffMin, (distance - falloffStart) / (falloffEnd - falloffStart));
        }

        /// <summary>Damage this shot deals at a path distance (m) from the spawn point.</summary>
        public float DamageAt(float distance) => damage * FalloffMultiplierAt(distance);

        public void Launch(Transform shooter, Vector3 worldDirection, DamageDomain shotDomain, float shotDamage)
        {
            Launch(shooter, worldDirection, shotDomain, shotDamage, 0, 0);
        }

        /// <summary>Launch with upgrade behaviour: extra pierced targets and wall bounces.</summary>
        public void Launch(Transform shooter, Vector3 worldDirection, DamageDomain shotDomain, float shotDamage, int pierce, int bounces)
        {
            piercesLeft = Mathf.Max(0, pierce);
            bouncesLeft = Mathf.Max(0, bounces);
            Bounces = 0; TargetsHit = 0; IsSoulCharged = false;
            struck.Clear();
            combat = PlayerCombatEvents.For(shooter);
            owner = shooter != null ? shooter.root : null;
            worldDirection.y = 0f;
            direction = worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : transform.forward;
            domain = shotDomain;
            damage = shotDamage;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            age = 0f;
            travelled = 0f;
            maxRange = float.PositiveInfinity;
            falloffStart = falloffEnd = float.PositiveInfinity;
            falloffMin = 1f;
            LastHitDamage = 0f;
            LastHitDistance = 0f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= lifetime || travelled >= maxRange - 0.0001f) { Destroy(gameObject); return; }

            float step = Mathf.Min(speed * dt, maxRange - travelled);
            Vector3 origin = transform.position;
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, step, ~0, QueryTriggerInteraction.Ignore);
            SortByDistance(count);

            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || (owner != null && col.transform.root == owner)) continue;

                Health target = col.GetComponentInParent<Health>();
                if (target != null && !IsSoulCharged && target.Domain != domain && passThroughOtherDomain) continue;
                if (target != null && struck.Contains(target)) continue;
                Vector3 hitPoint = hits[i].distance > 0f ? hits[i].point : origin;

                if (target != null)
                {
                    struck.Add(target);
                    LastHitDistance = travelled + Mathf.Max(0f, hits[i].distance);
                    float dealt = LastHitDamage = DamageAt(LastHitDistance);
                    bool accepted;
                    if (IsSoulCharged)
                        accepted = combat != null
                            ? combat.DealAnyDomain(target, dealt, hitPoint, PlayerDamageSource.Bolt)
                            : target.TryDamageAnyDomain(dealt);
                    else
                        accepted = combat != null
                            ? combat.Deal(target, dealt, domain, hitPoint, PlayerDamageSource.Bolt)
                            : target.TryDamage(dealt, domain);
                    if (accepted) TargetsHit++;
                    if (piercesLeft > 0) { piercesLeft--; continue; }
                }
                else if (bouncesLeft > 0 && hits[i].distance > 0f)
                {
                    travelled += hits[i].distance;
                    Ricochet(origin, hits[i]);
                    return;
                }

                transform.position = origin + direction * hits[i].distance;
                Destroy(gameObject);
                return;
            }

            transform.position = origin + direction * step;
            travelled += step;
        }

        private void Ricochet(Vector3 origin, RaycastHit hit)
        {
            bouncesLeft--;
            Bounces++;
            Vector3 normal = hit.normal; normal.y = 0f;
            if (normal.sqrMagnitude < 0.0001f) normal = -direction;
            normal.Normalize();
            Vector3 reflected = Vector3.Reflect(direction, normal); reflected.y = 0f;
            if (reflected.sqrMagnitude < 0.0001f) reflected = normal;
            transform.position = origin + direction * hit.distance + normal * (radius + 0.02f);
            direction = reflected.normalized;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            age = Mathf.Min(age, lifetime * 0.5f); // a fresh half-life so the bounce has room to travel
            PlayerVfx.Sparks(sparkMaterial, sparkColor, hit.point, normal, 7, 0.35f, 0.18f);
            if (combat != null) combat.ReportRicochet(hit.point);
        }

        private void SortByDistance(int count)
        {
            for (int i = 1; i < count; i++)
            {
                RaycastHit key = hits[i];
                int j = i - 1;
                while (j >= 0 && hits[j].distance > key.distance) { hits[j + 1] = hits[j]; j--; }
                hits[j + 1] = key;
            }
        }
    }
}
