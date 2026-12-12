using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Feeds AC_Operative: Speed (from PlayerMotor.Velocity), Shoot trigger (PlayerShooter.Fired),
    /// Hit trigger (PlayerHitFlash.Damaged) and IsDead (Health.Died). Root motion stays off:
    /// the CharacterController owns movement.
    /// </summary>
    public class PlayerAnimatorDriver : MonoBehaviour
    {
        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int ShootId = Animator.StringToHash("Shoot");
        public static readonly int HitId = Animator.StringToHash("Hit");
        public static readonly int IsDeadId = Animator.StringToHash("IsDead");

        [SerializeField] private Animator animator;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerAltFire altFire;
        [SerializeField] private PlayerHitFlash hitFlash;
        [SerializeField] private Health health;
        [Tooltip("Smoothing for the Speed parameter (seconds).")]
        [SerializeField, Min(0f)] private float speedDampTime = 0.08f;

        public Animator Animator => animator;
        public bool IsDead { get; private set; }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (altFire == null) altFire = GetComponentInParent<PlayerAltFire>();
            if (hitFlash == null) hitFlash = GetComponentInParent<PlayerHitFlash>();
            if (health == null) health = GetComponentInParent<Health>();
            if (animator != null) animator.applyRootMotion = false;
        }

        private void OnEnable()
        {
            if (shooter != null) { shooter.Fired += HandleFired; shooter.Slashed += HandleSlash; }
            if (altFire != null) altFire.SkillUsed += HandleSkill;
            if (hitFlash != null) hitFlash.Damaged += HandleDamaged;
            if (health != null) health.Died += HandleDied;
        }

        private void OnDisable()
        {
            if (shooter != null) { shooter.Fired -= HandleFired; shooter.Slashed -= HandleSlash; }
            if (altFire != null) altFire.SkillUsed -= HandleSkill;
            if (hitFlash != null) hitFlash.Damaged -= HandleDamaged;
            if (health != null) health.Died -= HandleDied;
        }

        private void Update()
        {
            if (animator == null || motor == null) return;
            Vector3 v = motor.Velocity;
            v.y = 0f;
            float speed = IsDead ? 0f : v.magnitude;
            animator.SetFloat(SpeedId, speed, speedDampTime, Time.deltaTime);
        }

        private void HandleSkill(AltSkill _) => HandleFired(null);
        private void HandleSlash(MeleeSlash _) => HandleFired(null);

        private void HandleFired(PlayerProjectile _)
        {
            if (animator != null && !IsDead) animator.SetTrigger(ShootId);
        }

        private void HandleDamaged(float _)
        {
            if (animator != null && !IsDead) animator.SetTrigger(HitId);
        }

        private void HandleDied(Health _)
        {
            IsDead = true;
            if (animator == null) return;
            animator.ResetTrigger(ShootId);
            animator.ResetTrigger(HitId);
            animator.SetBool(IsDeadId, true);
        }
    }
}
