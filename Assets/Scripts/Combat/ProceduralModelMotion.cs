using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Lightweight procedural life for a visual child (the "Model" object of an actor prefab).
    /// Hover: smooth sine float with a little sway (digital partner and digital enemies).
    /// MechanicalBob: heavy stepping bob and roll that only plays while the actor moves (physical enemy).
    /// HoverLean: subtle heavy float that leans forward into movement and rolls slightly (static heavy mech).
    /// Only this transform's local pose changes; the actor root, colliders and gameplay are untouched.
    /// </summary>
    [DisallowMultipleComponent]
    public class ProceduralModelMotion : MonoBehaviour
    {
        public enum Mode { Hover, MechanicalBob, HoverLean } // append only: prefabs store ints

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

        void ApplyPunch()
        {
            float w = PunchWeight();
            transform.localPosition += _punchOffset * w;
            float squash = punchSquash * w;
            transform.localScale = Vector3.Scale(_baseScale, new Vector3(1f + squash, 1f - squash, 1f + squash));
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
            float speed = moved.magnitude / dt;
            float target = Mathf.Clamp01(speed / fullSpeed);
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
    }
}
