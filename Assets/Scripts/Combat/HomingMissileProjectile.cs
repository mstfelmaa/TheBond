using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// A slow, readable homing missile on the XZ plane. It turns toward its target at a limited rate
    /// (so sharp sidesteps and dashes shake it off), damages the first matching-domain actor it touches
    /// that is not an enemy, detonates on solid scenery (walls, cover) or when its lifetime ends.
    /// Dash i-frames (<see cref="Health.IsInvulnerable"/>) make it fly straight through the target.
    /// It carries its own small Health (on the root) and a hit collider (usually on the Ignore Raycast
    /// layer, so enemy queries and the partner skip it while player shots, which use every layer, hit it),
    /// so the player can shoot it out of the air. Movement is a sphere cast, so it never tunnels.
    /// Actors are found by a wider proximity-fuse cast (the solid hit collider's radius plus a margin), so a
    /// standing player is hit before that collider can depenetrate their CharacterController out of the way.
    /// </summary>
    [DisallowMultipleComponent]
    public class HomingMissileProjectile : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] float speed = 7.5f;
        [Tooltip("Maximum steering rate toward the target, degrees per second.")]
        [SerializeField, Min(0f)] float turnRate = 105f;
        [SerializeField, Min(0.1f)] float lifetime = 3.6f;
        [SerializeField, Min(0f)] float damage = 18f;
        [SerializeField] DamageDomain domain = DamageDomain.Physical;
        [Tooltip("Radius of the sphere cast used for movement and hits.")]
        [SerializeField, Min(0.01f)] float radius = 0.2f;
        [Tooltip("Proximity-fuse radius for actors (Health). 0 = the hit collider's radius + 0.12 m (at least the cast radius).")]
        [SerializeField, Min(0f)] float fuseRadius = 0f;
        [Tooltip("The missile's own small Health (shoot-down). Empty = the Health on this object.")]
        [SerializeField] Health ownHealth;
        [Tooltip("Optional burst spawned where the missile detonates. Must clean itself up.")]
        [SerializeField] ParticleSystem detonationBurst;
        [SerializeField] CombatSfx detonationSound = CombatSfx.Explosion;
        [SerializeField, Range(0f, 1f)] float detonationVolume = 0.4f;
        [Tooltip("Trail renderers are detached on detonation so the smoke fades out instead of popping.")]
        [SerializeField] TrailRenderer[] trails;

        readonly RaycastHit[] _hits = new RaycastHit[16];
        Vector3 _direction = Vector3.forward;
        Transform _target;
        Health _targetHealth;
        Health _owner;
        float _age;
        bool _done;
        Health _lastDodged;
        float _fuse;

        public float Speed => speed;
        public float TurnRate => turnRate;
        public float Lifetime => lifetime;
        public float Damage => damage;
        public DamageDomain Domain => domain;
        public Vector3 Direction => _direction;
        /// <summary>Radius of the actor (Health) proximity-fuse cast.</summary>
        public float FuseRadius => _fuse;
        public Transform Target => _target;
        public Health OwnHealth => ownHealth;
        public bool IsDone => _done;
        /// <summary>Set when the missile ended: "hit", "wall", "shot" (shot down) or "expired".</summary>
        public string EndReason { get; private set; }
        public Health HitTarget { get; private set; }
        /// <summary>How many times the missile flew through an invulnerable (dashing) target.</summary>
        public int DodgeCount { get; private set; }
        /// <summary>Raised once when the missile ends, with its <see cref="EndReason"/>.</summary>
        public event System.Action<HomingMissileProjectile, string> Detonated;

        void Awake()
        {
            if (ownHealth == null) ownHealth = GetComponent<Health>();
            if (ownHealth != null) ownHealth.Died += OnShotDown;
            _direction = FlatMotion.Flatten(transform.forward);
            if (_direction.sqrMagnitude < 0.0001f) _direction = Vector3.forward;
            _direction.Normalize();
            _fuse = fuseRadius > 0f ? Mathf.Max(radius, fuseRadius) : AutoFuseRadius();
        }

        float AutoFuseRadius()
        {
            float r = radius;
            foreach (SphereCollider sc in GetComponentsInChildren<SphereCollider>(true))
            {
                if (sc.isTrigger) continue;
                Vector3 s = sc.transform.lossyScale;
                r = Mathf.Max(r, sc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) + 0.12f);
            }
            return r;
        }

        void OnDestroy()
        {
            if (ownHealth != null) ownHealth.Died -= OnShotDown;
        }

        /// <summary>Starts the missile toward <paramref name="target"/>. <paramref name="owner"/> is never hit.</summary>
        public void Launch(Vector3 initialDirection, Transform target, Health owner, float damageOverride = 0f)
        {
            if (damageOverride > 0f) damage = damageOverride;
            _target = target;
            _targetHealth = target != null ? target.GetComponentInParent<Health>() : null;
            _owner = owner;
            initialDirection = FlatMotion.Flatten(initialDirection);
            _direction = initialDirection.sqrMagnitude > 0.0001f ? initialDirection.normalized : FlatMotion.Flatten(transform.forward).normalized;
            if (_direction.sqrMagnitude < 0.0001f) _direction = Vector3.forward;
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
            _age = 0f;
        }

        public void SetTarget(Transform target)
        {
            _target = target;
            _targetHealth = target != null ? target.GetComponentInParent<Health>() : null;
        }

        void Update()
        {
            if (_done) return;
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= lifetime) { End("expired", transform.position); return; }

            Steer(dt);

            float step = speed * dt;
            Vector3 origin = transform.position;

            // 1) Proximity fuse for actors: wider than the solid hit collider, so a standing player is caught
            //    before that collider shoves their CharacterController aside.
            if (_fuse > radius && FuseCheck(origin, step)) return;

            // 2) Narrow cast: actors and solid scenery (walls detonate the missile).
            int count = Physics.SphereCastNonAlloc(origin, radius, _direction, _hits, step,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(_hits, 0, count, HitComparer.Instance);
            for (int i = 0; i < count; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                Vector3 point = _hits[i].distance <= 0f ? origin : _hits[i].point;
                Health h = c.GetComponentInParent<Health>();
                if (h != null)
                {
                    if (TryHitActor(h, point)) return;
                    continue;
                }
                End("wall", point);
                return;
            }
            if (_lastDodged != null && !_lastDodged.IsInvulnerable) _lastDodged = null;
            transform.position = origin + _direction * step;
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
        }

        /// <summary>Wide sweep that only considers actors with Health. True when the missile ended.</summary>
        bool FuseCheck(Vector3 origin, float step)
        {
            int count = Physics.SphereCastNonAlloc(origin, _fuse, _direction, _hits, step,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(_hits, 0, count, HitComparer.Instance);
            for (int i = 0; i < count; i++)
            {
                Collider c = _hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                Health h = c.GetComponentInParent<Health>();
                if (h == null) continue;
                Vector3 point = _hits[i].distance <= 0f ? origin : _hits[i].point;
                if (TryHitActor(h, point)) return true;
            }
            return false;
        }

        /// <summary>Applies the hit rules to an actor. True when the missile ended on it.</summary>
        bool TryHitActor(Health h, Vector3 point)
        {
            if (h == _owner || h == ownHealth || h.IsDead || h.Domain != domain || IsAlly(h))
                return false; // other domain, allies and other missiles: fly through
            if (h.IsInvulnerable)
            {
                if (_lastDodged != h) { DodgeCount++; _lastDodged = h; }
                return false; // dash i-frames: clean dodge, the missile keeps flying
            }
            if (!h.TryDamage(damage, domain)) return false;
            HitTarget = h;
            End("hit", point);
            return true;
        }

        void Steer(float dt)
        {
            if (_target == null || !_target.gameObject.activeInHierarchy) return;
            if (_targetHealth != null && _targetHealth.IsDead) return;
            Vector3 desired = FlatMotion.Flatten(_target.position - transform.position);
            if (desired.sqrMagnitude < 0.0001f) return;
            _direction = Vector3.RotateTowards(_direction, desired.normalized, turnRate * Mathf.Deg2Rad * dt, 0f);
            _direction = FlatMotion.Flatten(_direction).normalized;
        }

        static bool IsAlly(Health h) =>
            h.GetComponent<TheBond.Enemies.EnemyPursuer>() != null || h.GetComponent<HomingMissileProjectile>() != null ||
            h.GetComponent<MissileLauncherAttack>() != null;

        void OnShotDown(Health _) => End("shot", transform.position);

        /// <summary>Detonates the missile now (no damage).</summary>
        public void Detonate() => End("expired", transform.position);

        void End(string reason, Vector3 point)
        {
            if (_done) return;
            _done = true;
            EndReason = reason;
            transform.position = point;
            if (detonationBurst != null)
            {
                ParticleSystem burst = Instantiate(detonationBurst, point, Quaternion.LookRotation(-_direction, Vector3.up));
                var main = burst.main;
                main.stopAction = ParticleSystemStopAction.Destroy;
                burst.Play(true);
            }
            if (detonationSound != CombatSfx.None && Application.isPlaying)
                CombatAudio.PlayDetached(detonationSound, point, detonationVolume);
            if (trails != null)
            {
                foreach (TrailRenderer trail in trails)
                {
                    if (trail == null) continue;
                    trail.transform.SetParent(null, true);
                    trail.emitting = false;
                    trail.autodestruct = true;
                    Destroy(trail.gameObject, trail.time + 0.1f);
                }
            }
            Detonated?.Invoke(this, reason);
            Destroy(gameObject);
        }

        sealed class HitComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
