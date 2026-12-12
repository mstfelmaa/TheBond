using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Lightweight procedural life for a visual child (the "Model" object of an actor prefab).
    /// Hover: smooth sine float with a little sway (digital partner and digital enemies).
    /// MechanicalBob: heavy stepping bob and roll that only plays while the actor moves (physical enemy).
    /// HoverLean: subtle heavy float that leans forward into movement and rolls slightly (static heavy mech).
    /// MechStomp: heavy mech gait whose steps are driven by real distance travelled (one footfall every
    /// half stride): the chassis drops and thuds on each footfall, rolls onto the planted leg, twists and
    /// pitches forward with speed. Standing still = no steps, so the mech never ice-skates.
    /// DigitalOrbit: hovering digital body that banks into its travel direction and turns, pitches forward,
    /// drifts on a small orbit and pulses faster and larger the quicker it moves.
    /// Only this transform's local pose changes; the actor root, colliders and gameplay are untouched.
    /// </summary>
    [DisallowMultipleComponent]
    public class ProceduralModelMotion : MonoBehaviour
    {
        public enum Mode { Hover, MechanicalBob, HoverLean, MechStomp, DigitalOrbit } // append only: prefabs store ints

        [SerializeField] Mode mode = Mode.Hover;
        [Tooltip("Hover: float amplitude. Bob: step height.")]
        [SerializeField, Min(0f)] float amplitude = 0.08f;
        [Tooltip("Hover: cycles per second. Bob: steps per second at full speed.")]
        [SerializeField, Min(0f)] float frequency = 0.9f;
        [Tooltip("Hover: constant lift above the base pose.")]
        [SerializeField] float baseLift = 0.05f;
        [Tooltip("Hover: yaw sway in degrees. Bob: side roll in degrees.")]
        [SerializeField, Min(0f)] float swayDegrees = 4f;
        [Tooltip("Bob: actor speed (m/s) at which the bob reaches full strength.")]
        [SerializeField, Min(0.01f)] float fullSpeed = 3f;
        [Tooltip("HoverLean: forward pitch in degrees at full speed.")]
        [SerializeField, Min(0f)] float leanDegrees = 6f;

        [Header("MechStomp")]
        [Tooltip("MechStomp: metres travelled per full stride (two footfalls).")]
        [SerializeField, Min(0.1f)] float strideLength = 1.8f;
        [Tooltip("MechStomp: extra downward thud right after each footfall.")]
        [SerializeField, Min(0f)] float stompDrop = 0.06f;
        [Tooltip("MechStomp: yaw twist of the chassis per stride, degrees.")]
        [SerializeField, Min(0f)] float twistDegrees = 3f;

        [Header("DigitalOrbit")]
        [Tooltip("DigitalOrbit: max bank (roll) into turns and sideways travel, degrees.")]
        [SerializeField, Min(0f)] float bankDegrees = 18f;
        [Tooltip("DigitalOrbit: radius of the small orbital drift at full speed, metres.")]
        [SerializeField, Min(0f)] float orbitRadius = 0.12f;
        [Tooltip("DigitalOrbit: scale pulse amount at full speed.")]
        [SerializeField, Range(0f, 0.4f)] float pulseAmount = 0.08f;

        [Header("Hit punch")]
        [Tooltip("Squash applied at the start of a punch (x/z grow, y shrinks by this fraction).")]
        [SerializeField, Range(0f, 0.3f)] float punchSquash = 0.1f;

        Vector3 _basePosition;
        Vector3 _baseScale;
        Vector3 _punchOffset;     // local-space offset at the start of the current punch
        float _punchStart = -1f;
        float _punchDuration = 0.12f;
        Quaternion _baseRotation;
        Vector3 _lastRootPosition;
        float _phase;
        float _strength;

        public float CurrentOffset { get; private set; }
        public Mode CurrentMode => mode;
        /// <summary>0..1 how much the movement-driven motion is playing (follows real root speed).</summary>
        public float Strength => _strength;
        /// <summary>Real flat speed of the actor root this frame, m/s.</summary>
        public float RootSpeed { get; private set; }
        /// <summary>MechStomp: footfalls so far (one per half stride of real travel).</summary>
        public int Footfalls { get; private set; }
        /// <summary>MechStomp: total real distance travelled, metres.</summary>
        public float TravelDistance { get; private set; }
        /// <summary>Current chassis pitch / roll (MechStomp, DigitalOrbit), degrees.</summary>
        public float PitchDegrees { get; private set; }
        public float RollDegrees { get; private set; }
        /// <summary>DigitalOrbit: current uniform scale pulse factor (1 = rest).</summary>
        public float PulseScale { get; private set; } = 1f;
        Vector3 _lastForward;
        float _bank;
        float _stompPhase;
        float _thud;

        void Awake()
        {
            _basePosition = transform.localPosition;
            _baseRotation = transform.localRotation;
            _baseScale = transform.localScale;
            _phase = (transform.GetInstanceID() & 0xff) / 255f * Mathf.PI * 2f; // desync copies
        }

        void OnEnable()
        {
            _lastRootPosition = Root.position;
            _lastForward = Root.forward;
        }

        void OnDisable()
        {
            transform.localPosition = _basePosition;
            transform.localRotation = _baseRotation;
            transform.localScale = _baseScale;
        }

        /// <summary>
        /// Brief visual recoil: the model is knocked <paramref name="distance"/> metres along the world
        /// direction, squashes a little, and springs back over <paramref name="duration"/> seconds.
        /// Only the visual child moves; the actor root and its collider stay put.
        /// </summary>
        public void Punch(Vector3 worldDirection, float distance, float duration)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f) worldDirection = -Root.forward;
            Vector3 local = transform.parent != null
                ? transform.parent.InverseTransformDirection(worldDirection.normalized)
                : worldDirection.normalized;
            _punchOffset = local * distance;
            _punchDuration = Mathf.Max(0.01f, duration);
            _punchStart = Time.time;
        }

        /// <summary>How far the punch currently displaces the model (0 when at rest).</summary>
        public float PunchAmount => PunchWeight() * _punchOffset.magnitude;

        float PunchWeight()
        {
            if (_punchStart < 0f) return 0f;
            float t = (Time.time - _punchStart) / _punchDuration;
            if (t >= 1f) return 0f;
            float u = 1f - t;
            return u * u; // ease-out spring back
        }

        void ApplyPunch(float uniformScale = 1f)
        {
            float w = PunchWeight();
            transform.localPosition += _punchOffset * w;
            float squash = punchSquash * w;
            transform.localScale = Vector3.Scale(_baseScale * uniformScale, new Vector3(1f + squash, 1f - squash, 1f + squash));
        }

        Transform Root => transform.parent != null ? transform.parent : transform;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (mode == Mode.Hover)
            {
                _phase += dt * frequency * Mathf.PI * 2f;
                CurrentOffset = baseLift + amplitude * Mathf.Sin(_phase);
                transform.localPosition = _basePosition + Vector3.up * CurrentOffset;
                transform.localRotation = _baseRotation * Quaternion.Euler(0f, swayDegrees * Mathf.Sin(_phase * 0.5f), 0f);
                ApplyPunch();
                return;
            }

            Vector3 rootPosition = Root.position;
            Vector3 moved = rootPosition - _lastRootPosition;
            moved.y = 0f;
            _lastRootPosition = rootPosition;
            if (moved.magnitude > 20f * dt + 0.5f) moved = Vector3.zero; // teleport/warp: not walking
            float speed = moved.magnitude / dt;
            RootSpeed = speed;
            float target = Mathf.Clamp01(speed / fullSpeed);

            if (mode == Mode.MechStomp) { MechStomp(moved, speed, dt); return; }
            if (mode == Mode.DigitalOrbit) { DigitalOrbit(moved, speed, dt); return; }

            _strength = Mathf.MoveTowards(_strength, target, dt * (mode == Mode.HoverLean ? 3f : 6f));

            if (mode == Mode.HoverLean)
            {
                _phase += dt * frequency * Mathf.PI * 2f;
                CurrentOffset = baseLift + amplitude * Mathf.Sin(_phase);
                transform.localPosition = _basePosition + Vector3.up * CurrentOffset;
                float roll = swayDegrees * Mathf.Sin(_phase * 0.5f) * (0.4f + 0.6f * _strength);
                transform.localRotation = _baseRotation * Quaternion.Euler(leanDegrees * _strength, 0f, roll);
                ApplyPunch();
                return;
            }
            if (_strength > 0.001f)
                _phase += dt * frequency * Mathf.PI * 2f * Mathf.Max(0.4f, _strength);

            // Heavy steps: the body dips on each footfall (|sin|), rolls side to side.

            CurrentOffset = -amplitude * _strength * (1f - Mathf.Abs(Mathf.Sin(_phase)));
            transform.localPosition = _basePosition + Vector3.up * CurrentOffset;
            transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, swayDegrees * _strength * Mathf.Sin(_phase));
            ApplyPunch();
        }
            void MechStomp(Vector3 moved, float speed, float dt)
        {
            float distance = moved.magnitude;
            TravelDistance += distance;
            // Movement strength rises fast and settles slowly, like a heavy machine.
            _strength = Mathf.MoveTowards(_strength, Mathf.Clamp01(speed / fullSpeed), dt * (speed > 0.1f ? 4f : 2.5f));
            // Gait phase advances ONLY with real distance: 2*PI per stride, a footfall every PI.
            float before = _stompPhase;
            _stompPhase += distance / strideLength * Mathf.PI * 2f;
            if (Mathf.Floor(_stompPhase / Mathf.PI) > Mathf.Floor(before / Mathf.PI)) { Footfalls++; _thud = 1f; }
            _thud = Mathf.MoveTowards(_thud, 0f, dt * 6f);
            float step = Mathf.Abs(Mathf.Sin(_stompPhase));              // 0 at footfall, 1 mid-stride
            float lift = amplitude * _strength * step;                    // raises between footfalls
            float thud = -stompDrop * _thud * _thud;                      // hard drop on impact
            CurrentOffset = baseLift + lift + thud;
            float side = Mathf.Cos(_stompPhase);                          // which leg is planted
            RollDegrees = swayDegrees * _strength * side;
            PitchDegrees = leanDegrees * _strength + 2.5f * _thud * _strength;
            float twist = twistDegrees * _strength * side;
            transform.localPosition = _basePosition + Vector3.up * CurrentOffset;
            transform.localRotation = _baseRotation * Quaternion.Euler(PitchDegrees, twist, RollDegrees);
            ApplyPunch();
        }

        void DigitalOrbit(Vector3 moved, float speed, float dt)
        {
            _strength = Mathf.MoveTowards(_strength, Mathf.Clamp01(speed / fullSpeed), dt * 4f);
            _phase += dt * frequency * Mathf.PI * 2f * (1f + 1.5f * _strength);
            // Bank into sideways travel and into turns (yaw rate), like a craft carving through the air.
            Transform root = Root;
            float lateral = speed > 0.05f ? Vector3.Dot(moved.normalized, root.right) : 0f;
            float yawRate = Vector3.SignedAngle(_lastForward, root.forward, Vector3.up) / dt;
            _lastForward = root.forward;
            float targetBank = -bankDegrees * Mathf.Clamp(lateral * _strength + yawRate / 240f, -1f, 1f);
            _bank = Mathf.Lerp(_bank, targetBank, 1f - Mathf.Exp(-dt * 6f));
            RollDegrees = _bank;
            PitchDegrees = leanDegrees * _strength;
            float bob = amplitude * Mathf.Sin(_phase);
            Vector3 orbit = new Vector3(Mathf.Cos(_phase * 0.5f), 0f, Mathf.Sin(_phase * 0.5f)) * orbitRadius * _strength;
            CurrentOffset = baseLift + bob;
            PulseScale = 1f + pulseAmount * _strength * (0.5f + 0.5f * Mathf.Sin(_phase * 2f));
            transform.localPosition = _basePosition + Vector3.up * CurrentOffset + orbit;
            transform.localRotation = _baseRotation * Quaternion.Euler(PitchDegrees, swayDegrees * Mathf.Sin(_phase * 0.5f) * (1f - _strength), RollDegrees);
            ApplyPunch(PulseScale);
        }
    }
}
