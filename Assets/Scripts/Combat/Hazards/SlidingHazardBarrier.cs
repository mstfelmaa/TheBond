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
            block.localPosition = Vector3.Lerp(pointA, pointB, k);
            Velocity = (block.position - _lastBlockPos) / dt;
            _lastBlockPos = block.position;
            Crush();
        }

        void Crush()
        {
            if (Time.time < _nextHit) return;
            Health player = HazardTargets.Player;
            if (player == null) return;
            Vector3 local = block.InverseTransformPoint(player.transform.position);
            Vector3 scale = block.lossyScale;
            // Contact test in block space (scale-aware), with the player's radius.
            float hx = blockHalfSize.x + PlayerRadius / Mathf.Max(0.01f, scale.x);
            float hz = blockHalfSize.y + PlayerRadius / Mathf.Max(0.01f, scale.z);
            if (Mathf.Abs(local.x - blockCenter.x) > hx || Mathf.Abs(local.z - blockCenter.y) > hz) return;

            _nextHit = Time.time + hitCooldown;
            if (player.TryDamage(damage, DamageDomain.Physical))
            {
                Hits++;
                if (combatAudio != null) combatAudio.Play(CombatSfx.MetalHit);
            }
            Shove(player.transform);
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
