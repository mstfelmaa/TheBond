using TheBond.Combat;
using TheBond.Partner;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Enemies
{
    /// <summary>
    /// Digital disruptor: every few seconds it blinks to a flanking spot beside its target, then
    /// emits an expanding violet-crimson pulse ring. A partner caught in the pulse cannot attack for a
    /// short moment (it is never damaged, so arenas stay winnable). Its glow light pulses constantly.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class EnemyDisruptor : MonoBehaviour
    {
        [SerializeField] EnemyPursuer pursuer;
        [SerializeField, Min(0.5f)] float blinkInterval = 3.5f;
        [Tooltip("Sideways distance from the target to blink to (alternates left/right).")]
        [SerializeField, Min(0.5f)] float flankOffset = 3f;
        [SerializeField, Min(0f)] float pulseRadius = 4f;
        [SerializeField, Min(0f)] float pulseDelay = 0.25f;
        [SerializeField, Min(0f)] float disruptSeconds = 0.8f;
        [SerializeField] Material pulseMaterial;
        [SerializeField] Color pulseColor = new Color(0.85f, 0.15f, 0.65f, 1f);
        [SerializeField] ParticleSystem blinkBurst;
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] Light pulseLight;
        [SerializeField, Min(0f)] float lightPulseFrequency = 1.6f;

        Health _health;
        float _nextBlink;
        float _pulseAt = -1f;
        float _side = 1f;
        float _baseLight;
        readonly Collider[] _overlap = new Collider[16];
        readonly Collider[] _pulseHits = new Collider[32];

        /// <summary>Raised right after each disruption pulse (bosses chain their next attack off it).</summary>
        public event System.Action Pulsed;

        public int Blinks { get; private set; }
        public int Pulses { get; private set; }
        public Vector3 LastBlinkFrom { get; private set; }
        public Vector3 LastBlinkTo { get; private set; }

        void Awake()
        {
            _health = GetComponent<Health>();
            if (pursuer == null) pursuer = GetComponent<EnemyPursuer>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (pulseLight == null) { Transform g = transform.Find("GlowLight"); if (g != null) pulseLight = g.GetComponent<Light>(); }
            if (pulseLight != null) _baseLight = pulseLight.intensity;
            _nextBlink = Time.time + blinkInterval * 0.6f;
            _side = (GetInstanceID() & 1) == 0 ? 1f : -1f;
        }

        void OnDisable()
        {
            if (pulseLight != null) pulseLight.intensity = _baseLight;
        }

        void Update()
        {
            if (_health.IsDead) return;
            if (pulseLight != null)
                pulseLight.intensity = _baseLight * (0.7f + 0.6f * (0.5f + 0.5f * Mathf.Sin(Time.time * lightPulseFrequency * Mathf.PI * 2f)));

            if (_pulseAt >= 0f && Time.time >= _pulseAt)
            {
                _pulseAt = -1f;
                Pulse();
            }

            Transform target = pursuer != null ? pursuer.Target : null;
            if (target == null || Time.time < _nextBlink) return;
            _nextBlink = Time.time + blinkInterval;
            Blink(target);
        }

        void Blink(Transform target)
        {
            Vector3 toMe = transform.position - target.position; toMe.y = 0f;
            if (toMe.sqrMagnitude < 0.01f) toMe = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, toMe.normalized) * _side;
            _side = -_side;
            Vector3 spot = target.position + side * flankOffset + toMe.normalized * 1.2f;
            spot.y = transform.position.y;
            if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) spot.y = hit.position.y;
            if (Blocked(spot)) { spot = target.position - side * flankOffset + toMe.normalized * 1.2f; spot.y = transform.position.y; if (Blocked(spot)) return; }

            LastBlinkFrom = transform.position;
            SpawnBurst(transform.position);
            if (pursuer != null) pursuer.Teleport(spot); else transform.position = spot;
            LastBlinkTo = transform.position;
            SpawnBurst(transform.position);
            Blinks++;
            if (combatAudio != null) combatAudio.Play(CombatSfx.DisruptorBlink);
            _pulseAt = Time.time + pulseDelay;
        }

        bool Blocked(Vector3 spot)
        {
            int n = Physics.OverlapSphereNonAlloc(spot + Vector3.up * 0.9f, 0.45f, _overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (_overlap[i] != null && !_overlap[i].transform.IsChildOf(transform) && _overlap[i].GetComponentInParent<Health>() == null)
                    return true;
            return false;
        }

        void SpawnBurst(Vector3 at)
        {
            if (blinkBurst == null) return;
            ParticleSystem b = Instantiate(blinkBurst, at + Vector3.up, Quaternion.identity);
            var main = b.main; main.stopAction = ParticleSystemStopAction.Destroy;
            b.Play(true);
        }

        void Pulse()
        {
            Pulses++;
            ExpandingRing.Spawn(transform.position, pulseRadius, 0.5f, pulseColor, 0.3f, pulseMaterial);
            if (combatAudio != null) combatAudio.Play(CombatSfx.DisruptorPulse);
            int n = Physics.OverlapSphereNonAlloc(transform.position, pulseRadius, _pulseHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                if (_pulseHits[i] == null) continue;
                var partner = _pulseHits[i].GetComponentInParent<PartnerAutoAttack>();
                if (partner != null) partner.Disrupt(disruptSeconds);
            }
            Pulsed?.Invoke();
        }
    }
}
