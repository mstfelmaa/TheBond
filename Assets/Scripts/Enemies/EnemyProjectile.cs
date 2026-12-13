using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// A slow, visible enemy shot that flies straight on the XZ plane. It damages the first
    /// opposing actor of its domain it touches (never other enemies), passes through actors of the
    /// other domain, and is destroyed on solid scenery (walls, cover) or after its lifetime.
    /// Movement is a sphere cast each frame, so it cannot tunnel through thin walls.
    /// The operative's Melee Blade can deflect it (<see cref="TryDeflect"/>): it then flies back faster and harder,
    /// glows gold and hits enemies of either domain, never the operative or the partner.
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

        /// <summary>Every enabled enemy projectile; iterate with foreach (no allocation). Do not modify while iterating.</summary>
        public static readonly HashSet<EnemyProjectile> Active = new HashSet<EnemyProjectile>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active.Clear();

        const float DeflectSpeedMultiplier = 1.65f;
        const float DeflectDamageMultiplier = 2.2f;
        const float DeflectLifetime = 2.5f;
        static readonly Color DeflectGold = new Color(1f, 0.82f, 0.25f, 1f);
        static readonly Color DeflectGoldHdr = new Color(4f, 2.9f, 0.7f, 1f);
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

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
        /// <summary>True once the Melee Blade sent this shot back; it now hits enemies only.</summary>
        public bool IsDeflected { get; private set; }
        public float Speed => speed;
        public Vector3 Direction => _direction;
        public Health Owner => _owner;

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        /// <summary>
        /// Sends the shot back: straight at its original shooter while it lives, else along the horizontal
        /// <paramref name="fallbackDirection"/>. Faster (x1.65), harder (x2.2), gold, a fresh 2.5 s lifetime, and from
        /// now on it hits enemies of either domain only. <paramref name="deflector"/> becomes the owner (never hit).
        /// Returns false if the shot already ended or was already deflected.
        /// </summary>
        public bool TryDeflect(Vector3 fallbackDirection, Health deflector)
        {
            if (_done || IsDeflected) return false;
            IsDeflected = true;

            Vector3 dir = Vector3.zero;
            if (_owner != null && !_owner.IsDead)
            {
                dir = _owner.transform.position - transform.position;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = fallbackDirection;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.0001f) dir = -_direction;
            _direction = dir.normalized;

            speed *= DeflectSpeedMultiplier;
            damage *= DeflectDamageMultiplier;
            _dieAt = Time.time + DeflectLifetime;
            _owner = deflector;
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
            TintGold();
            return true;
        }

        void TintGold()
        {
            var block = new MaterialPropertyBlock();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is TrailRenderer trail)
                {
                    trail.startColor = DeflectGold;
                    trail.endColor = new Color(DeflectGold.r, DeflectGold.g, DeflectGold.b, 0f);
                }
                else if (r is LineRenderer line)
                {
                    line.startColor = DeflectGold;
                    line.endColor = DeflectGold;
                }
                if (r is ParticleSystemRenderer) continue;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, DeflectGold);
                block.SetColor(ColorId, DeflectGold);
                block.SetColor(EmissionColorId, DeflectGoldHdr);
                r.SetPropertyBlock(block);
            }
            foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = DeflectGold;
            }
            foreach (Light l in GetComponentsInChildren<Light>(true)) l.color = DeflectGold;
        }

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
                    if (IsDeflected)
                    {
                        // Sent back by the blade: only enemies (either domain) take it; the operative and
                        // the partner are never hit.
                        if (h == _owner || h.IsDead || !IsEnemy(h)) continue;
                        h.TryDamageAnyDomain(damage);
                        HitTarget = h;
                        End("hit", point);
                        return;
                    }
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
