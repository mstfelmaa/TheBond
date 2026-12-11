using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Straight-moving projectile using sphere casts, so it needs no Rigidbody, tags or layers.
    /// Damages a Health in its own domain. Passes through actors of the other domain (e.g. digital
    /// enemies) without damaging them, ignores its owner, and stops on any other solid collider.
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

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private Transform owner;
        private Vector3 direction = Vector3.forward;
        private float age;

        public DamageDomain Domain => domain;
        public float Damage => damage;

        public void Launch(Transform shooter, Vector3 worldDirection, DamageDomain shotDomain, float shotDamage)
        {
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

                if (target != null) target.TryDamage(damage, domain);
                transform.position = origin + direction * hits[i].distance;
                Destroy(gameObject);
                return;
            }

            transform.position = origin + direction * step;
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
