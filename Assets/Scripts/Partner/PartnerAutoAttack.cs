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

        [Header("Buff / debuff visual")]
        [Tooltip("Partner glow light tinted by SetBuffVisual. Empty = child named GlowLight.")]
        [SerializeField] Light buffLight;
        [SerializeField] Color boostedLightColor = new Color(0.55f, 1f, 1f);
        [SerializeField, Min(0f)] float boostedLightScale = 1.7f;
        [SerializeField] Color debuffedLightColor = new Color(1f, 0.25f, 0.45f);
        [SerializeField, Min(0f)] float debuffedLightScale = 0.55f;
        [SerializeField, Min(0f)] float boostedBeamWidthScale = 1.35f;
        [SerializeField, Min(0f)] float debuffedBeamWidthScale = 0.6f;

        float _damageMultiplier = 1f, _fireRateMultiplier = 1f, _rangeMultiplier = 1f;
        Color _baseLightColor;
        float _baseLightIntensity;
        Gradient _baseBeamGradient;

        /// <summary>Runtime damage scale for upgrades/Bond buffs (1 = authored damage, never below 0).</summary>
        public float DamageMultiplier { get => _damageMultiplier; set => _damageMultiplier = Mathf.Max(0f, value); }
        /// <summary>Runtime attack-rate scale: 2 attacks twice as often (clamped to at least 0.05).</summary>
        public float FireRateMultiplier { get => _fireRateMultiplier; set => _fireRateMultiplier = Mathf.Max(0.05f, value); }
        /// <summary>Runtime targeting-range scale (never below 0).</summary>
        public float RangeMultiplier { get => _rangeMultiplier; set => _rangeMultiplier = Mathf.Max(0f, value); }

        public float EffectiveDamage => damage * _damageMultiplier;
        public float EffectiveInterval => attackInterval / _fireRateMultiplier;
        public float EffectiveRange => range * _rangeMultiplier;

        public bool IsBoosted { get; private set; }
        public bool IsDebuffed { get; private set; }

        /// <summary>
        /// Visual state for buffs/debuffs: boosted = brighter cyan glow and wider beam; debuffed =
        /// dim red-magenta glitch glow and thin beam; both = debuff look wins. Stats are separate
        /// (set the multipliers); this only changes how the partner reads.
        /// </summary>
        public void SetBuffVisual(bool boosted, bool debuffed)
        {
            IsBoosted = boosted;
            IsDebuffed = debuffed;
            if (buffLight != null)
            {
                buffLight.color = debuffed ? debuffedLightColor : boosted ? boostedLightColor : _baseLightColor;
                buffLight.intensity = _baseLightIntensity * (debuffed ? debuffedLightScale : boosted ? boostedLightScale : 1f);
            }
            if (beam != null && _baseBeamGradient != null)
            {
                if (!debuffed && !boosted) { beam.colorGradient = _baseBeamGradient; return; }
                Color tint = debuffed ? debuffedLightColor : Color.white;
                var g = new Gradient();
                var keys = _baseBeamGradient.colorKeys;
                for (int i = 0; i < keys.Length; i++) keys[i].color = Color.Lerp(keys[i].color, tint, debuffed ? 0.6f : 0.35f);
                g.SetKeys(keys, _baseBeamGradient.alphaKeys);
                beam.colorGradient = g;
            }
        }

        float BeamWidthScale => IsDebuffed ? debuffedBeamWidthScale : IsBoosted ? boostedBeamWidthScale : 1f;

        /// <summary>Raised after each accepted hit (the beam and zap play at the same moment).</summary>
        public event System.Action<Health> Attacked;

        /// <summary>Number of accepted hits (for tests and debugging).</summary>
        public int SuccessfulAttacks { get; private set; }

        void Awake()
        {
            if (follower == null) follower = GetComponent<PartnerFollower>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (beam != null)
            {
                beam.enabled = false;
                _baseBeamGradient = beam.colorGradient;
            }
            if (buffLight == null)
            {
                Transform glow = transform.Find("GlowLight");
                if (glow != null) buffLight = glow.GetComponent<Light>();
            }
            if (buffLight != null)
            {
                _baseLightColor = buffLight.color;
                _baseLightIntensity = buffLight.intensity;
            }
        }

        bool IsValidTarget(Health h) => h != ownHealth && !h.IsDead && h.Domain == AttackDomain;

        void Update()
        {
            UpdateBeam();

            if (CurrentTarget == null || !IsValidTarget(CurrentTarget) ||
                FlatMotion.FlatDistance(transform.position, CurrentTarget.transform.position) > EffectiveRange)
            {
                CurrentTarget = CombatTargeting.FindNearest<Health>(transform.position, EffectiveRange, _buffer, IsValidTarget);
            }

            if (follower != null)
                follower.LookTarget = CurrentTarget != null ? CurrentTarget.transform : null;

            if (CurrentTarget == null || Time.time < _nextAttackTime)
                return;

            _nextAttackTime = Time.time + EffectiveInterval;
            Transform hitTarget = CurrentTarget.transform;
            if (CurrentTarget.TryDamage(EffectiveDamage, AttackDomain))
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
            beam.widthMultiplier = beamStartWidth * BeamWidthScale * Mathf.Clamp01(remaining / beamDuration);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
