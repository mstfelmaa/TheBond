using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Feeds AC_Operative: Speed (from PlayerMotor.Velocity), Shoot trigger (PlayerShooter.Fired),
    /// Hit trigger (PlayerHitFlash.Damaged) and IsDead (Health.Died). Root motion stays off:
    /// the CharacterController owns movement.
    /// <para>4-way locomotion: MoveX (right +) / MoveZ (forward +) are the velocity in the aim-facing frame, -1..1.
    /// The library has no strafe/back takes, so the Base "Run" clip plays in reverse (LocoSpeed -1) while backpedalling
    /// and, after the Animator pose, the hips yaw toward the movement line while the spine counter-rotates, so the
    /// legs read the strafe and the masked UpperBody aim/shoot layer stays locked to the cursor.</para>
    /// <para>With the Melee Blade, PlayerBladeAnimator's torso twist (slashes), whole-body spin and stance drop (Whirlwind)
    /// are layered on the bones here too.</para>
    /// </summary>
    public class PlayerAnimatorDriver : MonoBehaviour
    {
        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int ShootId = Animator.StringToHash("Shoot");
        public static readonly int HitId = Animator.StringToHash("Hit");
        public static readonly int IsDeadId = Animator.StringToHash("IsDead");
        public static readonly int MoveXId = Animator.StringToHash("MoveX");
        public static readonly int MoveZId = Animator.StringToHash("MoveZ");
        public static readonly int LocoSpeedId = Animator.StringToHash("LocoSpeed");

        [SerializeField] private Animator animator;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerAltFire altFire;
        [SerializeField] private PlayerHitFlash hitFlash;
        [SerializeField] private Health health;
        [Tooltip("Smoothing for the Speed parameter (seconds).")]
        [SerializeField, Min(0f)] private float speedDampTime = 0.08f;

        [Header("4-way locomotion")]
        [Tooltip("Optional; its aim direction is the facing the move vector is measured against (else this transform's forward).")]
        [SerializeField] private PlayerAim aim;
        [Tooltip("Smoothing for MoveX / MoveZ (seconds).")]
        [SerializeField, Min(0f)] private float moveDampTime = 0.06f;
        [Tooltip("MoveZ below this plays the run clip in reverse (backpedal).")]
        [SerializeField, Range(-1f, 0f)] private float backpedalThreshold = -0.25f;
        [Tooltip("Max hips yaw toward the movement line (degrees); the spine cancels it so the torso keeps aiming.")]
        [SerializeField, Range(0f, 80f)] private float maxHipYaw = 55f;
        [Tooltip("How fast the hips yaw follows the movement (degrees/second).")]
        [SerializeField, Min(1f)] private float hipYawSpeed = 540f;
        [Tooltip("Below this planar speed (m/s) the legs face forward.")]
        [SerializeField, Min(0f)] private float minMoveSpeed = 0.2f;

        private Transform hips;
        private Transform spine;
        private Transform chest;
        private PlayerBladeAnimator blade;
        private Vector2 rawLocalMove;

        public Animator Animator => animator;
        public bool IsDead { get; private set; }
        /// <summary>Planar velocity in the aim-facing frame (x right, y forward), clamped to the unit circle, undamped.</summary>
        public Vector2 LocalMove => rawLocalMove;
        /// <summary>True while moving backward relative to the aim (the run clip plays in reverse).</summary>
        public bool IsBackpedaling { get; private set; }
        /// <summary>Current hips yaw (degrees, + = clockwise from above) applied toward the movement line.</summary>
        public float HipYaw { get; private set; }
        /// <summary>The hips yaw the driver is turning toward this frame (degrees).</summary>
        public float TargetHipYaw { get; private set; }
        /// <summary>Katana slash torso twist applied this frame (degrees, from PlayerBladeAnimator).</summary>
        public float BladeTorsoTwist { get; private set; }
        /// <summary>Whirlwind whole-body spin applied this frame (degrees, from PlayerBladeAnimator).</summary>
        public float BladeBodySpin { get; private set; }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (altFire == null) altFire = GetComponentInParent<PlayerAltFire>();
            if (hitFlash == null) hitFlash = GetComponentInParent<PlayerHitFlash>();
            if (health == null) health = GetComponentInParent<Health>();
            if (aim == null) aim = GetComponentInParent<PlayerAim>();
            blade = GetComponentInParent<PlayerBladeAnimator>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                if (animator.isHuman)
                {
                    hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                    chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                }
            }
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

            // Move vector in the aim-facing frame, normalised by the walk speed (dash/lunge clamp to 1).
            Vector3 facing = aim != null ? aim.AimDirection : transform.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f) facing = Vector3.forward;
            facing.Normalize();
            Vector3 right = new Vector3(facing.z, 0f, -facing.x);
            float walk = Mathf.Max(0.01f, motor.EffectiveMoveSpeed);
            Vector2 local = IsDead || speed < minMoveSpeed
                ? Vector2.zero
                : Vector2.ClampMagnitude(new Vector2(Vector3.Dot(v, right), Vector3.Dot(v, facing)) / walk, 1f);
            rawLocalMove = local;
            animator.SetFloat(MoveXId, local.x, moveDampTime, Time.deltaTime);
            animator.SetFloat(MoveZId, local.y, moveDampTime, Time.deltaTime);

            IsBackpedaling = local.y < backpedalThreshold;
            animator.SetFloat(LocoSpeedId, IsBackpedaling ? -1f : 1f);

            // Legs turn toward the movement line: forward-ish -> toward the move direction; backpedal -> the
            // reverse-played clip walks along the line, so the hips face away from it. Pure strafe clamps at maxHipYaw.
            float target = 0f;
            if (local.sqrMagnitude > 0.0001f)
            {
                float side = IsBackpedaling ? -local.x : local.x;
                target = Mathf.Clamp(Mathf.Atan2(side, Mathf.Abs(local.y)) * Mathf.Rad2Deg, -maxHipYaw, maxHipYaw);
            }
            TargetHipYaw = target;
            HipYaw = Mathf.MoveTowards(HipYaw, target, hipYawSpeed * Time.deltaTime);
        }

        // After the Animator wrote the pose (and before PlayerWeaponMount reads the hand at order 50):
        // yaw the hips and cancel it on the spine so the upper body keeps its aimed pose.
        private void LateUpdate()
        {
            if (hips == null) return;
            if (Mathf.Abs(HipYaw) >= 0.01f)
            {
                Quaternion yaw = Quaternion.AngleAxis(HipYaw, Vector3.up);
                if (spine != null && spine != hips)
                {
                    Quaternion spineWorld = spine.rotation;
                    hips.rotation = yaw * hips.rotation;
                    spine.rotation = spineWorld;
                }
                else hips.rotation = yaw * hips.rotation;
            }
            ApplyBladeBody();
        }

        // Katana moves (PlayerBladeAnimator): the torso twists into each slash, and the Whirlwind spins the whole body
        // (hips, so legs and arms go round) in a lowered stance. Applied after the strafe yaw, before the mount reads the hand.
        private void ApplyBladeBody()
        {
            if (blade == null || IsDead || !blade.DrivesSocket) { BladeTorsoTwist = 0f; BladeBodySpin = 0f; return; }
            BladeTorsoTwist = blade.TorsoTwistDegrees;
            BladeBodySpin = blade.BodySpinDegrees;
            if (Mathf.Abs(BladeBodySpin) > 0.01f) hips.rotation = Quaternion.AngleAxis(BladeBodySpin, Vector3.up) * hips.rotation;
            if (blade.StanceDrop > 0.0001f) hips.position += Vector3.down * blade.StanceDrop;
            Transform twistBone = chest != null ? chest : spine;
            if (twistBone != null && Mathf.Abs(BladeTorsoTwist) > 0.01f)
            {
                // Split the twist between spine and chest so it reads as a body turn, not a broken neck.
                if (spine != null && chest != null && spine != chest)
                {
                    Quaternion half = Quaternion.AngleAxis(BladeTorsoTwist * 0.5f, Vector3.up);
                    spine.rotation = half * spine.rotation;
                    chest.rotation = half * chest.rotation;
                }
                else twistBone.rotation = Quaternion.AngleAxis(BladeTorsoTwist, Vector3.up) * twistBone.rotation;
            }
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
