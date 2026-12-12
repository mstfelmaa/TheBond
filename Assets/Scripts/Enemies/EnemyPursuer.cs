using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Moves an enemy towards a configurable target Transform on the XZ plane and
    /// stops at <see cref="StoppingDistance"/>. Physical enemies target the player,
    /// digital enemies target the partner. Disable the component to stop it acting.
    /// Enemies keep a little space from each other and slide/steer around solid scenery
    /// (non-trigger colliders that are not actors with Health), such as crates or racks.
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

        [Header("Cover avoidance")]
        [Tooltip("Radius of the body used for obstacle checks.")]
        [SerializeField, Min(0.05f)] float bodyRadius = 0.45f;

        [Tooltip("Height above the pivot of the obstacle check (keeps the floor out of it).")]
        [SerializeField, Min(0f)] float probeHeight = 0.8f;

        [Tooltip("How far ahead obstacles start bending the path. 0 = only slide on contact.")]
        [SerializeField, Min(0f)] float lookAhead = 1.2f;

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

        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);

        void Update()
        {
            if (target == null || !target.gameObject.activeInHierarchy)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            Vector3 toTarget = FlatMotion.Flatten(target.position - transform.position);
            float distance = toTarget.magnitude;

            Vector3 velocity = Vector3.zero;
            if (distance > stoppingDistance && distance > 0.0001f)
            {
                Vector3 direction = SteerAroundCover(toTarget / distance);
                // Never overshoot the stopping distance in one frame.
                float speed = Mathf.Min(moveSpeed, (distance - stoppingDistance) / dt);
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
            float maxSpeed = moveSpeed + separationSpeed;
            if (velocity.sqrMagnitude > maxSpeed * maxSpeed)
                velocity = velocity.normalized * maxSpeed;

            if (velocity.sqrMagnitude > 0.000001f)
                transform.position += Slide(velocity * dt);

            FlatMotion.FaceDirection(transform, toTarget, turnSpeed, dt);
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
