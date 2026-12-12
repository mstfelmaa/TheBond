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
        [SerializeField, Min(1f)] private float orthographicSize = 9f;
        [SerializeField, Min(0f)] private float followSmoothTime = 0.12f;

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

        public Transform Target { get => target; set => target = value; }
        public Camera Camera => cam != null ? cam : (cam = GetComponent<Camera>());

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

            if (target != null)
            {
                Vector3 desired = target.position + Offset;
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
            Camera.orthographicSize = orthographicSize;
        }

        private void OnValidate()
        {
            if (GetComponent<Camera>() == null) return;
            ApplyProjection();
            SnapToTarget();
        }
    }
}
