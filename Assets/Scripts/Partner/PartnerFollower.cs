using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// Keeps the digital partner near a configurable follow target (the player, or a test fixture).
    /// Movement is on the XZ plane only. If the partner falls too far behind it snaps back,
    /// so it always stays available in the arena.
    /// </summary>
    [DisallowMultipleComponent]
    public class PartnerFollower : MonoBehaviour
    {
        [Tooltip("Who the partner follows. Assign the player root Transform (or a test fixture).")]
        [SerializeField] Transform followTarget;

        [Tooltip("Where the partner wants to stand relative to the follow target, in world XZ (camera is fixed).")]
        [SerializeField] Vector3 followOffset = new Vector3(-1.5f, 0f, -1f);

        [Tooltip("Distance from the anchor point at which the partner stops moving.")]
        [SerializeField, Min(0f)] float arriveDistance = 0.3f;

        [SerializeField, Min(0f)] float moveSpeed = 6f;

        [Tooltip("Beyond this distance from the anchor the partner uses catchUpSpeed.")]
        [SerializeField, Min(0f)] float catchUpDistance = 5f;

        [SerializeField, Min(0f)] float catchUpSpeed = 11f;

        [Tooltip("Beyond this distance the partner snaps to the anchor. 0 disables snapping.")]
        [SerializeField, Min(0f)] float teleportDistance = 18f;

        [SerializeField, Min(0f)] float turnSpeed = 720f;

        [Tooltip("Pull the anchor back in front of solid scenery (non-trigger colliders that are not actors) between the follow target and the offset point, so the partner never stands inside or behind a wall.")]
        [SerializeField] bool keepAnchorInFrontOfWalls = true;

        [Tooltip("Gap kept between the anchor and a blocking wall.")]
        [SerializeField, Min(0f)] float wallClearance = 0.5f;

        [Tooltip("Height above the follow target's pivot used for the wall check.")]
        [SerializeField, Min(0f)] float wallCheckHeight = 1f;

        readonly RaycastHit[] _wallHits = new RaycastHit[16];

        /// <summary>Optional point of interest to face (set by the auto-attack). Null faces movement / the player's direction.</summary>
        public Transform LookTarget { get; set; }

        public Transform FollowTarget => followTarget;

        public void SetFollowTarget(Transform target) => followTarget = target;

        /// <summary>The XZ point the partner is trying to reach (keeps the partner's own height).</summary>
        public Vector3 AnchorPosition
        {
            get
            {
                Vector3 anchor = followTarget.position + followOffset;
                if (keepAnchorInFrontOfWalls)
                    anchor = ClampAnchorToWalls(anchor);
                anchor.y = transform.position.y;
                return anchor;
            }
        }

        Vector3 ClampAnchorToWalls(Vector3 anchor)
        {
            Vector3 origin = followTarget.position + Vector3.up * wallCheckHeight;
            Vector3 delta = FlatMotion.Flatten(anchor - followTarget.position);
            float length = delta.magnitude;
            if (length < 0.0001f)
                return anchor;

            Vector3 direction = delta / length;
            float reach = length + wallClearance;
            int count = Physics.RaycastNonAlloc(origin, direction, _wallHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = reach;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _wallHits[i].collider;
                if (hit.transform.IsChildOf(followTarget) || hit.transform.IsChildOf(transform))
                    continue;
                if (hit.GetComponentInParent<Health>() != null)
                    continue; // actors (player, partner, enemies) never block the follow point
                nearest = Mathf.Min(nearest, _wallHits[i].distance);
            }

            if (nearest >= reach)
                return anchor;
            float allowed = Mathf.Max(0f, nearest - wallClearance);
            return followTarget.position + direction * Mathf.Min(length, allowed);
        }

        void Update()
        {
            if (followTarget == null)
                return;

            float dt = Time.deltaTime;
            Vector3 anchor = AnchorPosition;
            float distance = FlatMotion.FlatDistance(transform.position, anchor);

            if (teleportDistance > 0f && distance > teleportDistance)
            {
                transform.position = anchor;
                distance = 0f;
            }

            Vector3 before = transform.position;
            float speed = distance > catchUpDistance ? catchUpSpeed : moveSpeed;
            FlatMotion.StepTowards(transform, anchor, speed, arriveDistance, dt);
            Vector3 moved = transform.position - before;

            Vector3 facing;
            if (LookTarget != null)
                facing = LookTarget.position - transform.position;
            else if (FlatMotion.Flatten(moved).sqrMagnitude > 0.000001f)
                facing = moved;
            else
                facing = followTarget.forward;

            FlatMotion.FaceDirection(transform, facing, turnSpeed, dt);
        }

        void OnDrawGizmosSelected()
        {
            if (followTarget == null)
                return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(followTarget.position + followOffset, arriveDistance);
        }
    }
}
