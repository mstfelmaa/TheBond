using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Visual-only recoil: each shot kicks the weapon socket back along its local -Z, then a critically
    /// damped spring returns it. When a PlayerWeaponMount drives the socket (animated hand), the kick is
    /// added on top of the mount's position; otherwise it returns to the socket's authored rest pose.
    /// Does not affect aim or the projectile.
    /// </summary>
    [DefaultExecutionOrder(60)] // after PlayerWeaponMount (50), before PlayerAimLaser (100)
    public class PlayerGunRecoil : MonoBehaviour
    {
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private Transform weaponSocket;
        [SerializeField] private PlayerWeaponMount mount;
        [SerializeField, Min(0f)] private float kickDistance = 0.06f;
        [Tooltip("Largest total kick when firing rapidly.")]
        [SerializeField, Min(0f)] private float maxKick = 0.09f;
        [Tooltip("Time for the gun to settle back (spring smooth time).")]
        [SerializeField, Min(0.01f)] private float returnTime = 0.07f;
        [Tooltip("Shotgun kick: much heavier than the Handgun.")]
        [SerializeField, Min(0f)] private float shotgunKickDistance = 0.15f;
        [SerializeField, Min(0f)] private float shotgunMaxKick = 0.2f;

        private Vector3 restLocalPosition;
        private float kick;
        private float kickVelocity;

        /// <summary>Current backward offset in metres (0 at rest).</summary>
        public float CurrentKick => kick;
        /// <summary>Socket position the kick is measured from (mount position when mounted).</summary>
        public Vector3 RestLocalPosition => mount != null ? mount.BaseLocalPosition : restLocalPosition;

        private void Awake()
        {
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (mount == null) mount = GetComponent<PlayerWeaponMount>();
            if (weaponSocket != null) restLocalPosition = weaponSocket.localPosition;
        }

        private void OnEnable() { if (shooter != null) shooter.Fired += HandleFired; }

        private void OnDisable()
        {
            if (shooter != null) shooter.Fired -= HandleFired;
            kick = 0f; kickVelocity = 0f;
            if (weaponSocket != null) weaponSocket.localPosition = RestLocalPosition;
        }

        private void HandleFired(PlayerProjectile _)
        {
            if (shooter != null && shooter.CurrentWeapon == TheBond.Shared.WeaponId.Shotgun) AddKick(shotgunKickDistance, shotgunMaxKick);
            else AddKick(kickDistance, maxKick);
        }

        /// <summary>Kicks the weapon back by distance metres (capped at limit), e.g. the Rail Piercer's heavy recoil.</summary>
        public void AddKick(float distance, float limit)
        {
            if (!(distance > 0f)) return;
            kick = Mathf.Min(kick + distance, Mathf.Max(limit, distance));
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
            if (weaponSocket != null) weaponSocket.localPosition = RestLocalPosition + weaponSocket.localRotation * (Vector3.back * kick);
        }
    }
}
