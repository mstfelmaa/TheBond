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

        private Camera cam;
        private Vector3 velocity;

        public Transform Target { get => target; set => target = value; }
        public Camera Camera => cam != null ? cam : (cam = GetComponent<Camera>());

        private void Awake()
        {
            cam = GetComponent<Camera>();
            ApplyProjection();
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (target == null) return;
            transform.rotation = Rotation;
            Vector3 desired = target.position + Offset;
            transform.position = followSmoothTime <= 0f
                ? desired
                : Vector3.SmoothDamp(transform.position, desired, ref velocity, followSmoothTime);
        }

        public void SnapToTarget()
        {
            transform.rotation = Rotation;
            if (target != null) transform.position = target.position + Offset;
            velocity = Vector3.zero;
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
