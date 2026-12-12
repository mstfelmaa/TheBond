using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Telegraphed radial burst: a charge-up (light swell + shrinking warning ring) and then a ring of
    /// slow, avoidable projectiles in every direction. If an <see cref="EnemyDisruptor"/> sits on the
    /// same enemy, the burst is scheduled between its pulses, so the pattern alternates
    /// blink → pulse → burst; otherwise it fires on its own interval.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class EnemyRadialBurst : MonoBehaviour
    {
        [SerializeField] EnemyProjectile projectilePrefab;
        [SerializeField, Min(3)] int projectileCount = 12;
        [SerializeField, Min(0f)] float projectileDamage = 10f;
        [SerializeField] float muzzleHeight = 1.2f;
        [SerializeField, Min(0f)] float muzzleRadius = 0.9f;
        [SerializeField, Min(0.05f)] float telegraphTime = 0.7f;
        [Tooltip("Seconds after a disruptor pulse before the telegraph starts.")]
        [SerializeField, Min(0f)] float delayAfterPulse = 1.4f;
        [Tooltip("Used only when there is no EnemyDisruptor.")]
        [SerializeField, Min(0.5f)] float interval = 4f;
        [SerializeField] EnemyPursuer pursuer;
        [SerializeField] EnemyDisruptor disruptor;
        [SerializeField] Light chargeLight;
        [SerializeField, Min(1f)] float chargeLightBoost = 3.5f;
        [SerializeField] Material warningMaterial;
        [SerializeField] Color warningColor = new Color(0.55f, 0.25f, 1f, 1f);
        [SerializeField] TheBond.Combat.CombatAudio combatAudio;

        Health _health;
        float _startAt = -1f;
        float _fireAt = -1f;
        float _baseLight;
        float _volleyOffset;

        public bool IsTelegraphing => _fireAt >= 0f;
        public int Bursts { get; private set; }
        public int ProjectilesFired { get; private set; }
        public float TelegraphTime => telegraphTime;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (pursuer == null) pursuer = GetComponent<EnemyPursuer>();
            if (disruptor == null) disruptor = GetComponent<EnemyDisruptor>();
            if (combatAudio == null) combatAudio = GetComponent<TheBond.Combat.CombatAudio>();
            if (chargeLight != null) _baseLight = chargeLight.intensity;
            if (disruptor == null) _startAt = Time.time + interval;
        }

        void OnEnable() { if (disruptor != null) disruptor.Pulsed += OnPulsed; }
        void OnDisable()
        {
            if (disruptor != null) disruptor.Pulsed -= OnPulsed;
            _fireAt = -1f;
            if (chargeLight != null && _baseLight > 0f) chargeLight.intensity = _baseLight;
        }

        void OnPulsed() { if (!IsTelegraphing) _startAt = Time.time + delayAfterPulse; }

        /// <summary>Starts the telegraph now (tests, scripted moments).</summary>
        public void BeginTelegraph()
        {
            if (IsTelegraphing || _health.IsDead) return;
            _startAt = -1f;
            _fireAt = Time.time + telegraphTime;
            if (combatAudio != null) combatAudio.Play(TheBond.Combat.CombatSfx.DisruptorBlink);
            // Shrinking-in warning ring reads as "charging", then the burst goes out.
            TheBond.Combat.ExpandingRing.Spawn(transform.position, muzzleRadius + 1.2f, telegraphTime, warningColor, 0.12f, warningMaterial);
        }

        void Update()
        {
            if (_health.IsDead) return;
            if (_startAt >= 0f && Time.time >= _startAt && (pursuer == null || pursuer.Target != null))
                BeginTelegraph();
            if (!IsTelegraphing) return;

            float t = 1f - Mathf.Clamp01((_fireAt - Time.time) / telegraphTime);
            if (chargeLight != null && _baseLight > 0f)
                chargeLight.intensity = _baseLight * (1f + (chargeLightBoost - 1f) * t * t);
            if (Time.time >= _fireAt) Fire();
        }

        void Fire()
        {
            _fireAt = -1f;
            if (chargeLight != null && _baseLight > 0f) chargeLight.intensity = _baseLight;
            Bursts++;
            if (disruptor == null) _startAt = Time.time + interval;
            if (combatAudio != null) combatAudio.Play(TheBond.Combat.CombatSfx.DisruptorPulse);
            if (projectilePrefab == null) return;
            _volleyOffset = (_volleyOffset + 180f / projectileCount) % 360f; // rotate the gaps each volley
            for (int i = 0; i < projectileCount; i++)
            {
                float a = _volleyOffset + i * 360f / projectileCount;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Vector3 at = transform.position + Vector3.up * muzzleHeight + dir * muzzleRadius;
                EnemyProjectile shot = Instantiate(projectilePrefab, at, Quaternion.identity);
                shot.Launch(dir, _health, projectileDamage);
                ProjectilesFired++;
            }
        }
    }
}
