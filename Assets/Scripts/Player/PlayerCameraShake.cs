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
        [Header("Shotgun")]
        [SerializeField, Min(0f)] private float shotgunIntensity = 0.17f;
        [SerializeField, Min(0f)] private float shotgunDuration = 0.12f;
        [Header("Melee Blade")]
        [SerializeField, Min(0f)] private float slashIntensity = 0.06f;
        [SerializeField, Min(0f)] private float slashHitIntensity = 0.11f;
        [SerializeField, Min(0f)] private float slashDuration = 0.07f;
        [Header("Damage")]
        [SerializeField, Min(0f)] private float damageIntensity = 0.18f;
        [SerializeField, Min(0f)] private float damageDuration = 0.16f;
        [Header("Dash")]
        [SerializeField, Min(0f)] private float dashIntensity = 0.07f;
        [SerializeField, Min(0f)] private float dashDuration = 0.08f;
        [Header("Rail Piercer")]
        [SerializeField, Min(0f)] private float railIntensity = 0.24f;
        [SerializeField, Min(0f)] private float railDuration = 0.2f;
        [Header("Concussion Blast")]
        [SerializeField, Min(0f)] private float concussionIntensity = 0.38f;
        [SerializeField, Min(0f)] private float concussionDuration = 0.3f;
        [Header("Whirlwind")]
        [SerializeField, Min(0f)] private float whirlIntensity = 0.16f;
        [SerializeField, Min(0f)] private float whirlDuration = 0.16f;
        [Header("Bond Sync")]
        [SerializeField, Min(0f)] private float syncIntensity = 0.14f;
        [SerializeField, Min(0f)] private float syncDuration = 0.25f;

        public TopDownCameraRig Rig { get => ResolveRig(); set => rig = value; }

        /// <summary>The most recently enabled PlayerCameraShake, or null.</summary>
        public static PlayerCameraShake Active { get; private set; }

        /// <summary>
        /// Shakes the camera from anywhere (e.g. Integration's ExplosiveNode blasts, HackZone events). Forwards to the
        /// active PlayerCameraShake's rig; with no player, falls back to a TopDownCameraRig on Camera.main.
        /// Returns false when there is no rig to shake. Non-positive values do nothing.
        /// </summary>
        public static bool TriggerGlobalShake(float amplitude, float duration)
        {
            if (!(amplitude > 0f) || !(duration > 0f)) return false;
            TopDownCameraRig r = Active != null ? Active.ResolveRig() : null;
            if (r == null && Camera.main != null) r = Camera.main.GetComponent<TopDownCameraRig>();
            if (r == null) return false;
            r.AddShake(amplitude, duration);
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Active = null;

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
            Active = this;
            if (shooter != null) { shooter.Fired += HandleFired; shooter.Slashed += HandleSlash; }
            if (motor != null) motor.DashStarted += HandleDash;
            if (hitFlash != null) hitFlash.Damaged += HandleDamaged;
            if (altFire != null) { altFire.Fired += HandleRail; altFire.Concussed += HandleConcussion; altFire.Whirled += HandleWhirl; }
            if (bondSync != null) bondSync.SyncTriggered += HandleSync;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            if (shooter != null) { shooter.Fired -= HandleFired; shooter.Slashed -= HandleSlash; }
            if (motor != null) motor.DashStarted -= HandleDash;
            if (hitFlash != null) hitFlash.Damaged -= HandleDamaged;
            if (altFire != null) { altFire.Fired -= HandleRail; altFire.Concussed -= HandleConcussion; altFire.Whirled -= HandleWhirl; }
            if (bondSync != null) bondSync.SyncTriggered -= HandleSync;
        }

        private void HandleFired(PlayerProjectile _)
        {
            if (shooter != null && shooter.CurrentWeapon == TheBond.Shared.WeaponId.Shotgun) Shake(shotgunIntensity, shotgunDuration);
            else Shake(fireIntensity, fireDuration);
        }
        private void HandleSlash(MeleeSlash s) => Shake(s.TargetsHit > 0 ? slashHitIntensity : slashIntensity, slashDuration);
        private void HandleDash(Vector3 _) => Shake(dashIntensity, dashDuration);
        private void HandleDamaged(float _) => Shake(damageIntensity, damageDuration);
        private void HandleRail(RailShot _) => Shake(railIntensity, railDuration);
        private void HandleConcussion(ConcussionBlast _) => Shake(concussionIntensity, concussionDuration);
        private void HandleWhirl(WhirlwindSlash _) => Shake(whirlIntensity, whirlDuration);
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
