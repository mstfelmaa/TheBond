using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Procedural katana animation for the Melee Blade. While the blade is equipped it computes the weapon socket's
    /// local pose (in the body-facing frame: +Z forward, +X right, +Y up), which <see cref="PlayerWeaponMount"/>
    /// composes onto the socket instead of locking it flat to +Z. Guns never get a pose, so they stay straight.
    /// <list type="bullet">
    /// <item>Ready guard: hilt in the right fist, blade raised diagonally up and across (chudan-style), with a slow
    /// breathing sway at rest and a carry sway while running.</item>
    /// <item>LMB (PlayerShooter.Slashed): 2-beat combo. Cut 0 is a wind-up and a fast right-to-left diagonal sweep
    /// (~140 deg yaw); a slash within <see cref="ComboWindow"/> s of a cut 0 is cut 1, a left-to-right rising backhand.
    /// Each lasts <see cref="SlashDuration"/> s (~0.26) and eases back to the guard.</item>
    /// <item>RMB (PlayerAltFire.Whirled): the blade goes level and extended outward while the whole body spins a full
    /// 360 deg (ease-out, <see cref="WhirlwindDuration"/> ~0.34 s) in a lowered stance, then eases back.</item>
    /// </list>
    /// Torso twist, body spin and stance drop are exposed for <see cref="PlayerAnimatorDriver"/>, which applies them to
    /// the spine / hips after the Animator pose (before the mount reads the hand). Pose maths runs in Update, so the
    /// mount's LateUpdate (order 50) uses this frame's pose; the LateUpdate at order 60 keeps the socket in step if
    /// another script moved it after the mount.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class PlayerBladeAnimator : MonoBehaviour
    {
        private struct Key
        {
            public float t, yaw, pitch, roll, twist;
            public Key(float t, float yaw, float pitch, float roll, float twist) { this.t = t; this.yaw = yaw; this.pitch = pitch; this.roll = roll; this.twist = twist; }
        }

        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerAltFire altFire;
        [SerializeField] private PlayerWeaponLoadout loadout;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private Health health;
        [SerializeField] private PlayerWeaponMount mount;

        [Header("Ready guard (socket-local degrees: yaw + = right, pitch - = tip up, roll)")]
        [SerializeField] private Vector3 guardEuler = new Vector3(-48f, -22f, -12f);
        [Tooltip("Hilt seated a little in front of the fist (facing frame, metres).")]
        [SerializeField] private Vector3 guardOffset = new Vector3(0f, 0f, 0.02f);
        [SerializeField, Range(0f, 10f)] private float breathDegrees = 1.6f;
        [SerializeField, Min(0.1f)] private float breathRate = 1.3f;
        [SerializeField, Range(0f, 20f)] private float carrySwayDegrees = 6f;
        [Tooltip("Sway cycles per metre travelled.")]
        [SerializeField, Min(0.05f)] private float carrySwayPerMetre = 0.65f;

        [Header("Slash combo")]
        [SerializeField, Min(0.1f)] private float slashDuration = 0.26f;
        [SerializeField, Min(0.1f)] private float comboWindow = 0.85f;

        [Header("Whirlwind")]
        [SerializeField, Min(0.1f)] private float whirlwindDuration = 0.34f;
        [SerializeField, Min(0f)] private float whirlwindRecover = 0.08f;
        [SerializeField, Min(0f)] private float whirlwindStanceDrop = 0.14f;
        [Tooltip("Blade yaw relative to the spinning body during the Whirlwind (90 = straight out to the right).")]
        [SerializeField] private float whirlwindBladeYaw = 90f;

        // Cut 0: wind-up right/high, sweep right-to-left and slightly down across the front, follow-through, recover.
        private static readonly Key[] CutRightToLeft =
        {
            new Key(0f, 0f, 0f, 0f, 0f),       // guard (offsets added below)
            new Key(0.23f, 72f, -25f, -40f, 18f),
            new Key(0.58f, -68f, 52f, 35f, -30f),
            new Key(0.73f, -80f, 60f, 42f, -34f),
            new Key(1f, 0f, 0f, 0f, 0f),
        };
        // Cut 1: wind-up low/left, rising backhand left-to-right across the front.
        private static readonly Key[] CutLeftToRight =
        {
            new Key(0f, 0f, 0f, 0f, 0f),
            new Key(0.23f, -70f, 58f, 40f, -18f),
            new Key(0.58f, 70f, -12f, -36f, 30f),
            new Key(0.73f, 82f, -20f, -42f, 34f),
            new Key(1f, 0f, 0f, 0f, 0f),
        };

        private enum Move { None, Slash, Whirlwind }
        private Move move;
        private float moveStart = -10f;
        private float lastSlashTime = -10f;
        private float swayPhase;
        private Vector3 poseEuler;
        private Vector3 poseOffset;

        /// <summary>True while the Melee Blade is the equipped weapon and the operative is alive.</summary>
        public bool IsBladeEquipped => loadout != null ? loadout.CurrentWeapon == WeaponId.MeleeBlade
            : shooter != null && shooter.CurrentWeapon == WeaponId.MeleeBlade;
        /// <summary>True when the mount should use this pose for the socket (blade equipped, alive, enabled).</summary>
        public bool DrivesSocket => isActiveAndEnabled && IsBladeEquipped && (health == null || !health.IsDead);
        public bool IsSwinging => move == Move.Slash;
        public bool IsWhirlwinding => move == Move.Whirlwind;
        /// <summary>0 = right-to-left cut, 1 = left-to-right counter-cut; -1 before the first slash.</summary>
        public int LastSwingComboIndex { get; private set; } = -1;
        public int SwingCount { get; private set; }
        public int WhirlwindCount { get; private set; }
        /// <summary>Normalised progress of the running slash / whirlwind (0 when idle).</summary>
        public float MoveProgress01 { get; private set; }
        /// <summary>Socket-local rotation (facing frame) of the blade this frame.</summary>
        public Quaternion CurrentBladeLocalRotation { get; private set; } = Quaternion.identity;
        /// <summary>Socket-local offset (facing frame, metres) added to the grip point this frame.</summary>
        public Vector3 CurrentBladeLocalOffset => poseOffset;
        /// <summary>Authored pose this frame as (pitch, yaw, roll) degrees in the facing frame, before the guard sway.</summary>
        public Vector3 CurrentPoseEuler => poseEuler;
        /// <summary>The static ready-guard rotation (no sway).</summary>
        public Quaternion GuardRotation => Quaternion.Euler(guardEuler);
        /// <summary>Upper-body twist (degrees, + = clockwise from above) the driver applies to the spine.</summary>
        public float TorsoTwistDegrees { get; private set; }
        /// <summary>Whole-body spin (degrees) the driver applies to the hips during the Whirlwind.</summary>
        public float BodySpinDegrees { get; private set; }
        /// <summary>How far (metres) the driver lowers the hips (Whirlwind stance).</summary>
        public float StanceDrop { get; private set; }
        public float SlashDuration => slashDuration;
        public float ComboWindow => comboWindow;
        public float WhirlwindDuration => whirlwindDuration;

        private void Awake()
        {
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (altFire == null) altFire = GetComponentInParent<PlayerAltFire>();
            if (loadout == null) loadout = GetComponentInParent<PlayerWeaponLoadout>();
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (health == null) health = GetComponentInParent<Health>();
            if (mount == null) mount = GetComponentInParent<PlayerWeaponMount>();
            Evaluate();
        }

        private void OnEnable()
        {
            if (shooter != null) shooter.Slashed += HandleSlash;
            if (altFire != null) altFire.Whirled += HandleWhirl;
            if (loadout != null) loadout.Switched += HandleSwitched;
        }

        private void OnDisable()
        {
            if (shooter != null) shooter.Slashed -= HandleSlash;
            if (altFire != null) altFire.Whirled -= HandleWhirl;
            if (loadout != null) loadout.Switched -= HandleSwitched;
            CancelMove();
        }

        private void HandleSwitched(WeaponId _)
        {
            CancelMove();
            lastSlashTime = -10f;
            Evaluate();
        }

        private void HandleSlash(MeleeSlash _)
        {
            bool combo = LastSwingComboIndex == 0 && Time.time - lastSlashTime <= comboWindow;
            LastSwingComboIndex = combo ? 1 : 0;
            lastSlashTime = Time.time;
            SwingCount++;
            move = Move.Slash;
            moveStart = Time.time;
            Evaluate();
        }

        private void HandleWhirl(WhirlwindSlash _)
        {
            WhirlwindCount++;
            LastSwingComboIndex = -1; // the spin breaks the combo
            move = Move.Whirlwind;
            moveStart = Time.time;
            Evaluate();
        }

        private void CancelMove()
        {
            move = Move.None;
            MoveProgress01 = 0f;
            TorsoTwistDegrees = 0f;
            BodySpinDegrees = 0f;
            StanceDrop = 0f;
        }

        private void Update() => Evaluate();

        // Re-applies the pose if something moved the socket after the mount this frame.
        private void LateUpdate()
        {
            if (mount != null && DrivesSocket && mount.WeaponSocket != null)
                mount.WeaponSocket.localRotation = CurrentBladeLocalRotation;
        }

        private void Evaluate()
        {
            if (!IsBladeEquipped || (health != null && health.IsDead))
            {
                if (move != Move.None) CancelMove();
                poseEuler = Vector3.zero;
                poseOffset = Vector3.zero;
                CurrentBladeLocalRotation = Quaternion.identity;
                return;
            }

            float dt = Time.deltaTime;
            float speed = 0f;
            if (motor != null) { Vector3 v = motor.Velocity; v.y = 0f; speed = v.magnitude; }
            swayPhase += speed * carrySwayPerMetre * dt * Mathf.PI * 2f;
            float moving = Mathf.Clamp01(speed / 2f);
            float breath = Mathf.Sin(Time.time * breathRate * Mathf.PI * 2f) * breathDegrees * (1f - moving);
            float carry = Mathf.Sin(swayPhase) * carrySwayDegrees * moving;
            Vector3 sway = new Vector3(breath + Mathf.Abs(carry) * 0.5f, carry * 0.6f, carry);

            Vector3 delta = Vector3.zero; // (pitch, yaw, roll) added to the guard
            Vector3 offset = Vector3.zero;
            float swayWeight = 1f;
            TorsoTwistDegrees = 0f;
            BodySpinDegrees = 0f;
            StanceDrop = 0f;

            float elapsed = Time.time - moveStart;
            if (move == Move.Slash)
            {
                float u = elapsed / slashDuration;
                if (u >= 1f) CancelMove();
                else
                {
                    MoveProgress01 = u;
                    Sample(LastSwingComboIndex == 1 ? CutLeftToRight : CutRightToLeft, u, out delta, out float twist);
                    TorsoTwistDegrees = twist;
                    float reach = Mathf.Sin(Mathf.Clamp01(u / 0.6f) * Mathf.PI); // arm extends through the cut
                    offset = new Vector3(0f, 0.04f, 0.12f) * reach;
                    swayWeight = 0f;
                }
            }
            else if (move == Move.Whirlwind)
            {
                float total = whirlwindDuration + whirlwindRecover;
                if (elapsed >= total) CancelMove();
                else
                {
                    MoveProgress01 = elapsed / total;
                    float s = Mathf.Clamp01(elapsed / whirlwindDuration);
                    float spin = 360f * (1f - Mathf.Pow(1f - s, 3f)); // ease-out
                    float into = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.05f));
                    float back = elapsed > whirlwindDuration ? Mathf.SmoothStep(1f, 0f, (elapsed - whirlwindDuration) / Mathf.Max(0.001f, whirlwindRecover)) : 1f;
                    float w = into * back;
                    BodySpinDegrees = elapsed < whirlwindDuration ? spin : 0f;
                    StanceDrop = whirlwindStanceDrop * w;
                    // Level blade straight out from the spinning body: cancel the guard pitch/yaw/roll, add the
                    // outward yaw and the body's spin (the socket frame itself does not spin with the hips).
                    Vector3 level = new Vector3(-guardEuler.x + 4f, whirlwindBladeYaw - guardEuler.y + BodySpinDegrees, 90f - guardEuler.z);
                    delta = level * w;
                    offset = new Vector3(0.1f, -0.05f, 0f) * w;
                    swayWeight = 1f - w;
                }
            }

            poseEuler = guardEuler + delta;
            poseOffset = guardOffset + offset;
            CurrentBladeLocalRotation = Quaternion.Euler(poseEuler + sway * swayWeight);
        }

        // Keys: normalised time (0..1 of SlashDuration) and (yaw, pitch, roll, twist) deltas from the guard; each segment is smoothstepped.
        private static void Sample(Key[] keys, float u, out Vector3 pitchYawRoll, out float twist)
        {
            int i = 0;
            while (i < keys.Length - 2 && u > keys[i + 1].t) i++;
            Key a = keys[i], b = keys[i + 1];
            float k = Mathf.Clamp01((u - a.t) / Mathf.Max(0.0001f, b.t - a.t));
            k = k * k * (3f - 2f * k);
            pitchYawRoll = new Vector3(Mathf.Lerp(a.pitch, b.pitch, k), Mathf.Lerp(a.yaw, b.yaw, k), Mathf.Lerp(a.roll, b.roll, k));
            twist = Mathf.Lerp(a.twist, b.twist, k);
        }
    }
}
