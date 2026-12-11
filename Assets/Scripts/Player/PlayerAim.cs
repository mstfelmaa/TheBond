using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>
    /// Projects the mouse onto the horizontal plane at the player's height and turns the player to face it.
    /// </summary>
    public class PlayerAim : MonoBehaviour
    {
        [Tooltip("Camera used for the mouse ray. Falls back to Camera.main.")]
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Health health;
        [Tooltip("Height above the player's pivot of the aim plane (roughly gun height).")]
        [SerializeField] private float aimPlaneHeight = 1f;
        [SerializeField] private bool rotateToAim = true;
        [SerializeField] private InputAction pointerAction = new InputAction("AimPointer", InputActionType.Value, "<Pointer>/position");

        private bool hasOverride;

        public Vector3 AimPoint { get; private set; }
        public Vector3 AimDirection { get; private set; } = Vector3.forward;
        public Camera AimCamera { get => aimCamera; set => aimCamera = value; }

        private void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            if (pointerAction.bindings.Count == 0) pointerAction.AddBinding("<Pointer>/position");
            AimDirection = Flat(transform.forward, Vector3.forward);
            AimPoint = transform.position + AimDirection;
        }

        private void OnEnable() => pointerAction.Enable();
        private void OnDisable() => pointerAction.Disable();

        private void Update()
        {
            if (health != null && health.IsDead) return;
            if (!hasOverride)
            {
                Camera cam = aimCamera != null ? aimCamera : Camera.main;
                if (cam != null && Pointer.current != null)
                {
                    UpdateFromScreenPoint(cam, pointerAction.ReadValue<Vector2>());
                }
            }
            if (rotateToAim) transform.rotation = Quaternion.LookRotation(AimDirection, Vector3.up);
        }

        /// <summary>Aims at a world point (XZ). Overrides the mouse until ClearAimOverride is called. Useful for tests/tools.</summary>
        public void SetAimPoint(Vector3 worldPoint)
        {
            hasOverride = true;
            ApplyAimPoint(worldPoint);
            if (rotateToAim) transform.rotation = Quaternion.LookRotation(AimDirection, Vector3.up);
        }

        public void ClearAimOverride() => hasOverride = false;

        private void UpdateFromScreenPoint(Camera cam, Vector2 screen)
        {
            Ray ray = cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y + aimPlaneHeight, 0f));
            if (plane.Raycast(ray, out float enter)) ApplyAimPoint(ray.GetPoint(enter));
        }

        private void ApplyAimPoint(Vector3 worldPoint)
        {
            AimPoint = worldPoint;
            AimDirection = Flat(worldPoint - transform.position, AimDirection);
        }

        private static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : fallback;
        }
    }
}
