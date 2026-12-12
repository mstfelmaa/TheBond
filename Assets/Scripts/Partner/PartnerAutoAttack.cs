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
        [Tooltip("How long the beam stays visible. It tracks the target and thins out over this time.")]
        [SerializeField, Min(0f)] float beamDuration = 0.18f;
        [Tooltip("Beam width multiplier at the moment of the hit; shrinks to 0 by the end of beamDuration.")]
        [SerializeField, Min(0f)] float beamStartWidth = 1.6f;
        [SerializeField] Vector3 beamTargetOffset = new Vector3(0f, 0.9f, 0f);
        [Tooltip("Optional: plays the digital zap when an attack lands.")]
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] Vector3 beamOriginOffset = new Vector3(0f, 1.2f, 0f);

        const DamageDomain AttackDomain = DamageDomain.Digital;
        readonly Collider[] _buffer = new Collider[32];
        float _nextAttackTime;
        float _beamOffTime;
        Transform _beamTarget;
        Vector3 _beamEndPoint;

        public Health CurrentTarget { get; private set; }

        /// <summary>Raised after each accepted hit (the beam and zap play at the same moment).</summary>
        public event System.Action<Health> Attacked;

        /// <summary>Number of accepted hits (for tests and debugging).</summary>
        public int SuccessfulAttacks { get; private set; }

        void Awake()
        {
            if (follower == null) follower = GetComponent<PartnerFollower>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (beam != null) beam.enabled = false;
        }

        bool IsValidTarget(Health h) => h != ownHealth && !h.IsDead && h.Domain == AttackDomain;

        void Update()
        {
            UpdateBeam();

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
            Transform hitTarget = CurrentTarget.transform;
            if (CurrentTarget.TryDamage(damage, AttackDomain))
            {
                ShowBeam(hitTarget);
                if (combatAudio != null) combatAudio.Play(CombatSfx.DigitalZap);
                SuccessfulAttacks++;
                Attacked?.Invoke(CurrentTarget);
            }
        }

        /// <summary>True while the attack beam is visible (for tests and debugging).</summary>
        public bool IsBeamVisible => beam != null && beam.enabled;

        void ShowBeam(Transform target)
        {
            if (beam == null) return;
            _beamTarget = target;
            _beamEndPoint = target.position + beamTargetOffset;
            _beamOffTime = Time.time + beamDuration;
            beam.positionCount = 2;
            beam.enabled = true;
            UpdateBeam();
        }

        void UpdateBeam()
        {
            if (beam == null || !beam.enabled)
                return;
            float remaining = _beamOffTime - Time.time;
            if (remaining <= 0f || beamDuration <= 0f)
            {
                beam.enabled = false;
                _beamTarget = null;
                return;
            }
            if (_beamTarget != null) // follow the target while it lives; keep the last point if it was removed
                _beamEndPoint = _beamTarget.position + beamTargetOffset;
            beam.SetPosition(0, transform.position + beamOriginOffset);
            beam.SetPosition(1, _beamEndPoint);
            beam.widthMultiplier = beamStartWidth * Mathf.Clamp01(remaining / beamDuration);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
