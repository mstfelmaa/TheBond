using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// The Operative's link to the Digital Partner. Tracks the Partner's position (assigned with <see cref="Partner"/>,
    /// or found by name "DigitalPartner") for proximity features:
    /// Soul Dash: a dash started within <see cref="SoulDashRange"/> of the Partner adds bonus dash i-frames and
    /// <see cref="SoulOverchargeDuration"/> s of Soul Overcharge, during which PlayerShooter's bolts, pellets and blade hit
    /// both Physical and Digital enemies (Health.TryDamageAnyDomain) and glow cyan-gold.
    /// It never moves or damages the Partner.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerSoulLink : MonoBehaviour
    {
        public const string PartnerObjectName = "DigitalPartner";

        [SerializeField] private Transform partner;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private Health health;

        [Header("Soul Dash")]
        [SerializeField, Min(0f)] private float soulDashRange = 1.8f;
        [SerializeField, Min(0f)] private float bonusIFrames = 0.35f;
        [SerializeField, Min(0f)] private float soulOverchargeDuration = 4.5f;
        [Tooltip("Optional base material for the Soul Dash ring (HDR unlit).")]
        [SerializeField] private Material ringMaterial;
        [SerializeField] private Color overchargeColor = new Color(2.4f, 5.2f, 5.4f, 1f);
        [SerializeField] private Color overchargeGold = new Color(6f, 4.4f, 1.2f, 1f);

        [Tooltip("Seconds between name lookups while no Partner is assigned.")]
        [SerializeField, Min(0.05f)] private float findInterval = 0.5f;

        private float overchargeRemaining;
        private float nextFindTime;

        /// <summary>The Partner's transform (null when none). Setting it overrides the name lookup.</summary>
        public Transform Partner
        {
            get { ResolvePartner(); return partner; }
            set { partner = value; }
        }

        public float SoulDashRange => soulDashRange;
        public float BonusIFrames => bonusIFrames;
        public float SoulOverchargeDuration => soulOverchargeDuration;
        /// <summary>HUD/VFX: true while Soul Overcharge lasts.</summary>
        public bool IsSoulOvercharged => overchargeRemaining > 0f && (health == null || !health.IsDead);
        public float SoulOverchargeRemaining => Mathf.Max(0f, overchargeRemaining);
        public float SoulOverchargeNormalized => soulOverchargeDuration > 0f ? Mathf.Clamp01(SoulOverchargeRemaining / soulOverchargeDuration) : 0f;
        /// <summary>Bright cyan for Soul-charged attacks.</summary>
        public Color OverchargeColor => overchargeColor;
        /// <summary>Gold accent for Soul-charged attacks.</summary>
        public Color OverchargeGold => overchargeGold;
        public int SoulDashCount { get; private set; }

        /// <summary>Raised when a Soul Dash starts Soul Overcharge.</summary>
        public event Action SoulDashTriggered;
        /// <summary>Raised when Soul Overcharge runs out.</summary>
        public event Action SoulOverchargeEnded;

        private void Awake()
        {
            if (motor == null) motor = GetComponent<PlayerMotor>();
            if (health == null) health = GetComponent<Health>();
        }

        private void OnEnable()
        {
            if (motor != null) motor.DashStarted += HandleDash;
        }

        private void OnDisable()
        {
            if (motor != null) motor.DashStarted -= HandleDash;
        }

        private void Update()
        {
            if (overchargeRemaining <= 0f) return;
            overchargeRemaining -= Time.deltaTime;
            if (overchargeRemaining <= 0f)
            {
                overchargeRemaining = 0f;
                SoulOverchargeEnded?.Invoke();
            }
        }

        /// <summary>Flat (XZ) distance to the Partner, or +infinity when there is none.</summary>
        public float DistanceToPartner()
        {
            Transform p = Partner;
            if (p == null) return float.PositiveInfinity;
            Vector3 d = p.position - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        /// <summary>True when a Partner exists within range metres (XZ).</summary>
        public bool IsPartnerWithin(float range) => DistanceToPartner() <= range;

        /// <summary>Starts (or refreshes) Soul Overcharge for seconds. Ignored when dead.</summary>
        public void GrantSoulOvercharge(float seconds)
        {
            if (!(seconds > 0f) || (health != null && health.IsDead)) return;
            overchargeRemaining = Mathf.Max(overchargeRemaining, seconds);
        }

        private void HandleDash(Vector3 _)
        {
            if (!IsPartnerWithin(soulDashRange)) return;
            if (motor != null) motor.AddIFrames(bonusIFrames);
            GrantSoulOvercharge(soulOverchargeDuration);
            SoulDashCount++;
            Vector3 c = transform.position;
            PlayerVfx.Ring("VFX_SoulDash", ringMaterial, overchargeColor, c, soulDashRange, 0.12f, 0.32f);
            PlayerVfx.Ring("VFX_SoulDashGold", ringMaterial, overchargeGold, c, soulDashRange * 0.6f, 0.07f, 0.26f);
            SoulDashTriggered?.Invoke();
        }

        private void ResolvePartner()
        {
            if (partner != null || Time.unscaledTime < nextFindTime) return;
            nextFindTime = Time.unscaledTime + findInterval;
            GameObject go = GameObject.Find(PartnerObjectName);
            if (go == null) go = GameObject.Find(PartnerObjectName + "(Clone)");
            if (go != null) partner = go.transform;
        }
    }
}
