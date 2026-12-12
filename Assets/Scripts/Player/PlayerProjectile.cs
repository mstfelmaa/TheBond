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

        public void Launch(Transform shooter, Vector3 worldDirection, DamageDomain shotDomain, float shotDamage)
        {
            Launch(shooter, worldDirection, shotDomain, shotDamage, 0, 0);
        }

        /// <summary>Launch with upgrade behaviour: extra pierced targets and wall bounces.</summary>
        public void Launch(Transform shooter, Vector3 worldDirection, DamageDomain shotDomain, float shotDamage, int pierce, int bounces)
        {
            piercesLeft = Mathf.Max(0, pierce);
            bouncesLeft = Mathf.Max(0, bounces);
            Bounces = 0; TargetsHit = 0;
            struck.Clear();
            combat = PlayerCombatEvents.For(shooter);
            owner = shooter != null ? shooter.root : null;
            worldDirection.y = 0f;
            direction = worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : transform.forward;
            domain = shotDomain;
            damage = shotDamage;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            age = 0f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= lifetime) { Destroy(gameObject); return; }

            float step = speed * dt;
            Vector3 origin = transform.position;
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, step, ~0, QueryTriggerInteraction.Ignore);
            SortByDistance(count);

            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || (owner != null && col.transform.root == owner)) continue;

                Health target = col.GetComponentInParent<Health>();
                if (target != null && target.Domain != domain && passThroughOtherDomain) continue;
                if (target != null && struck.Contains(target)) continue;
                Vector3 hitPoint = hits[i].distance > 0f ? hits[i].point : origin;

                if (target != null)
                {
                    struck.Add(target);
                    bool accepted = combat != null
                        ? combat.Deal(target, damage, domain, hitPoint, PlayerDamageSource.Bolt)
                        : target.TryDamage(damage, domain);
                    if (accepted) TargetsHit++;
                    if (piercesLeft > 0) { piercesLeft--; continue; }
                }
                else if (bouncesLeft > 0 && hits[i].distance > 0f)
                {
                    Ricochet(origin, hits[i]);
                    return;
                }

                transform.position = origin + direction * hits[i].distance;
                Destroy(gameObject);
                return;
            }

            transform.position = origin + direction * step;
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
