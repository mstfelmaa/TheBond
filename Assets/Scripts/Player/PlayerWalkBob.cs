using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Procedural walk bob and lean on the Visual child, driven by the player's actual ground speed
    /// (position change), so walking into a wall does not bob. No skeletal animation.
    /// </summary>
    public class PlayerWalkBob : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField, Min(0.1f)] private float referenceSpeed = 6f;
        [SerializeField, Min(0f)] private float bobHeight = 0.035f;
        [SerializeField, Min(0f)] private float stepsPerMeter = 0.9f;
        [SerializeField, Range(0f, 15f)] private float maxLeanDegrees = 6f;
        [SerializeField, Min(0.1f)] private float response = 12f;
        [SerializeField, Min(0f)] private float minSpeed = 0.2f;

        private Vector3 restPosition;
        private Quaternion restRotation;
        private Vector3 lastPosition;
        private float phase;
        private float bobWeight;
        private Vector3 leanEuler;

        public float Speed { get; private set; }
        public Vector3 VisualOffset => visual != null ? visual.localPosition - restPosition : Vector3.zero;
        public float LeanAngle => visual != null ? Quaternion.Angle(restRotation, visual.localRotation) : 0f;

        private void Awake()
        {
            if (visual == null) visual = transform.Find("Visual");
            if (visual != null) { restPosition = visual.localPosition; restRotation = visual.localRotation; }
            lastPosition = transform.position;
        }

        private void OnDisable()
        {
            if (visual != null) { visual.localPosition = restPosition; visual.localRotation = restRotation; }
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 delta = transform.position - lastPosition;
            lastPosition = transform.position;
            delta.y = 0f;
            Vector3 velocity = delta / dt;
            if (velocity.magnitude > referenceSpeed * 4f) velocity = Vector3.zero; // ignore teleports
            Speed = velocity.magnitude;

            float k = 1f - Mathf.Exp(-response * dt);
            float moving = Speed > minSpeed ? Mathf.Clamp01(Speed / referenceSpeed) : 0f;
            bobWeight = Mathf.Lerp(bobWeight, moving, k);
            phase = (phase + Speed * dt * stepsPerMeter) % 1f;

            float bob = Mathf.Abs(Mathf.Sin(phase * Mathf.PI * 2f)) * bobHeight * bobWeight;

            Vector3 local = transform.InverseTransformDirection(velocity) / referenceSpeed;
            Vector3 targetLean = new Vector3(Mathf.Clamp(local.z, -1f, 1f) * maxLeanDegrees, 0f, -Mathf.Clamp(local.x, -1f, 1f) * maxLeanDegrees);
            leanEuler = Vector3.Lerp(leanEuler, targetLean, k);

            visual.localPosition = restPosition + Vector3.up * bob;
            visual.localRotation = restRotation * Quaternion.Euler(leanEuler);
        }
    }
}
