using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Keeps the weapon socket on the animated right hand's grip point every frame, while its rotation
    /// stays locked to the body's facing (+Z). Aiming, laser, muzzle flash and shots stay straight even
    /// when Shoot or Hit animations move the hand. Runs after the Animator and PlayerWalkBob, and before
    /// PlayerGunRecoil and PlayerAimLaser.
    /// While the Melee Blade is equipped and a <see cref="PlayerBladeAnimator"/> drives it, the socket instead takes
    /// that animator's facing-frame katana pose (guard, slash arcs, Whirlwind) and grip offset on top of the hand grip,
    /// so the swing is not flattened back to +Z. Guns never get a pose and stay locked straight.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class PlayerWeaponMount : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform weaponSocket;
        [Tooltip("Body frame the socket's rotation is locked to (usually Visual).")]
        [SerializeField] private Transform facing;
        [Tooltip("Grip point distance from the hand bone toward the fist tip (metres).")]
        [SerializeField, Min(0f)] private float gripDistance = 0.06f;
        [Tooltip("Extra offset in the facing frame (metres), for fine alignment.")]
        [SerializeField] private Vector3 gripOffset = Vector3.zero;
        [Tooltip("Optional katana pose provider (found on this object if empty). Only used while the blade is equipped.")]
        [SerializeField] private PlayerBladeAnimator bladeAnimator;

        private Transform hand;
        private Transform handTip;
        private Vector3 baseLocalPosition;

        /// <summary>Socket local position chosen by the mount this frame, before recoil.</summary>
        public Vector3 BaseLocalPosition => baseLocalPosition;
        public Transform Hand => hand;
        public Transform WeaponSocket => weaponSocket;
        /// <summary>True when the socket took the blade animator's pose this frame (Melee Blade equipped).</summary>
        public bool YieldingToBlade { get; private set; }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (facing == null && weaponSocket != null) facing = weaponSocket.parent;
            if (animator != null && animator.isHuman) hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand != null && hand.childCount > 0) handTip = hand.GetChild(0);
            if (weaponSocket != null) baseLocalPosition = weaponSocket.localPosition;
            if (bladeAnimator == null) bladeAnimator = GetComponentInChildren<PlayerBladeAnimator>(true);
        }

        private void LateUpdate() => Apply();

        /// <summary>Moves the socket to the current grip point. Safe to call any time after Awake.</summary>
        public void Apply()
        {
            if (weaponSocket == null || hand == null) return;
            Vector3 along = handTip != null ? (handTip.position - hand.position) : hand.forward;
            Vector3 grip = hand.position + (along.sqrMagnitude > 1e-8f ? along.normalized : Vector3.zero) * gripDistance;
            Quaternion frame = facing != null ? facing.rotation : transform.rotation;
            grip += frame * gripOffset;
            YieldingToBlade = bladeAnimator != null && bladeAnimator.DrivesSocket;
            if (YieldingToBlade) grip += frame * bladeAnimator.CurrentBladeLocalOffset;

            Transform parent = weaponSocket.parent;
            baseLocalPosition = parent != null ? parent.InverseTransformPoint(grip) : grip;
            weaponSocket.localPosition = baseLocalPosition;
            weaponSocket.rotation = YieldingToBlade ? frame * bladeAnimator.CurrentBladeLocalRotation : frame;
        }
    }
}
