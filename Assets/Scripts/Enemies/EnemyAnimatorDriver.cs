using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Enemies
{
    /// <summary>
    /// Drives an enemy's Animator from what the body really does:
    /// - Speed comes strictly from real flat displacement (EnemyPursuer.ActualSpeed, else this object's own
    ///   measured displacement, capped by NavMeshAgent.velocity when an agent drives it). Below
    ///   <see cref="idleThreshold"/> it is exactly 0, so a standing enemy is in Idle and never slides.
    /// - animator.speed (playback rate) scales with ground speed so the feet keep pace: the walk clip
    ///   matches <see cref="walkGroundSpeed"/>, the run clip <see cref="runGroundSpeed"/> (the controller
    ///   switches to Run above <see cref="runThreshold"/>). Covers 1.8 - 4.5 m/s; idle/hit/death play at 1x.
    /// - Attack trigger on each contact hit or ranged shot, Hit on accepted non-lethal damage, Death on Died.
    /// Root motion stays off; gameplay owns movement.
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
        [Header("Foot sync")]
        [Tooltip("Below this real speed (m/s) the enemy counts as standing: Speed = 0, Idle, normal playback.")]
        [SerializeField, Min(0f)] float idleThreshold = 0.15f;
        [Tooltip("Ground speed (m/s) at which the Walk clip's feet match the floor at 1x playback.")]
        [SerializeField, Min(0.1f)] float walkGroundSpeed = 1.6f;
        [Tooltip("Ground speed (m/s) at which the Run clip's feet match the floor at 1x playback.")]
        [SerializeField, Min(0.1f)] float runGroundSpeed = 3.4f;
        [Tooltip("The controller's Walk -> Run Speed threshold.")]
        [SerializeField, Min(0f)] float runThreshold = 2.2f;
        [SerializeField] Vector2 playbackRange = new Vector2(0.55f, 1.8f);

        Health _health;
        EnemyPursuer _pursuer;
        NavMeshAgent _agent;
        int _speedId, _attackId, _hitId, _deathId;
        Vector3 _lastPosition;
        float _speed;
        float _lastHealth;
        int _lastHits;
        int _lastShots;

        /// <summary>Smoothed real ground speed sent to the Animator (0 while standing).</summary>
        public float Speed => _speed;
        /// <summary>Unsmoothed real ground speed this frame.</summary>
        public float RawSpeed { get; private set; }
        /// <summary>Current Animator playback rate (1 while idle).</summary>
        public float PlaybackRate => animator != null ? animator.speed : 1f;
        public bool IsMoving => _speed > 0f;
        public float WalkGroundSpeed => walkGroundSpeed;
        public float RunGroundSpeed => runGroundSpeed;
        public float RunThreshold => runThreshold;

        void Awake()
        {
            _health = GetComponent<Health>();
            _pursuer = GetComponent<EnemyPursuer>();
            _agent = GetComponent<NavMeshAgent>();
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
            _speed = 0f;
            animator.speed = 1f;
            animator.SetFloat(_speedId, 0f);
            animator.ResetTrigger(_hitId);
            animator.ResetTrigger(_attackId);
            animator.SetTrigger(_deathId);
        }

        /// <summary>Playback rate that keeps the feet on the floor at <paramref name="groundSpeed"/> m/s.</summary>
        public float PlaybackFor(float groundSpeed)
        {
            if (groundSpeed <= idleThreshold) return 1f;
            float clipSpeed = groundSpeed >= runThreshold ? runGroundSpeed : walkGroundSpeed;
            return Mathf.Clamp(groundSpeed / clipSpeed, playbackRange.x, playbackRange.y);
        }

        float MeasureSpeed(float dt)
        {
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            _lastPosition = transform.position;
            // The pursuer measures its own real displacement (and ignores teleports): prefer it while it runs.
            if (_pursuer != null && _pursuer.isActiveAndEnabled) return _pursuer.ActualSpeed;
            float raw = delta.magnitude / dt;
            if (raw > 25f) return 0f; // warp, not walking
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh) raw = Mathf.Min(raw, _agent.velocity.magnitude + 0.75f);
            return raw;
        }

        void LateUpdate()
        {
            if (animator == null || _health.IsDead) return;
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                float raw = MeasureSpeed(dt);
                RawSpeed = raw;
                if (raw <= idleThreshold)
                {
                    // Standing: snap to a true zero (no slow-decaying speed that keeps the legs walking).
                    _speed = Mathf.MoveTowards(_speed, 0f, dt * 12f);
                    if (_speed < idleThreshold) _speed = 0f;
                }
                else
                {
                    float k = speedSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-dt / speedSmoothing);
                    _speed = Mathf.Lerp(_speed, raw, k);
                }
                animator.SetFloat(_speedId, _speed);
                animator.speed = PlaybackFor(_speed);
            }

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
