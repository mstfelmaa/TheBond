using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Keeps the weapon socket on the animated right hand's grip point every frame, while its rotation
    /// stays locked to the body's facing (+Z). Aiming, laser, muzzle flash and shots stay straight even
    /// when Shoot or Hit animations move the hand. Runs after the Animator and PlayerWalkBob, and before
    /// PlayerGunRecoil and PlayerAimLaser.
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

        private Transform hand;
        private Transform handTip;
        private Vector3 baseLocalPosition;

        /// <summary>Socket local position chosen by the mount this frame, before recoil.</summary>
        public Vector3 BaseLocalPosition => baseLocalPosition;
        public Transform Hand => hand;
        public Transform WeaponSocket => weaponSocket;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (facing == null && weaponSocket != null) facing = weaponSocket.parent;
            if (animator != null && animator.isHuman) hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand != null && hand.childCount > 0) handTip = hand.GetChild(0);
            if (weaponSocket != null) baseLocalPosition = weaponSocket.localPosition;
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

            Transform parent = weaponSocket.parent;
            baseLocalPosition = parent != null ? parent.InverseTransformPoint(grip) : grip;
            weaponSocket.localPosition = baseLocalPosition;
            weaponSocket.rotation = frame;
        }
    }
}
