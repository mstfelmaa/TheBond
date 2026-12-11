using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// The digital partner automatically zaps the nearest living Digital-domain Health in range.
    /// Only Digital damage is dealt, so physical enemies and the player are never affected.
    /// </summary>
    public class PartnerAutoAttack : MonoBehaviour
    {
        [SerializeField, Min(0f)] float range = 6f;
        [SerializeField, Min(0f)] float damage = 25f;
        [SerializeField, Min(0.05f)] float attackInterval = 0.6f;
        [Tooltip("Optional: the partner's own Health, excluded from targeting.")]
        [SerializeField] Health ownHealth;
        [SerializeField] PartnerFollower follower;
        [SerializeField] LineRenderer beam;
        [SerializeField, Min(0f)] float beamDuration = 0.08f;
        [SerializeField] Vector3 beamOriginOffset = new Vector3(0f, 1.2f, 0f);

        const DamageDomain AttackDomain = DamageDomain.Digital;
        readonly Collider[] _buffer = new Collider[32];
        float _nextAttackTime;
        float _beamOffTime;

        public Health CurrentTarget { get; private set; }

        void Awake()
        {
            if (follower == null) follower = GetComponent<PartnerFollower>();
            if (beam != null) beam.enabled = false;
        }

        bool IsValidTarget(Health h) => h != ownHealth && !h.IsDead && h.Domain == AttackDomain;

        void Update()
        {
            if (beam != null && beam.enabled && Time.time >= _beamOffTime)
                beam.enabled = false;

            if (CurrentTarget == null || !IsValidTarget(CurrentTarget) ||
                FlatMotion.FlatDistance(transform.position, CurrentTarget.transform.position) > range)
            {
                CurrentTarget = CombatTargeting.FindNearest<Health>(transform.position, range, _buffer, IsValidTarget);
            }

            if (follower != null)
                follower.LookTarget = CurrentTarget != null ? CurrentTarget.transform : null;

            if (CurrentTarget == null || Time.time < _nextAttackTime)
                return;

            _nextAttackTime = Time.time + attackInterval;
            Vector3 targetPoint = CurrentTarget.transform.position + Vector3.up * 0.6f;
            CurrentTarget.TryDamage(damage, AttackDomain);
            ShowBeam(targetPoint);
        }

        void ShowBeam(Vector3 targetPoint)
        {
            if (beam == null) return;
            beam.positionCount = 2;
            beam.SetPosition(0, transform.position + beamOriginOffset);
            beam.SetPosition(1, targetPoint);
            beam.enabled = true;
            _beamOffTime = Time.time + beamDuration;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
