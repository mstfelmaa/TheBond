using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Melee/contact damage while the pursuer is in range. Damage uses this enemy's own Health domain,
    /// so a physical enemy can only hurt physical targets (the player) and never the digital partner.
    /// </summary>
    [RequireComponent(typeof(EnemyPursuer))]
    public class EnemyContactAttack : MonoBehaviour
    {
        [Tooltip("Health that is damaged. Leave empty to use the Health on the pursuer's target.")]
        [SerializeField] Health targetHealth;
        [Tooltip("This enemy's Health; its Domain is the damage domain.")]
        [SerializeField] Health ownHealth;
        [SerializeField] bool dealsDamage = true;
        [SerializeField, Min(0f)] float damage = 10f;
        [SerializeField, Min(0.05f)] float attackInterval = 1f;

        EnemyPursuer _pursuer;
        float _nextAttackTime;

        public int SuccessfulHits { get; private set; }

        void Awake()
        {
            _pursuer = GetComponent<EnemyPursuer>();
            if (ownHealth == null)
                ownHealth = GetComponent<Health>();
        }

        void Update()
        {
            if (!dealsDamage || ownHealth == null || ownHealth.IsDead || !_pursuer.IsInRange)
                return;

            Health target = targetHealth != null ? targetHealth
                : _pursuer.Target != null ? _pursuer.Target.GetComponentInParent<Health>() : null;
            if (target == null || target.IsDead || Time.time < _nextAttackTime)
                return;

            _nextAttackTime = Time.time + attackInterval;
            if (target.TryDamage(damage, ownHealth.Domain))
                SuccessfulHits++;
        }
    }
}
