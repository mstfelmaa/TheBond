using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Lightweight procedural life for a visual child (the "Model" object of an actor prefab).
    /// Hover: smooth sine float with a little sway (digital partner and digital enemies).
    /// MechanicalBob: heavy stepping bob and roll that only plays while the actor moves (physical enemy).
    /// Only this transform's local pose changes; the actor root, colliders and gameplay are untouched.
    /// </summary>
    [DisallowMultipleComponent]
    public class ProceduralModelMotion : MonoBehaviour
    {
        public enum Mode { Hover, MechanicalBob }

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

        Vector3 _basePosition;
        Quaternion _baseRotation;
        Vector3 _lastRootPosition;
        float _phase;
        float _strength;

        public float CurrentOffset { get; private set; }

        void Awake()
        {
            _basePosition = transform.localPosition;
            _baseRotation = transform.localRotation;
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
                return;
            }

            Vector3 rootPosition = Root.position;
            Vector3 moved = rootPosition - _lastRootPosition;
            moved.y = 0f;
            _lastRootPosition = rootPosition;
            float speed = moved.magnitude / dt;
            float target = Mathf.Clamp01(speed / fullSpeed);
            _strength = Mathf.MoveTowards(_strength, target, dt * 6f);
            if (_strength > 0.001f)
                _phase += dt * frequency * Mathf.PI * 2f * Mathf.Max(0.4f, _strength);

            // Heavy steps: the body dips on each footfall (|sin|), rolls side to side.
            CurrentOffset = -amplitude * _strength * (1f - Mathf.Abs(Mathf.Sin(_phase)));
            transform.localPosition = _basePosition + Vector3.up * CurrentOffset;
            transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, swayDegrees * _strength * Mathf.Sin(_phase));
        }
    }
}
