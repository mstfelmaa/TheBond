using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Enemies
{
    /// <summary>
    /// Moves an enemy towards a configurable target Transform on the XZ plane and
    /// stops at <see cref="StoppingDistance"/>. Physical enemies target the player,
    /// digital enemies target the partner. Disable the component to stop it acting.
    /// Enemies keep a little space from each other and slide/steer around solid scenery
    /// (non-trigger colliders that are not actors with Health), such as crates or racks.
    /// If a <see cref="NavMeshAgent"/> is attached and the enemy stands on a baked NavMesh, the agent
    /// does the path-finding instead (corridors, cover); without a NavMesh the agent stays disabled and
    /// the built-in steering above is used, so scenes without a bake keep working unchanged.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyPursuer : MonoBehaviour
    {
        [Tooltip("What this enemy chases. Physical enemy: player. Digital enemy: partner.")]
        [SerializeField] Transform target;

        [SerializeField, Min(0f)] float moveSpeed = 3.5f;

        [Tooltip("Flat distance to the target at which the enemy stops and is considered in range.")]
        [SerializeField, Min(0f)] float stoppingDistance = 1.3f;

        [SerializeField, Min(0f)] float turnSpeed = 540f;

        [Header("Spacing")]
        [Tooltip("Other enemies closer than this push each other apart. 0 disables separation.")]
        [SerializeField, Min(0f)] float separationRadius = 1.1f;

        [Tooltip("Speed of the push-apart at full overlap.")]
        [SerializeField, Min(0f)] float separationSpeed = 2.5f;
        [Tooltip("Below this speed (m/s) a crowd-separation nudge is skipped, so a holding enemy stands still instead of drifting/sliding in Idle.")]
        [SerializeField, Min(0f)] float idleDriftDeadzone = 0.6f;

        [Header("Cover avoidance")]
        [Tooltip("Radius of the body used for obstacle checks.")]
        [SerializeField, Min(0.05f)] float bodyRadius = 0.45f;

        [Tooltip("Height above the pivot of the obstacle check (keeps the floor out of it).")]
        [SerializeField, Min(0f)] float probeHeight = 0.8f;

        [Tooltip("How far ahead obstacles start bending the path. 0 = only slide on contact.")]
        [SerializeField, Min(0f)] float lookAhead = 1.2f;

        [Header("Standoff (ranged units)")]
        [Tooltip("If the target gets closer than this, back away from it. 0 disables (melee units).")]
        [SerializeField, Min(0f)] float retreatDistance = 0f;
        [Tooltip("Backing-away speed as a fraction of move speed.")]
        [SerializeField, Range(0f, 1f)] float retreatSpeedFactor = 0.6f;

        [Header("NavMesh (optional)")]
        [Tooltip("Optional. Used only when the enemy starts on a baked NavMesh; keep it disabled on the prefab.")]
        [SerializeField] NavMeshAgent agent;
        [Tooltip("How far from the enemy a NavMesh may be to count as 'on the NavMesh'.")]
        [SerializeField, Min(0.1f)] float navMeshSampleDistance = 1f;
        [Tooltip("Seconds between destination updates while the target moves.")]
        [SerializeField, Min(0f)] float repathInterval = 0.15f;
        float _nextRepath;
        Vector3 _lastPosition;
        bool _warped;
        float _actualSpeed;

        static readonly List<EnemyPursuer> Active = new List<EnemyPursuer>();
        const float Skin = 0.02f;
        const float CastInset = 0.05f;
        readonly RaycastHit[] _hits = new RaycastHit[16];
        float _avoidSide = 1f;
        float _avoidCommitUntil = -1f;
        const float AvoidCommitTime = 0.6f;

        public Transform Target => target;
        public float StoppingDistance => stoppingDistance;

        /// <summary>True while a target exists and is within stopping distance.</summary>
        public bool IsInRange =>
            target != null && FlatMotion.FlatDistance(transform.position, target.position) <= stoppingDistance + 0.05f;

        public void SetTarget(Transform newTarget) => target = newTarget;

        public float MoveSpeed => moveSpeed;

        float _slowMultiplier = 1f;
        float _slowUntil = -1f;

        /// <summary>Move speed after any active slow.</summary>
        public float CurrentSpeed => Time.time < _slowUntil ? moveSpeed * _slowMultiplier : moveSpeed;
        public bool IsSlowed => Time.time < _slowUntil;

        /// <summary>Slows movement to <paramref name="multiplier"/> x for <paramref name="duration"/> seconds (strongest wins).</summary>
        public void ApplySlow(float multiplier, float duration)
        {
            multiplier = Mathf.Clamp01(multiplier);
            if (IsSlowed && multiplier > _slowMultiplier && Time.time + duration <= _slowUntil) return;
            _slowMultiplier = IsSlowed ? Mathf.Min(_slowMultiplier, multiplier) : multiplier;
            _slowUntil = Mathf.Max(_slowUntil, Time.time + duration);
        }

        /// <summary>Instantly moves the enemy (blink/teleport), keeping the NavMeshAgent consistent.</summary>
        /// <summary>
        /// Real flat speed of this enemy (m/s), measured from its actual displacement each frame
        /// (NavMeshAgent or built-in steering alike). Teleports/warps never count as movement.
        /// Animation drivers use this so feet only move when the body really moves.
        /// </summary>
        public float ActualSpeed => _actualSpeed;
        /// <summary>True while the enemy is really travelling (ActualSpeed above a small threshold).</summary>
        public bool IsMoving => _actualSpeed > 0.15f;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 p = transform.position;
            if (dt > 0f)
            {
                Vector3 d = p - _lastPosition; d.y = 0f;
                float raw = _warped ? 0f : d.magnitude / dt;
                if (UsingNavMesh) raw = Mathf.Min(raw, agent.velocity.magnitude + 0.75f); // ignore depenetration pops
                _actualSpeed = raw;
            }
            _warped = false;
            _lastPosition = p;
        }

        public void Teleport(Vector3 position)
        {
            _warped = true;
            if (UsingNavMesh) agent.Warp(position);
            else transform.position = position;
        }
        public float RetreatDistance => retreatDistance;

        /// <summary>True when movement is driven by the NavMeshAgent (a NavMesh was found).</summary>
        public bool UsingNavMesh => agent != null && agent.enabled && agent.isOnNavMesh;

        void Awake()
        {
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            // Never let an agent start enabled off a NavMesh: Unity would log an error for it.
            if (agent != null) agent.enabled = false;
        }

        void OnEnable()
        {
            _lastPosition = transform.position;
            _actualSpeed = 0f;
            Active.Add(this);
            TryEnableAgent();
        }

        void OnDisable()
        {
            Active.Remove(this);
            // Death (EnemyDeathHandler disables behaviours) and pausing both end here: stop cleanly.
            if (agent != null && agent.enabled)
            {
                if (agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }
                agent.enabled = false;
            }
        }

        void TryEnableAgent()
        {
            if (agent == null)
                return;
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, navMeshSampleDistance, agent.areaMask))
                return; // no NavMesh here: keep the built-in steering
            agent.speed = moveSpeed;
            agent.angularSpeed = turnSpeed;
            agent.stoppingDistance = stoppingDistance;
            agent.radius = bodyRadius;
            agent.updateRotation = false; // we face the target ourselves
            agent.autoBraking = true;
            agent.enabled = true;
            if (agent.isOnNavMesh)
                agent.Warp(hit.position);
            else
                agent.enabled = false;
            _nextRepath = 0f;
        }

        readonly OffMapGuard _offMap = new OffMapGuard();

        /// <summary>Last grounded position this enemy stood on (off-map recovery point).</summary>
        public Vector3 LastSafePosition => _offMap.LastSafePosition;
        /// <summary>How many times this enemy was warped back after falling / drifting off the map.</summary>
        public int OffMapRecoveries => _offMap.Recoveries;

        void Update()
        {
            // Off-map watchdog: below y -1, or off the NavMesh with no floor under it -> back to safe ground.
            _offMap.Tick(transform, this);

            if (target == null || !target.gameObject.activeInHierarchy)
            {
                if (UsingNavMesh) agent.isStopped = true;
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            Vector3 toTarget = FlatMotion.Flatten(target.position - transform.position);
            float distance = toTarget.magnitude;

            if (UsingNavMesh)
            {
                UpdateAgent(toTarget, distance);
                FlatMotion.FaceDirection(transform, toTarget, turnSpeed, dt);
                return;
            }

            Vector3 velocity = Vector3.zero;
            if (retreatDistance > 0f && distance < retreatDistance && distance > 0.0001f)
            {
                velocity = SteerAroundCover(-toTarget / distance) * (CurrentSpeed * retreatSpeedFactor);
            }
            else if (distance > stoppingDistance && distance > 0.0001f)
            {
                Vector3 direction = SteerAroundCover(toTarget / distance);
                // Never overshoot the stopping distance in one frame.
                float speed = Mathf.Min(CurrentSpeed, (distance - stoppingDistance) / dt);
                velocity = direction * speed;
            }

            Vector3 separation = Separation();
            if (distance > 0.0001f && distance <= stoppingDistance + 0.25f)
            {
                // Near the target, spread sideways or outwards only: never get pushed inside stopping distance.
                Vector3 towardTarget = toTarget / distance;
                float inward = Vector3.Dot(separation, towardTarget);
                if (inward > 0f)
                    separation -= towardTarget * inward;
            }
            velocity += separation * separationSpeed;
            float maxSpeed = CurrentSpeed + separationSpeed;
            if (velocity.sqrMagnitude > maxSpeed * maxSpeed)
                velocity = velocity.normalized * maxSpeed;

            // Holding position (no pursuit/retreat): ignore a weak separation nudge so the body does not
            // creep sideways while the animator idles (that read as sliding).
            bool holding = distance <= stoppingDistance && !(retreatDistance > 0f && distance < retreatDistance);
            if (holding && velocity.magnitude < idleDriftDeadzone)
                velocity = Vector3.zero;
            if (velocity.sqrMagnitude > 0.000001f)
                transform.position += Slide(velocity * dt);

            FlatMotion.FaceDirection(transform, toTarget, turnSpeed, dt);
        }

        void UpdateAgent(Vector3 toTarget, float distance)
        {
            agent.speed = CurrentSpeed;
            agent.stoppingDistance = stoppingDistance;
            if (retreatDistance > 0f && distance < retreatDistance && distance > 0.0001f)
            {
                agent.speed = CurrentSpeed * retreatSpeedFactor;
                agent.stoppingDistance = 0f;
                Vector3 away = transform.position - toTarget / distance * (retreatDistance - distance + 1f);
                if (Time.time >= _nextRepath && NavMesh.SamplePosition(away, out NavMeshHit hit, 2f, agent.areaMask))
                {
                    agent.SetDestination(hit.position);
                    _nextRepath = Time.time + repathInterval;
                }
                agent.isStopped = false;
                return;
            }
            if (distance <= stoppingDistance)
            {
                agent.isStopped = true;
                agent.ResetPath();
                return;
            }
            agent.isStopped = false;
            if (Time.time >= _nextRepath || !agent.hasPath)
            {
                agent.SetDestination(target.position);
                _nextRepath = Time.time + repathInterval;
            }
        }

        /// <summary>Sum of push-away vectors from nearby enemies, each 0..1 by overlap.</summary>
        Vector3 Separation()
        {
            if (separationRadius <= 0f)
                return Vector3.zero;

            Vector3 push = Vector3.zero;
            Vector3 position = transform.position;
            for (int i = 0; i < Active.Count; i++)
            {
                EnemyPursuer other = Active[i];
                if (other == this)
                    continue;
                Vector3 away = FlatMotion.Flatten(position - other.transform.position);
                float d = away.magnitude;
                if (d >= separationRadius)
                    continue;
                if (d < 0.001f) // exactly stacked: split them deterministically
                    away = Quaternion.Euler(0f, (GetInstanceID() & 0xff) * 1.40625f, 0f) * Vector3.forward;
                else
                    away /= d;
                push += away * (1f - d / separationRadius);
            }
            return push.sqrMagnitude > 1f ? push.normalized : push;
        }

        /// <summary>If cover is ahead, bend the direction along its surface towards the side nearer the target.</summary>
        Vector3 SteerAroundCover(Vector3 direction)
        {
            if (lookAhead <= 0f || !CastCover(direction, lookAhead, out RaycastHit hit))
                return direction;

            Vector3 normal = FlatMotion.Flatten(hit.normal).normalized;
            if (normal.sqrMagnitude < 0.0001f)
                return direction;

            Vector3 tangent = FlatMotion.Flatten(direction - Vector3.Dot(direction, normal) * normal);
            // Pick a side once and commit to it for a moment, so a head-on approach cannot dither
            // left/right against the obstacle.
            Vector3 side = Vector3.Cross(Vector3.up, normal);
            if (Time.time >= _avoidCommitUntil)
            {
                if (tangent.sqrMagnitude >= 0.04f)
                    _avoidSide = Mathf.Sign(Vector3.Dot(tangent, side));
                else if (_avoidCommitUntil < 0f)
                    _avoidSide = (GetInstanceID() & 1) == 0 ? 1f : -1f;
            }
            _avoidCommitUntil = Time.time + AvoidCommitTime;
            tangent = side * _avoidSide;

            // Blend more strongly towards the tangent the closer the obstacle is.
            float closeness = 1f - Mathf.Clamp01(hit.distance / lookAhead);
            return Vector3.Slerp(direction, tangent.normalized, Mathf.Lerp(0.35f, 1f, closeness)).normalized;
        }

        /// <summary>Moves as far as possible along <paramref name="move"/>, sliding along blocking surfaces.</summary>
        Vector3 Slide(Vector3 move)
        {
            Vector3 total = Vector3.zero;
            Vector3 remaining = FlatMotion.Flatten(move);
            for (int iteration = 0; iteration < 3; iteration++)
            {
                float length = remaining.magnitude;
                if (length < 0.0001f)
                    break;
                Vector3 direction = remaining / length;
                if (!CastCover(direction, length + Skin, out RaycastHit hit, transform.position + total))
                {
                    total += remaining;
                    break;
                }

                float allowed = Mathf.Max(0f, hit.distance - CastInset - Skin);
                total += direction * allowed;
                Vector3 normal = FlatMotion.Flatten(hit.normal).normalized;
                Vector3 leftover = direction * (length - allowed);
                remaining = FlatMotion.Flatten(leftover - Vector3.Dot(leftover, normal) * normal);
            }
            return total;
        }

        bool CastCover(Vector3 direction, float distance, out RaycastHit nearest) =>
            CastCover(direction, distance, out nearest, transform.position);

        bool CastCover(Vector3 direction, float distance, out RaycastHit nearest, Vector3 from)
        {
            nearest = default;
            Vector3 origin = from + Vector3.up * probeHeight;
            // Cast slightly thinner than the body so a surface we are already touching does not
            // block sliding along it; only surfaces we move into count.
            float castRadius = Mathf.Max(0.05f, bodyRadius - CastInset);
            origin -= direction * CastInset;
            distance += CastInset;
            int count = Physics.SphereCastNonAlloc(origin, castRadius, direction, _hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                Collider c = hit.collider;
                if (c == null || c.transform.IsChildOf(transform))
                    continue;
                if (hit.distance <= 0f && hit.point == Vector3.zero) // started inside: ignore
                    continue;
                if (Vector3.Dot(FlatMotion.Flatten(hit.normal), direction) > -0.05f) // parallel or moving away
                    continue;
                if (c.GetComponentInParent<Health>() != null) // actors are handled by separation/stopping
                    continue;
                if (hit.distance < best)
                {
                    best = hit.distance;
                    nearest = hit;
                    found = true;
                }
            }
            return found;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.1f);
            Gizmos.DrawWireSphere(transform.position, stoppingDistance);
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, separationRadius);
        }
    }
}
