using System;
using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Stagger meter and phase tracking for every boss.
    /// Accepted damage builds <see cref="Stagger01"/> (Health has no damage event, so damage is polled like the
    /// other feedback components). At 1 the boss is STAGGERED for <see cref="StaggerDuration"/> seconds: its
    /// movement and attack behaviours are paused, the model kneels and sparks, and melee deals
    /// <see cref="MeleeDamageMultiplier"/> (2.5x). <see cref="CurrentPhase"/> goes from 1 to 2 the first time
    /// health reaches <see cref="PhaseTwoThreshold"/> (50 %), or when a boss script calls <see cref="EnterPhase"/>.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class BossStagger : MonoBehaviour
    {
        public const float StaggeredMeleeMultiplier = 2.5f;

        [Tooltip("Damage that fills the meter from 0 to 1.")]
        [SerializeField, Min(1f)] float staggerDamage = 70f;
        [SerializeField, Min(0.1f)] float staggerDuration = 2.8f;
        [Tooltip("Seconds without damage before the meter drains.")]
        [SerializeField, Min(0f)] float decayDelay = 2f;
        [SerializeField, Min(0f)] float decayPerSecond = 0.12f;
        [Tooltip("Seconds after a stagger before the meter can fill again.")]
        [SerializeField, Min(0f)] float immunityAfterStagger = 1.5f;
        [SerializeField, Range(0.05f, 0.95f)] float phaseTwoThreshold = 0.5f;

        [Header("Paused while staggered (empty = pursuer, attacks and boss scripts found on this object)")]
        [SerializeField] Behaviour[] pauseWhileStaggered;

        [Header("Feedback")]
        [Tooltip("Visual that kneels (usually Model). Its ProceduralModelMotion is paused while kneeling.")]
        [SerializeField] Transform kneelTarget;
        [SerializeField] float kneelPitch = 22f;
        [SerializeField] float kneelDrop = 0.35f;
        [SerializeField] ParticleSystem sparkBurst;
        [SerializeField, Min(0.05f)] float sparkInterval = 0.45f;
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] CombatSfx staggerSound = CombatSfx.MetalShatter;

        Health _health;
        float _lastHealth;
        float _lastDamageTime = -10f;
        float _staggerEnd = -1f;
        float _immuneUntil = -1f;
        float _nextSpark;
        readonly List<Behaviour> _paused = new List<Behaviour>();
        Vector3 _kneelBasePos;
        Quaternion _kneelBaseRot;
        bool _kneeling;

        public float Stagger01 { get; private set; }
        public bool IsStaggered => _staggerEnd >= 0f;
        public float StaggerRemaining => IsStaggered ? Mathf.Max(0f, _staggerEnd - Time.time) : 0f;
        public float StaggerDuration => staggerDuration;
        /// <summary>Melee damage multiplier against this boss: 2.5 while staggered, otherwise 1.</summary>
        public float MeleeDamageMultiplier => IsStaggered ? StaggeredMeleeMultiplier : 1f;
        public int CurrentPhase { get; private set; } = 1;
        public float PhaseTwoThreshold => phaseTwoThreshold;
        public int StaggerCount { get; private set; }

        public event Action<BossStagger> Staggered;
        public event Action<BossStagger> Recovered;
        public event Action<BossStagger, int> PhaseChanged;

        void Awake()
        {
            _health = GetComponent<Health>();
            _lastHealth = _health.CurrentHealth;
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (kneelTarget == null) kneelTarget = transform.Find("Model");
            if (pauseWhileStaggered == null || pauseWhileStaggered.Length == 0)
            {
                var list = new List<Behaviour>();
                foreach (var b in GetComponents<MonoBehaviour>())
                    if (b is EnemyPursuer || b is EnemyRangedAttack || b is EnemyRadialBurst || b is EnemyContactAttack || b is BossBehaviour)
                        list.Add(b);
                pauseWhileStaggered = list.ToArray();
            }
        }

        /// <summary>Adds stagger directly (0..1 of the meter), for attacks that should stagger more than their damage.</summary>
        public void AddStagger(float amount01)
        {
            if (_health.IsDead || IsStaggered || Time.time < _immuneUntil || amount01 <= 0f) return;
            Stagger01 = Mathf.Clamp01(Stagger01 + amount01);
            _lastDamageTime = Time.time;
            if (Stagger01 >= 1f) BeginStagger();
        }

        /// <summary>
        /// Staggers the boss right away, ignoring the meter and the post-stagger immunity (e.g. its Phase Shield was
        /// shattered). Returns false when it is dead or already staggered.
        /// </summary>
        public bool ForceStagger()
        {
            if (_health.IsDead || IsStaggered) return false;
            BeginStagger();
            return true;
        }

        /// <summary>
        /// Re-enables <paramref name="behaviour"/>, or, while STAGGERED, keeps it paused and re-enables it when the
        /// stagger ends (for scripts that paused it themselves, such as the evade dash or the Phase Shield).
        /// </summary>
        public void ResumeOrHold(Behaviour behaviour)
        {
            if (behaviour == null) return;
            if (IsStaggered) { if (!_paused.Contains(behaviour)) _paused.Add(behaviour); }
            else behaviour.enabled = true;
        }

        /// <summary>Moves to <paramref name="phase"/> if it is later than the current one (raises PhaseChanged).</summary>
        public void EnterPhase(int phase)
        {
            if (phase <= CurrentPhase) return;
            CurrentPhase = phase;
            PhaseChanged?.Invoke(this, phase);
        }

        void Update()
        {
            if (_health.IsDead)
            {
                if (IsStaggered) EndStagger(false);
                return;
            }

            float current = _health.CurrentHealth;
            if (current < _lastHealth)
            {
                float dealt = _lastHealth - current;
                if (!IsStaggered) AddStagger(dealt / staggerDamage);
                _lastDamageTime = Time.time;
            }
            _lastHealth = current;

            if (CurrentPhase < 2 && current <= _health.MaxHealth * phaseTwoThreshold) EnterPhase(2);

            if (IsStaggered)
            {
                if (Time.time >= _staggerEnd) { EndStagger(true); return; }
                if (Time.time >= _nextSpark) { _nextSpark = Time.time + sparkInterval; Spark(); }
            }
            else if (Stagger01 > 0f && Time.time - _lastDamageTime > decayDelay)
            {
                Stagger01 = Mathf.Max(0f, Stagger01 - decayPerSecond * Time.deltaTime);
            }
        }

        void LateUpdate()
        {
            if (!_kneeling || kneelTarget == null) return;
            float t = Mathf.Clamp01((staggerDuration - StaggerRemaining) / 0.2f) * Mathf.Clamp01(StaggerRemaining / 0.25f);
            kneelTarget.localPosition = _kneelBasePos + Vector3.down * kneelDrop * t;
            kneelTarget.localRotation = _kneelBaseRot * Quaternion.Euler(kneelPitch * t, 0f, 4f * Mathf.Sin(Time.time * 30f) * t);
        }

        void BeginStagger()
        {
            StaggerCount++;
            _staggerEnd = Time.time + staggerDuration;
            Stagger01 = 1f;
            _paused.Clear();
            foreach (var b in pauseWhileStaggered)
                if (b != null && b.enabled) { b.enabled = false; _paused.Add(b); }
            if (kneelTarget != null)
            {
                var motion = kneelTarget.GetComponent<ProceduralModelMotion>();
                if (motion != null && motion.enabled) { motion.enabled = false; _paused.Add(motion); } // restores its base pose
                _kneelBasePos = kneelTarget.localPosition;
                _kneelBaseRot = kneelTarget.localRotation;
                _kneeling = true;
            }
            if (combatAudio != null) combatAudio.Play(staggerSound);
            _nextSpark = Time.time;
            Staggered?.Invoke(this);
        }

        void EndStagger(bool restore)
        {
            _staggerEnd = -1f;
            Stagger01 = 0f;
            _immuneUntil = Time.time + immunityAfterStagger;
            if (_kneeling && kneelTarget != null)
            {
                kneelTarget.localPosition = _kneelBasePos;
                kneelTarget.localRotation = _kneelBaseRot;
            }
            _kneeling = false;
            if (restore)
                foreach (var b in _paused) if (b != null) b.enabled = true;
            _paused.Clear();
            Recovered?.Invoke(this);
        }

        void Spark()
        {
            if (sparkBurst == null) return;
            ParticleSystem b = Instantiate(sparkBurst, transform.position + Vector3.up * 1.2f, Quaternion.identity);
            var main = b.main; main.stopAction = ParticleSystemStopAction.Destroy;
            b.Play(true);
        }
    }
}
