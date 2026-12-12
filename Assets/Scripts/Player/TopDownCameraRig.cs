using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Fixed-angle orthographic camera that smoothly follows a target. No rotation at runtime.
    /// Put this on the Camera GameObject and assign the target.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class TopDownCameraRig : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField, Range(10f, 89f)] private float pitch = 45f;
        [SerializeField] private float yaw = 45f;
        [SerializeField, Min(1f)] private float distance = 20f;
        [Tooltip("Orthographic half-height in metres. Smaller is closer (6.4 keeps characters and corridors big).")]
        // Renamed from 'orthographicSize' on purpose: scenes saved the old default (9), which would otherwise
        // keep overriding the new closer default without any scene edit.
        [SerializeField, Min(1f)] private float orthoSize = 6.4f;
        [SerializeField, Min(0f)] private float followSmoothTime = 0.12f;

        [Header("Look-ahead")]
        [Tooltip("Maximum gentle offset (metres) toward the aim point / movement. 0 disables.")]
        [SerializeField, Min(0f)] private float aimLookAhead = 0.6f;
        [Tooltip("Fraction of the target->aim-point distance used for look-ahead (before the clamp).")]
        [SerializeField, Range(0f, 1f)] private float aimLookAheadFraction = 0.15f;
        [Tooltip("Seconds of current movement velocity added to look-ahead (before the clamp).")]
        [SerializeField, Min(0f)] private float moveLookAheadTime = 0.06f;

        [Header("Shake")]
        [Tooltip("Global multiplier for AddShake (0 disables shake, e.g. for accessibility).")]
        [SerializeField, Min(0f)] private float shakeScale = 1f;
        [Tooltip("Hard cap on the shake offset in metres.")]
        [SerializeField, Min(0f)] private float maxShakeOffset = 0.35f;
        [Tooltip("Noise frequency of the shake (Hz).")]
        [SerializeField, Min(1f)] private float shakeFrequency = 28f;

        private Camera cam;
        private Vector3 velocity;
        private Vector3 appliedShake;
        private float shakeIntensity;
        private float shakeDuration;
        private float shakeRemaining;
        private float shakeSeed;

        private Transform cachedFor;
        private PlayerAim targetAim;
        private PlayerMotor targetMotor;

        public Transform Target { get => target; set => target = value; }
        public Camera Camera => cam != null ? cam : (cam = GetComponent<Camera>());
        public float OrthographicSize => orthoSize;
        public float AimLookAhead => aimLookAhead;
        /// <summary>Current look-ahead offset (XZ, clamped to AimLookAhead) added to the follow target.</summary>
        public Vector3 LookAheadOffset { get; private set; }

        /// <summary>Offset currently added on top of the smooth-follow position (camera right/up plane only).</summary>
        public Vector3 ShakeOffset => appliedShake;
        public bool IsShaking => shakeRemaining > 0f;
        /// <summary>Peak intensity of the shake in progress (decays to 0 over its duration).</summary>
        public float ShakeIntensity => shakeRemaining > 0f ? shakeIntensity * Damping : 0f;

        private float Damping => shakeDuration > 0f ? Mathf.Pow(Mathf.Clamp01(shakeRemaining / shakeDuration), 2f) : 0f;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            ApplyProjection();
            SnapToTarget();
            shakeSeed = Random.value * 100f;
        }

        private void LateUpdate()
        {
            // Strip last frame's shake so it never feeds back into the follow (external moves are kept).
            Vector3 followPosition = transform.position - appliedShake;
            appliedShake = Vector3.zero;
            transform.rotation = Rotation;

            LookAheadOffset = ComputeLookAhead();
            if (target != null)
            {
                Vector3 desired = target.position + LookAheadOffset + Offset;
                followPosition = followSmoothTime <= 0f
                    ? desired
                    : Vector3.SmoothDamp(followPosition, desired, ref velocity, followSmoothTime);
            }

            if (shakeRemaining > 0f)
            {
                shakeRemaining = Mathf.Max(0f, shakeRemaining - Time.deltaTime);
                float amp = shakeIntensity * Damping * shakeScale;
                float t = Time.time * shakeFrequency;
                float x = Mathf.PerlinNoise(shakeSeed, t) * 2f - 1f;
                float y = Mathf.PerlinNoise(shakeSeed + 37.1f, t) * 2f - 1f;
                // Screen-plane offset only: right/up of the fixed camera rotation. Rotation and ortho size untouched.
                Vector3 offset = (transform.right * x + transform.up * y) * amp;
                appliedShake = Vector3.ClampMagnitude(offset, maxShakeOffset);
            }

            transform.position = followPosition + appliedShake;
        }

        /// <summary>
        /// Adds a damped screen-space shake. Intensity is the peak offset in metres. A shake at least as strong
        /// as the one in progress replaces it; a weaker one is absorbed by the stronger shake already running.
        /// </summary>
        public void AddShake(float intensity, float duration)
        {
            if (intensity <= 0f || duration <= 0f) return;
            if (intensity < ShakeIntensity) return;
            shakeIntensity = intensity;
            shakeDuration = duration;
            shakeRemaining = duration;
        }

        private Vector3 ComputeLookAhead()
        {
            if (target == null || aimLookAhead <= 0f) return Vector3.zero;
            if (cachedFor != target)
            {
                cachedFor = target;
                targetAim = target.GetComponentInParent<PlayerAim>();
                targetMotor = target.GetComponentInParent<PlayerMotor>();
            }
            Vector3 look = Vector3.zero;
            if (targetAim != null && targetAim.isActiveAndEnabled)
            {
                Vector3 toAim = targetAim.AimPoint - target.position;
                toAim.y = 0f;
                look += toAim * aimLookAheadFraction;
            }
            if (targetMotor != null && targetMotor.enabled)
            {
                Vector3 v = targetMotor.Velocity;
                v.y = 0f;
                look += v * moveLookAheadTime;
            }
            return Vector3.ClampMagnitude(look, aimLookAhead);
        }

        public void SnapToTarget()
        {
            transform.rotation = Rotation;
            if (target != null) transform.position = target.position + Offset;
            velocity = Vector3.zero;
            appliedShake = Vector3.zero;
        }

        private Quaternion Rotation => Quaternion.Euler(pitch, yaw, 0f);
        private Vector3 Offset => Rotation * new Vector3(0f, 0f, -distance);

        private void ApplyProjection()
        {
            Camera.orthographic = true;
            Camera.orthographicSize = orthoSize;
        }

        private void OnValidate()
        {
            if (GetComponent<Camera>() == null) return;
            ApplyProjection();
            SnapToTarget();
        }
    }
}
