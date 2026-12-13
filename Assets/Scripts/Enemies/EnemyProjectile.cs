using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// A slow, visible enemy shot that flies straight on the XZ plane. It damages the first
    /// opposing actor of its domain it touches (never other enemies), passes through actors of the
    /// other domain, and is destroyed on solid scenery (walls, cover) or after its lifetime.
    /// Movement is a sphere cast each frame, so it cannot tunnel through thin walls.
    /// </summary>
    public class EnemyProjectile : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] float speed = 11f;
        [SerializeField, Min(0f)] float damage = 12f;
        [SerializeField] DamageDomain domain = DamageDomain.Physical;
        [SerializeField, Min(0.01f)] float radius = 0.15f;
        [SerializeField, Min(0.1f)] float lifetime = 3f;
        [Tooltip("Optional small burst spawned where the shot ends. Must clean itself up.")]
        [SerializeField] ParticleSystem impactBurst;

        readonly RaycastHit[] _hits = new RaycastHit[16];
        Vector3 _direction = Vector3.forward;
        Health _owner;
        float _dieAt;
        bool _done;

        public DamageDomain Domain => domain;
        public float Damage => damage;
        /// <summary>Set when the shot ended: "hit", "wall" or "expired" (for tests and debugging).</summary>
        public string EndReason { get; private set; }
        public Health HitTarget { get; private set; }

        /// <summary>Starts the shot. <paramref name="owner"/> is never hit.</summary>
        public void Launch(Vector3 direction, Health owner) => Launch(direction, owner, 0f);

        /// <summary>Starts the shot with a damage override (0 or less keeps the prefab's damage).</summary>
        public void Launch(Vector3 direction, Health owner, float damageOverride)
        {
            if (damageOverride > 0f) damage = damageOverride;
            direction.y = 0f;
            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            _owner = owner;
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
        }

        void Awake() => _dieAt = Time.time + lifetime;

        void Update()
        {
            if (_done) return;
            if (Time.time >= _dieAt) { End("expired", transform.position); return; }

            float step = speed * Time.deltaTime;
            Vector3 origin = transform.position;
            int count = Physics.SphereCastNonAlloc(origin, radius, _direction, _hits, step,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);

            // Resolve hits nearest first.
            System.Array.Sort(_hits, 0, count, HitComparer.Instance);
            for (int i = 0; i < count; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null) continue;
                Vector3 point = _hits[i].distance <= 0f ? origin : _hits[i].point;
                Health h = c.GetComponentInParent<Health>();
                if (h != null)
                {
                    if (h == _owner || h.IsDead || h.Domain != domain || IsEnemy(h))
                        continue; // other domain or an ally: fly through
                    h.TryDamage(damage, domain);
                    HitTarget = h;
                    End("hit", point);
                    return;
                }
                if (c.isTrigger) continue; // pickups, zones
                End("wall", point);
                return;
            }
            transform.position = origin + _direction * step;
        }

        // GetComponentInParent: also an enemy's child Health, such as a boss Phase Shield.
        static bool IsEnemy(Health h) => h.GetComponentInParent<EnemyPursuer>() != null;

        void End(string reason, Vector3 point)
        {
            _done = true;
            EndReason = reason;
            transform.position = point;
            if (impactBurst != null)
            {
                ParticleSystem burst = Instantiate(impactBurst, point, Quaternion.LookRotation(-_direction, Vector3.up));
                var main = burst.main;
                main.stopAction = ParticleSystemStopAction.Destroy;
                burst.Play(true);
            }
            Destroy(gameObject);
        }

        sealed class HitComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
