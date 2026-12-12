using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Industrial crusher barrier that slides smoothly back and forth on a rail between <see cref="PointA"/> and
    /// <see cref="PointB"/> (local offsets along the rail). The moving block is kinematic. When it runs into
    /// the player it deals <see cref="Damage"/> Physical damage (Health.TryDamage, so Dash i-frames are safe) and
    /// shoves them out along the travel direction, at most once per <see cref="HitCooldown"/>.
    /// The shove is stepped in <see cref="KnockbackStep"/> increments and stops before any step that would
    /// leave solid walkable ground (ground ray + NavMesh sample), so it can never throw the player off a
    /// floor edge or bridge. The crush footprint uses the player's real CharacterController radius plus skin,
    /// so contact is found before the solid gate collider depenetrates the player away.
    /// </summary>
    public class SlidingHazardBarrier : MonoBehaviour
    {
        [SerializeField] Transform block;
        [SerializeField] Vector3 pointA = new Vector3(-3f, 0f, 0f);
        [SerializeField] Vector3 pointB = new Vector3(3f, 0f, 0f);
        [SerializeField, Min(0.1f)] float period = 3.2f;
        [Tooltip("Half size of the crushing block on XZ (local), for the contact test.")]
        [SerializeField] Vector2 blockHalfSize = new Vector2(0.6f, 0.9f);
        [Tooltip("Centre of the crushing footprint in block-local XZ (the gate mesh may not be centred on its pivot).")]
        [SerializeField] Vector2 blockCenter = Vector2.zero;
        [SerializeField, Min(0f)] float damage = 15f;
        [SerializeField, Min(0f)] float knockback = 2.2f;
        [SerializeField, Min(0.05f)] float hitCooldown = 0.8f;
        [Tooltip("Knockback is applied in steps of this length; each step must land on walkable ground.")]
        [SerializeField, Min(0.05f)] float knockbackStep = 0.25f;
        [Tooltip("Ground probe: ray cast down from 1 m above the step, this long (finds ground within ~0.6 m below the feet).")]
        [SerializeField, Min(1.05f)] float groundProbeLength = 1.6f;
        [Tooltip("NavMesh.SamplePosition radius each step must pass.")]
        [SerializeField, Min(0.05f)] float navMeshSampleRadius = 0.65f;
        [SerializeField] CombatAudio combatAudio;

        float _phase;
        Vector3 _lastBlockPos;
        float _nextHit;
        readonly RaycastHit[] _groundHits = new RaycastHit[8];
        /// <summary>Fallback footprint radius when the player has no CharacterController.</summary>
        const float PlayerRadius = 0.3f;
        /// <summary>Extra reach beyond the controller's radius + skin, so contact is caught before depenetration.</summary>
        const float ContactMargin = 0.1f;

        public Vector3 PointA => pointA;
        public Vector3 PointB => pointB;
        public float Damage => damage;
        public int Hits { get; private set; }
        /// <summary>Contacts found by the swept test (includes i-frame dodges).</summary>
        public int SweptHits { get; private set; }
        public Transform Block => block;
        public Vector3 BlockPosition => block != null ? block.position : transform.position;
        public Vector3 Velocity { get; private set; }
        public float Knockback => knockback;
        public float KnockbackStep => knockbackStep;
        /// <summary>Distance the last shove actually moved the player (may be cut short at an edge).</summary>
        public float LastKnockbackDistance { get; private set; }
        /// <summary>How many shoves were stopped early because the next step left walkable ground.</summary>
        public int EdgeStops { get; private set; }

        void Awake()
        {
            if (block == null) block = transform.Find("Block");
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (block != null) _lastBlockPos = block.position;
        }

        void Update()
        {
            if (block == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _phase += dt;
            float k = 0.5f - 0.5f * Mathf.Cos(_phase / period * Mathf.PI * 2f); // smooth ease at both ends
            Vector3 lastGatePosition = block.position;
            block.localPosition = Vector3.Lerp(pointA, pointB, k);
            Velocity = (block.position - lastGatePosition) / dt;
            _lastBlockPos = block.position;
            Crush(lastGatePosition);
        }

        void Crush(Vector3 lastGatePosition)
        {
            if (Time.time < _nextHit) return;
            Health player = HazardTargets.Player;
            if (player == null) return;
            Vector3 scale = block.lossyScale;
            // Swept contact test in block space (scale-aware), with the player's radius: the block's travel this
            // frame (lastGatePosition -> now) is the player moving the opposite way relative to the block, so we
            // test that segment against the footprint grown by the player's radius (a capsule-vs-box sweep).
            // A slow frame can never step the gate past the player.
            Vector3 now = block.InverseTransformPoint(player.transform.position);
            Vector3 before = now + block.InverseTransformVector(block.position - lastGatePosition);
            float r = ContactRadius(player.transform);
            float hx = blockHalfSize.x + r / Mathf.Max(0.01f, scale.x);
            float hz = blockHalfSize.y + r / Mathf.Max(0.01f, scale.z);
            if (!SegmentHitsRect(new Vector2(before.x - blockCenter.x, before.z - blockCenter.y),
                                 new Vector2(now.x - blockCenter.x, now.z - blockCenter.y), hx, hz)) return;
            SweptHits++;

            _nextHit = Time.time + hitCooldown;
            if (player.TryDamage(damage, DamageDomain.Physical))
            {
                Hits++;
                if (combatAudio != null) combatAudio.Play(CombatSfx.MetalHit);
            }
            Shove(player.transform);
        }

        /// <summary>Slab test: does the segment a->b touch the axis-aligned rectangle |x| <= hx, |y| <= hy?</summary>
        static bool SegmentHitsRect(Vector2 a, Vector2 b, float hx, float hy)
        {
            float t0 = 0f, t1 = 1f;
            Vector2 d = b - a;
            for (int axis = 0; axis < 2; axis++)
            {
                float p = axis == 0 ? a.x : a.y, v = axis == 0 ? d.x : d.y, h = axis == 0 ? hx : hy;
                if (Mathf.Abs(v) < 1e-6f)
                {
                    if (p < -h || p > h) return false;
                    continue;
                }
                float ta = (-h - p) / v, tb = (h - p) / v;
                if (ta > tb) { float tmp = ta; ta = tb; tb = tmp; }
                t0 = Mathf.Max(t0, ta);
                t1 = Mathf.Min(t1, tb);
                if (t0 > t1) return false;
            }
            return true;
        }

        /// <summary>
        /// The player's footprint radius for the crush test: its CharacterController radius (scaled) plus skin and
        /// a small margin, so the swept test fires before the solid gate collider pushes the controller away.
        /// </summary>
        static float ContactRadius(Transform player)
        {
            var cc = player.GetComponent<CharacterController>();
            if (cc == null) return PlayerRadius;
            Vector3 s = player.lossyScale;
            return Mathf.Max(PlayerRadius, cc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) + cc.skinWidth + ContactMargin);
        }

        void Shove(Transform player)
        {
            LastKnockbackDistance = 0f;
            Vector3 dir = Velocity; dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) { dir = player.position - block.position; dir.y = 0f; }
            if (dir.sqrMagnitude < 0.0001f || knockback <= 0f) return;
            dir.Normalize();
            var cc = player.GetComponent<CharacterController>();
            bool useCc = cc != null && cc.enabled;
            // The capsule's leading edge must stay over ground too, not just its centre.
            float lead = cc != null ? cc.radius * Mathf.Max(Mathf.Abs(player.lossyScale.x), Mathf.Abs(player.lossyScale.z)) : PlayerRadius;
            float moved = 0f;
            while (moved < knockback - 0.0001f)
            {
                float len = Mathf.Min(knockbackStep, knockback - moved);
                Vector3 candidate = player.position + dir * len;
                if (!IsWalkable(candidate, player) || !HasGround(candidate + dir * lead, player)) { EdgeStops++; break; }
                Vector3 from = player.position;
                if (useCc) cc.Move(dir * len);
                else player.position = candidate;
                float step = FlatDistance(from, player.position);
                moved += len;
                LastKnockbackDistance += step;
                if (step < len * 0.2f) break; // blocked by a wall: stop pushing
            }
        }

        static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        /// <summary>
        /// True when <paramref name="candidate"/> (a foot position) has solid ground under it (a ray cast down from
        /// 1 m above, ignoring the player and this barrier) AND lies on the NavMesh (within the sample radius).
        /// </summary>
        public bool IsWalkable(Vector3 candidate, Transform player) =>
            HasGround(candidate, player) && NavMesh.SamplePosition(candidate, out _, navMeshSampleRadius, NavMesh.AllAreas);

        /// <summary>Solid ground under <paramref name="point"/>: a ray down from 1 m above (player and gate ignored).</summary>
        bool HasGround(Vector3 point, Transform player)
        {
            Vector3 origin = point + Vector3.up * 1f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _groundHits, groundProbeLength,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool ground = false;
            for (int i = 0; i < count && !ground; i++)
            {
                Collider c = _groundHits[i].collider;
                if (c == null) continue;
                if (player != null && c.transform.IsChildOf(player)) continue;
                if (c.transform.IsChildOf(transform)) continue; // the gate itself is not floor
                ground = true;
            }
            return ground;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.DrawLine(transform.TransformPoint(pointA), transform.TransformPoint(pointB));
        }
    }
}
