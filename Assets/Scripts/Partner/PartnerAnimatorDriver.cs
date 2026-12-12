using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// Drives the partner's Animator from what the partner actually does: flat movement speed
    /// (measured from the root, so it works whatever moves it) and an attack trigger on every
    /// accepted <see cref="PartnerAutoAttack"/> hit. Root motion stays off; gameplay owns movement.
    /// </summary>
    public class PartnerAnimatorDriver : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] PartnerAutoAttack autoAttack;
        [SerializeField] string speedParameter = "Speed";
        [SerializeField] string attackTrigger = "Attack";
        [Tooltip("Smoothing time for the measured speed, in seconds.")]
        [SerializeField, Min(0f)] float speedSmoothing = 0.1f;

        int _speedId;
        int _attackId;
        Vector3 _lastPosition;
        float _speed;

        /// <summary>Smoothed flat speed fed to the Animator, in m/s.</summary>
        public float Speed => _speed;

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (autoAttack == null) autoAttack = GetComponent<PartnerAutoAttack>();
            _speedId = Animator.StringToHash(speedParameter);
            _attackId = Animator.StringToHash(attackTrigger);
            if (animator != null) animator.applyRootMotion = false;
        }

        void OnEnable()
        {
            _lastPosition = transform.position;
            if (autoAttack != null) autoAttack.Attacked += OnAttacked;
        }

        void OnDisable()
        {
            if (autoAttack != null) autoAttack.Attacked -= OnAttacked;
        }

        void OnAttacked(TheBond.Shared.Health _)
        {
            if (animator != null && animator.isActiveAndEnabled) animator.SetTrigger(_attackId);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            _lastPosition = transform.position;
            float k = speedSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-dt / speedSmoothing);
            _speed = Mathf.Lerp(_speed, delta.magnitude / dt, k);
            if (animator != null && animator.isActiveAndEnabled) animator.SetFloat(_speedId, _speed);
        }
    }
}
