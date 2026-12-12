using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Drives an enemy's Animator: flat movement speed, an attack trigger on each successful
    /// contact hit, a hit trigger on accepted non-lethal damage and a death trigger on Died.
    /// Health has no damage event, so damage and hits are detected by polling (same as the other
    /// feedback components). Root motion stays off; gameplay owns movement.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class EnemyAnimatorDriver : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] EnemyContactAttack contactAttack;
        [SerializeField] EnemyRangedAttack rangedAttack;
        [SerializeField] string speedParameter = "Speed";
        [SerializeField] string attackTrigger = "Attack";
        [SerializeField] string hitTrigger = "Hit";
        [SerializeField] string deathTrigger = "Death";
        [SerializeField, Min(0f)] float speedSmoothing = 0.1f;

        Health _health;
        int _speedId, _attackId, _hitId, _deathId;
        Vector3 _lastPosition;
        float _speed;
        float _lastHealth;
        int _lastHits;
        int _lastShots;

        public float Speed => _speed;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (contactAttack == null) contactAttack = GetComponent<EnemyContactAttack>();
            if (rangedAttack == null) rangedAttack = GetComponent<EnemyRangedAttack>();
            _speedId = Animator.StringToHash(speedParameter);
            _attackId = Animator.StringToHash(attackTrigger);
            _hitId = Animator.StringToHash(hitTrigger);
            _deathId = Animator.StringToHash(deathTrigger);
            if (animator != null) animator.applyRootMotion = false;
            _lastHealth = _health.CurrentHealth;
            _lastPosition = transform.position;
            // Subscribed for the object's lifetime: EnemyDeathHandler disables behaviours on death.
            _health.Died += OnDied;
        }

        void OnDestroy()
        {
            if (_health != null) _health.Died -= OnDied;
        }

        void OnDied(Health _)
        {
            if (animator == null) return;
            animator.SetFloat(_speedId, 0f);
            animator.ResetTrigger(_hitId);
            animator.ResetTrigger(_attackId);
            animator.SetTrigger(_deathId);
        }

        void LateUpdate()
        {
            if (animator == null || _health.IsDead) return;
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                Vector3 delta = transform.position - _lastPosition;
                delta.y = 0f;
                float k = speedSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-dt / speedSmoothing);
                _speed = Mathf.Lerp(_speed, delta.magnitude / dt, k);
                animator.SetFloat(_speedId, _speed);
            }
            _lastPosition = transform.position;

            float current = _health.CurrentHealth;
            if (current < _lastHealth) animator.SetTrigger(_hitId);
            _lastHealth = current;

            if (contactAttack != null && contactAttack.SuccessfulHits != _lastHits)
            {
                _lastHits = contactAttack.SuccessfulHits;
                animator.SetTrigger(_attackId);
            }

            if (rangedAttack != null && rangedAttack.ShotsFired != _lastShots)
            {
                _lastShots = rangedAttack.ShotsFired;
                animator.SetTrigger(_attackId);
            }
        }
    }
}
