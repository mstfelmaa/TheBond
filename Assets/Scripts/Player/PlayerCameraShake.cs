using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Routes player events to TopDownCameraRig.AddShake: micro-shake on fire, a pulse on dash and a
    /// punchier shake when the player takes damage. The rig lives in the scene, so if it is not assigned
    /// it is looked up on Camera.main.
    /// </summary>
    public class PlayerCameraShake : MonoBehaviour
    {
        [SerializeField] private TopDownCameraRig rig;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerHitFlash hitFlash;
        [SerializeField] private PlayerAltFire altFire;
        [SerializeField] private PlayerBondSync bondSync;

        [Header("Fire")]
        [SerializeField, Min(0f)] private float fireIntensity = 0.04f;
        [SerializeField, Min(0f)] private float fireDuration = 0.05f;
        [Header("Damage")]
        [SerializeField, Min(0f)] private float damageIntensity = 0.18f;
        [SerializeField, Min(0f)] private float damageDuration = 0.16f;
        [Header("Dash")]
        [SerializeField, Min(0f)] private float dashIntensity = 0.07f;
        [SerializeField, Min(0f)] private float dashDuration = 0.08f;
        [Header("Rail Piercer")]
        [SerializeField, Min(0f)] private float railIntensity = 0.24f;
        [SerializeField, Min(0f)] private float railDuration = 0.2f;
        [Header("Bond Sync")]
        [SerializeField, Min(0f)] private float syncIntensity = 0.14f;
        [SerializeField, Min(0f)] private float syncDuration = 0.25f;

        public TopDownCameraRig Rig { get => ResolveRig(); set => rig = value; }

        private void Awake()
        {
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (hitFlash == null) hitFlash = GetComponentInParent<PlayerHitFlash>();
            if (altFire == null) altFire = GetComponentInParent<PlayerAltFire>();
            if (bondSync == null) bondSync = GetComponentInParent<PlayerBondSync>();
        }

        private void OnEnable()
        {
            if (shooter != null) shooter.Fired += HandleFired;
            if (motor != null) motor.DashStarted += HandleDash;
            if (hitFlash != null) hitFlash.Damaged += HandleDamaged;
            if (altFire != null) altFire.Fired += HandleRail;
            if (bondSync != null) bondSync.SyncTriggered += HandleSync;
        }

        private void OnDisable()
        {
            if (shooter != null) shooter.Fired -= HandleFired;
            if (motor != null) motor.DashStarted -= HandleDash;
            if (hitFlash != null) hitFlash.Damaged -= HandleDamaged;
            if (altFire != null) altFire.Fired -= HandleRail;
            if (bondSync != null) bondSync.SyncTriggered -= HandleSync;
        }

        private void HandleFired(PlayerProjectile _) => Shake(fireIntensity, fireDuration);
        private void HandleDash(Vector3 _) => Shake(dashIntensity, dashDuration);
        private void HandleDamaged(float _) => Shake(damageIntensity, damageDuration);
        private void HandleRail(RailShot _) => Shake(railIntensity, railDuration);
        private void HandleSync(BondSyncTier _) => Shake(syncIntensity, syncDuration);

        private void Shake(float intensity, float duration)
        {
            TopDownCameraRig r = ResolveRig();
            if (r != null) r.AddShake(intensity, duration);
        }

        private TopDownCameraRig ResolveRig()
        {
            if (rig == null && Camera.main != null) rig = Camera.main.GetComponent<TopDownCameraRig>();
            return rig;
        }
    }
}
