using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Red laser bar hazard. Sweep mode: the bar rotates back and forth around the emitter across
    /// <see cref="SweepArc"/>. Timed mode: the bar stays put and cycles off / warning / on.
    /// Touching the live bar deals <see cref="Damage"/> Physical damage (once per <see cref="HitCooldown"/>)
    /// through Health.TryDamage, so a Dash (i-frames, Health.IsInvulnerable) passes straight through.
    /// </summary>
    public class SweepingLaserHazard : MonoBehaviour
    {
        public enum Mode { Sweep, Timed }

        [SerializeField] Mode mode = Mode.Sweep;
        [SerializeField, Min(0.5f)] float length = 8f;
        [SerializeField, Min(0.05f)] float halfWidth = 0.3f;
        [SerializeField, Min(0f)] float damage = 20f;
        [SerializeField, Min(0.05f)] float hitCooldown = 0.75f;
        [SerializeField] float beamHeight = 1f;
        [Header("Emitter model")]
        [Tooltip("Head of the emitter model (ENV_LaserEmitter_1x2 'Head'): it turns with the sweep and the beam leaves its lens along +Z. Empty = beam from the root at beamHeight.")]
        [SerializeField] Transform emitter;
        [SerializeField] float lensOffset = 0.42f;
        [Tooltip("Height of the beam's far end: a head-height emitter angles the beam down through the play space.")]
        [SerializeField] float beamEndHeight = 0.2f;
        [Header("Sweep")]
        [SerializeField, Range(0f, 360f)] float sweepArc = 120f;
        [SerializeField, Min(0.1f)] float sweepPeriod = 4f;
        [Header("Timed")]
        [SerializeField, Min(0f)] float offTime = 1.6f;
        [SerializeField, Min(0f)] float warnTime = 0.6f;
        [SerializeField, Min(0.05f)] float onTime = 1.4f;
        [Header("Visual")]
        [SerializeField] LineRenderer beam;
        [SerializeField] Light glow;
        [SerializeField] Color liveColor = new Color(1f, 0.08f, 0.05f, 1f);
        [SerializeField] Color warnColor = new Color(1f, 0.45f, 0.1f, 0.45f);
        [SerializeField] CombatAudio combatAudio;

        float _nextHit;
        float _phase;
        Quaternion _emitterRest;

        public float Damage => damage;
        public float SweepArc => sweepArc;
        public bool IsLive { get; private set; }
        public bool IsWarning { get; private set; }
        public Vector3 BeamStart { get; private set; }
        public Vector3 BeamEnd { get; private set; }
        public int Hits { get; private set; }
        public int BlockedByIFrames { get; private set; }

        /// <summary>Switches mode at runtime (also used by tests).</summary>
        public void SetMode(Mode m) { mode = m; _phase = 0f; }

        void Awake()
        {
            if (beam == null) beam = GetComponentInChildren<LineRenderer>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (emitter != null) _emitterRest = emitter.localRotation;
        }

        public Transform Emitter => emitter;

        void Update()
        {
            _phase += Time.deltaTime;
            float yaw = 0f;
            if (mode == Mode.Sweep)
            {
                IsLive = true; IsWarning = false;
                yaw = sweepArc * 0.5f * Mathf.Sin(_phase / sweepPeriod * Mathf.PI * 2f);
            }
            else
            {
                float cycle = offTime + warnTime + onTime;
                float t = cycle > 0f ? _phase % cycle : 0f;
                bool wasLive = IsLive;
                IsWarning = t >= offTime && t < offTime + warnTime;
                IsLive = t >= offTime + warnTime;
                if (IsLive && !wasLive && combatAudio != null) combatAudio.Play(CombatSfx.DigitalZap);
            }

            Vector3 dir = transform.rotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            if (emitter != null)
            {
                emitter.localRotation = _emitterRest * Quaternion.Euler(0f, yaw, 0f);
                Vector3 fwd = emitter.forward; fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.0001f) dir = fwd.normalized;
                BeamStart = emitter.position + dir * lensOffset;
                BeamEnd = new Vector3(BeamStart.x, transform.position.y + beamEndHeight, BeamStart.z) + dir * length;
            }
            else
            {
                BeamStart = transform.position + Vector3.up * beamHeight;
                BeamEnd = BeamStart + dir * length;
            }
            DrawBeam();
            if (IsLive) TryHit();
        }

        void DrawBeam()
        {
            if (beam == null) return;
            beam.enabled = IsLive || IsWarning;
            if (!beam.enabled) { if (glow != null) glow.enabled = false; return; }
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            beam.SetPosition(0, BeamStart);
            beam.SetPosition(1, BeamEnd);
            Color c = IsLive ? liveColor : warnColor;
            beam.startColor = beam.endColor = c;
            beam.widthMultiplier = IsLive ? halfWidth * (0.9f + 0.2f * Mathf.Sin(Time.time * 45f)) : halfWidth * 0.3f;
            if (glow != null) { glow.enabled = true; glow.color = c; glow.transform.position = (BeamStart + BeamEnd) * 0.5f; }
        }

        void TryHit()
        {
            if (Time.time < _nextHit) return;
            Health player = HazardTargets.Player;
            if (player == null) return;
            if (HazardTargets.FlatDistanceToSegment(player.transform.position, BeamStart, BeamEnd) > halfWidth + 0.3f) return; // + player radius
            if (player.TryDamage(damage, DamageDomain.Physical))
            {
                Hits++;
                _nextHit = Time.time + hitCooldown;
                if (combatAudio != null) combatAudio.Play(CombatSfx.MetalHit);
            }
            else if (player.IsInvulnerable) BlockedByIFrames++;
        }
    }
}
