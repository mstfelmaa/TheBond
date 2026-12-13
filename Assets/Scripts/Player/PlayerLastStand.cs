using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Player
{
    /// <summary>
    /// Last Stand: once per sector/run, a hit that would kill the Operative is cancelled through
    /// Health.BeforeFatalDamage. She is healed to <see cref="HealFraction"/> of MaxHealth, gets brief i-frames, and a
    /// bright cyan pulse knocks nearby enemies back with a heavy camera shake. <see cref="LastStandTriggered"/> carries
    /// how long the Partner goes offline (the Partner side reacts; this never touches it).
    /// Integration calls <see cref="ResetLastStand"/> at the start of each sector.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerLastStand : MonoBehaviour
    {
        [SerializeField] private Health health;
        [Tooltip("Optional; the Partner is never knocked back. Leave empty to use one on this object.")]
        [SerializeField] private PlayerSoulLink soulLink;
        [Tooltip("Optional; Overload Shield gets the first chance to absorb a lethal hit, Heavy Caliber widens the push.")]
        [SerializeField] private PlayerUpgradeEffects upgradeEffects;

        [SerializeField, Range(0.01f, 1f)] private float healFraction = 0.5f;
        [SerializeField, Min(0f)] private float invulnerableSeconds = 1.5f;
        [Tooltip("Seconds the Partner is offline after Last Stand (sent with LastStandTriggered).")]
        [SerializeField, Min(0f)] private float partnerOfflineSeconds = 12f;

        [Header("Pulse")]
        [SerializeField, Min(0f)] private float pulseRadius = 4.5f;
        [Tooltip("Metres enemies in the pulse are pushed away (Rigidbodies get an equivalent impulse).")]
        [SerializeField, Min(0f)] private float knockbackDistance = 2.2f;
        [SerializeField, Min(0f)] private float shakeAmplitude = 0.35f;
        [SerializeField, Min(0f)] private float shakeDuration = 0.35f;
        [SerializeField] private Material pulseMaterial;
        [SerializeField] private Color pulseColor = new Color(1.2f, 6f, 7f, 1f);
        [SerializeField] private Color pulseCoreColor = new Color(5f, 6f, 6.5f, 1f);

        private readonly Collider[] overlap = new Collider[64];
        private readonly System.Collections.Generic.HashSet<Transform> pushed = new System.Collections.Generic.HashSet<Transform>();
        private float invulnerableRemaining;
        private bool grantedInvulnerability;
        private bool subscribed;

        /// <summary>Raised when Last Stand saves the Operative, with the Partner offline duration (seconds).</summary>
        public static event Action<float> LastStandTriggered;

        /// <summary>HUD: true while Last Stand is still unused this sector/run.</summary>
        public bool LastStandAvailable { get; private set; } = true;
        public bool IsLastStandInvulnerable => invulnerableRemaining > 0f;
        public float HealFraction => healFraction;
        public float InvulnerableSeconds => invulnerableSeconds;
        public float PartnerOfflineSeconds => partnerOfflineSeconds;
        public int TriggerCount { get; private set; }
        /// <summary>Enemies pushed by the last pulse.</summary>
        public int LastPulseKnockbacks { get; private set; }
        /// <summary>Enemies in the last pulse skipped for knockback because they report IsKnockbackImmune.</summary>
        public int LastPulseImmuneSkips { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => LastStandTriggered = null;

        private void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (upgradeEffects == null) upgradeEffects = GetComponent<PlayerUpgradeEffects>();
        }

        private void OnEnable()
        {
            if (health != null && !subscribed) { health.BeforeFatalDamage += HandleFatal; subscribed = true; }
        }

        private void OnDisable()
        {
            if (health != null && subscribed) { health.BeforeFatalDamage -= HandleFatal; subscribed = false; }
            EndInvulnerability();
        }

        private void Update()
        {
            if (invulnerableRemaining <= 0f) return;
            invulnerableRemaining -= Time.deltaTime;
            if (invulnerableRemaining <= 0f) EndInvulnerability();
        }

        /// <summary>Makes Last Stand available again (new sector or run).</summary>
        public void ResetLastStand() => LastStandAvailable = true;

        private bool HandleFatal()
        {
            if (!LastStandAvailable || health == null) return false;
            if (upgradeEffects != null && upgradeEffects.isActiveAndEnabled && upgradeEffects.TryAbsorbFatal()) return true; // shield gate first
            LastStandAvailable = false;
            TriggerCount++;

            float target = health.MaxHealth * healFraction;
            float missing = target - health.CurrentHealth;
            if (missing > 0f) health.TryHeal(missing);

            if (invulnerableSeconds > 0f)
            {
                invulnerableRemaining = invulnerableSeconds;
                if (!health.IsInvulnerable) { health.IsInvulnerable = true; grantedInvulnerability = true; }
            }

            Vector3 c = transform.position;
            LastPulseKnockbacks = Knockback(c);
            PlayerVfx.Ring("VFX_LastStandPulse", pulseMaterial, pulseColor, c, pulseRadius, 0.22f, 0.45f);
            PlayerVfx.Ring("VFX_LastStandCore", pulseMaterial, pulseCoreColor, c, pulseRadius * 0.55f, 0.12f, 0.32f);
            PlayerCameraShake.TriggerGlobalShake(shakeAmplitude, shakeDuration);
            LastStandTriggered?.Invoke(partnerOfflineSeconds);
            return true;
        }

        // Pushes every living mobile enemy (a Health with a NavMeshAgent or a dynamic Rigidbody) in the pulse straight
        // away from the Operative. Static props (ExplosiveNode, LootCache), the Partner and the player stay put.
        private int Knockback(Vector3 center)
        {
            LastPulseImmuneSkips = 0;
            if (!(pulseRadius > 0f) || !(knockbackDistance > 0f)) return 0;
            float distance = knockbackDistance * (upgradeEffects != null ? upgradeEffects.ImpactMultiplier : 1f);
            pushed.Clear();
            Transform ownRoot = transform.root;
            int count = Physics.OverlapSphereNonAlloc(center, pulseRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlap[i];
                if (col == null || col.transform.root == ownRoot) continue;
                Health h = col.GetComponentInParent<Health>();
                if (h == null || h.IsDead || pushed.Contains(h.transform)) continue;
                Transform partner = soulLink != null ? soulLink.Partner : null;
                if (partner != null && (h.transform.IsChildOf(partner) || partner.IsChildOf(h.transform))) continue;
                Rigidbody rb = h.GetComponentInParent<Rigidbody>();
                NavMeshAgent agent = h.GetComponentInParent<NavMeshAgent>();
                bool dynamicBody = rb != null && !rb.isKinematic;
                if (!dynamicBody && agent == null) continue;
                if (PlayerKnockbackImmunity.IsImmune(h)) { LastPulseImmuneSkips++; pushed.Add(h.transform); continue; }
                pushed.Add(h.transform);

                Vector3 away = h.transform.position - center; away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = transform.forward;
                away.y = 0f;
                Vector3 offset = away.normalized * distance;

                if (dynamicBody) rb.linearVelocity += offset * 6f; // immediate shove, same as a VelocityChange impulse
                else if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(offset);
                else h.transform.position += offset;
            }
            if (count > 0) Physics.SyncTransforms();
            return pushed.Count - LastPulseImmuneSkips;
        }

        private void EndInvulnerability()
        {
            invulnerableRemaining = 0f;
            if (grantedInvulnerability && health != null) health.IsInvulnerable = false;
            grantedInvulnerability = false;
        }
    }
}
