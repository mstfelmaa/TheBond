using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Visual-only recoil: each shot kicks the weapon socket back along its local -Z, then a critically
    /// damped spring returns it to its rest pose. Does not affect aim or the projectile.
    /// </summary>
    public class PlayerGunRecoil : MonoBehaviour
    {
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private Transform weaponSocket;
        [SerializeField, Min(0f)] private float kickDistance = 0.06f;
        [Tooltip("Largest total kick when firing rapidly.")]
        [SerializeField, Min(0f)] private float maxKick = 0.09f;
        [Tooltip("Time for the gun to settle back (spring smooth time).")]
        [SerializeField, Min(0.01f)] private float returnTime = 0.07f;

        private Vector3 restLocalPosition;
        private float kick;
        private float kickVelocity;

        /// <summary>Current backward offset in metres (0 at rest).</summary>
        public float CurrentKick => kick;
        public Vector3 RestLocalPosition => restLocalPosition;

        private void Awake()
        {
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (weaponSocket != null) restLocalPosition = weaponSocket.localPosition;
        }

        private void OnEnable() { if (shooter != null) shooter.Fired += HandleFired; }

        private void OnDisable()
        {
            if (shooter != null) shooter.Fired -= HandleFired;
            kick = 0f; kickVelocity = 0f;
            if (weaponSocket != null) weaponSocket.localPosition = restLocalPosition;
        }

        private void HandleFired(PlayerProjectile _)
        {
            kick = Mathf.Min(kick + kickDistance, maxKick);
            kickVelocity = 0f;
            Apply();
        }

        private void LateUpdate()
        {
            if (weaponSocket == null || kick <= 0f) return;
            kick = Mathf.SmoothDamp(kick, 0f, ref kickVelocity, returnTime);
            if (kick < 0.0005f) { kick = 0f; kickVelocity = 0f; }
            Apply();
        }

        private void Apply()
        {
            if (weaponSocket != null) weaponSocket.localPosition = restLocalPosition + Vector3.back * kick;
        }
    }
}
