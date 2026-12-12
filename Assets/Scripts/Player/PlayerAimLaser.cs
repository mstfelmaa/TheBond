using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Thin laser sight from the muzzle toward the aim point, clamped at the first solid, non-trigger
    /// collider. Like the player's shots it ignores the player and (by default) actors of the other domain.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    [DefaultExecutionOrder(100)] // after PlayerWalkBob moves the gun in LateUpdate, so the beam starts at the final muzzle
    public class PlayerAimLaser : MonoBehaviour
    {
        [SerializeField] private Transform muzzle;
        [SerializeField] private PlayerAim aim;
        [SerializeField] private Health health;
        [SerializeField] private LineRenderer line;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;
        [SerializeField, Min(0.5f)] private float maxDistance = 25f;
        [SerializeField] private bool passThroughOtherDomain = true;
        [SerializeField] private LayerMask mask = ~0;
        [Tooltip("Beams shorter than this (e.g. muzzle pressed into a wall) are hidden.")]
        [SerializeField, Min(0f)] private float minVisibleLength = 0.05f;

        private readonly RaycastHit[] hits = new RaycastHit[16];

        public Vector3 EndPoint { get; private set; }
        public Collider HitCollider { get; private set; }

        private void Awake()
        {
            if (line == null) line = GetComponent<LineRenderer>();
            if (aim == null) aim = GetComponentInParent<PlayerAim>();
            if (health == null) health = GetComponentInParent<Health>();
            line.positionCount = 2;
            line.useWorldSpace = true;
        }

        private void LateUpdate()
        {
            bool visible = muzzle != null && (health == null || !health.IsDead);
            line.enabled = visible;
            if (!visible) return;

            Vector3 origin = muzzle.position;
            Vector3 dir = muzzle.forward;
            if (aim != null)
            {
                Vector3 to = aim.AimPoint - origin;
                to.y = 0f;
                dir = to.sqrMagnitude > 1f ? to.normalized : aim.AimDirection;
            }

            float length = maxDistance;
            HitCollider = null;
            Transform owner = transform.root;

            // If the muzzle is already inside/behind something (hugging a wall), the ray would start
            // inside it and miss it; check body centre -> muzzle first and collapse the beam.
            Vector3 body = new Vector3(owner.position.x, origin.y, owner.position.z);
            Vector3 toMuzzle = origin - body;
            int pre = Physics.RaycastNonAlloc(body, toMuzzle.normalized, hits, toMuzzle.magnitude, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < pre; i++)
            {
                if (IsBlocking(hits[i].collider, owner)) { length = 0f; HitCollider = hits[i].collider; break; }
            }

            int count = length > 0f ? Physics.RaycastNonAlloc(origin, dir, hits, maxDistance, mask, QueryTriggerInteraction.Ignore) : 0;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = hits[i];
                if (h.distance >= length || !IsBlocking(h.collider, owner)) continue;
                length = h.distance;
                HitCollider = h.collider;
            }

            EndPoint = origin + dir * length;
            line.SetPosition(0, origin); // always the live muzzle tip: no detached gap
            line.SetPosition(1, EndPoint);
            line.enabled = length > minVisibleLength; // collapsed against a hugged wall: hide instead of drawing a stray dot
        }

        private bool IsBlocking(Collider c, Transform owner)
        {
            if (c == null || c.transform.root == owner) return false;
            if (!passThroughOtherDomain) return true;
            Health target = c.GetComponentInParent<Health>();
            return target == null || target.Domain == domain;
        }
    }
}
