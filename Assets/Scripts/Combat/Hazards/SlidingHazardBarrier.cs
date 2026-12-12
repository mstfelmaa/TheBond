using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Industrial crusher barrier that slides smoothly back and forth on a rail between <see cref="PointA"/> and
    /// <see cref="PointB"/> (local offsets along the rail). The moving block is kinematic. When it runs into
    /// the player it deals <see cref="Damage"/> Physical damage (Health.TryDamage, so Dash i-frames are safe) and
    /// shoves them out along the travel direction, at most once per <see cref="HitCooldown"/>.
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
        [SerializeField] CombatAudio combatAudio;

        float _phase;
        Vector3 _lastBlockPos;
        float _nextHit;
        const float PlayerRadius = 0.3f;

        public Vector3 PointA => pointA;
        public Vector3 PointB => pointB;
        public float Damage => damage;
        public int Hits { get; private set; }
        /// <summary>Contacts found by the swept test (includes i-frame dodges).</summary>
        public int SweptHits { get; private set; }
        public Transform Block => block;
        public Vector3 BlockPosition => block != null ? block.position : transform.position;
        public Vector3 Velocity { get; private set; }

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
            float hx = blockHalfSize.x + PlayerRadius / Mathf.Max(0.01f, scale.x);
            float hz = blockHalfSize.y + PlayerRadius / Mathf.Max(0.01f, scale.z);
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

        void Shove(Transform player)
        {
            Vector3 dir = Velocity; dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) { dir = player.position - block.position; dir.y = 0f; }
            if (dir.sqrMagnitude < 0.0001f) return;
            Vector3 push = dir.normalized * knockback;
            var cc = player.GetComponent<CharacterController>();
            if (cc != null && cc.enabled) cc.Move(push);
            else player.position += push;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.DrawLine(transform.TransformPoint(pointA), transform.TransformPoint(pointB));
        }
    }
}
