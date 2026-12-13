using System;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Interruptible Phase-2 Digital Phase Shield. Once per fight, when the boss drops to
    /// <see cref="HealthThreshold"/> (40 %) of its health (or when a script calls <see cref="Raise"/>), the boss backs
    /// off and braces, raises a translucent bubble with <see cref="ShieldMaxHealth"/> (80) Digital shield HP and
    /// channels for <see cref="ChannelDuration"/> (4 s) to regenerate <see cref="RegenFraction"/> (25 %) of MaxHealth.
    /// The body is invulnerable meanwhile (Health.IsInvulnerable) and its behaviours are paused.
    /// The shield is a child Health in the Digital domain with a solid collider, so the partner's auto-attacks and
    /// Resonance Surge, and Soul Overcharge shots (Health.TryDamageAnyDomain), target and shred it like any digital
    /// actor; <see cref="DamageShield"/> does the same from code.
    /// Broken in time: regen is cancelled, the bubble shatters and the boss is STAGGERED (<see cref="BossStagger"/>).
    /// Not broken: the boss heals through Health.TryHeal, drops the shield and enters an enraged Phase 2.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class BossPhaseShield : MonoBehaviour
    {
        [Header("Trigger")]
        [Tooltip("Raise automatically at the health threshold. Off = only when a script calls Raise (S5 rebirth).")]
        [SerializeField] bool triggerAtThreshold = true;
        [SerializeField, Range(0.05f, 0.95f)] float healthThreshold = 0.4f;

        [Header("Shield")]
        [Tooltip("Child Health (Digital) that is the shield's HP pool; its collider makes it targetable.")]
        [SerializeField] Health shieldHealth;
        [Tooltip("Used only when no shield Health is assigned.")]
        [SerializeField, Min(1f)] float fallbackShieldHealth = 80f;
        [SerializeField, Min(0.1f)] float channelDuration = 4f;
        [SerializeField, Range(0f, 1f)] float regenFraction = 0.25f;

        [Header("Brace")]
        [SerializeField, Min(0f)] float braceBackOff = 1.6f;
        [SerializeField, Min(0.05f)] float braceDuration = 0.45f;
        [SerializeField, Min(0.05f)] float bodyRadius = 0.6f;

        [Header("Feedback")]
        [SerializeField] Renderer bubble;
        [SerializeField] Light glow;
        [SerializeField] Color shieldColor = new Color(0.62f, 0.25f, 1f, 0.32f);
        [SerializeField] Material telegraphMaterial;
        [SerializeField] ParticleSystem shatterBurst;
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] CombatSfx raiseSound = CombatSfx.DisruptorPulse;
        [SerializeField] CombatSfx hitSound = CombatSfx.GlitchHit;
        [SerializeField] CombatSfx shatterSound = CombatSfx.GlitchDissolve;
        [SerializeField] CombatSfx regenSound = CombatSfx.DisruptorBlink;

        Health _health;
        BossStagger _stagger;
        BossEvade _evade;
        EnemyPursuer _pursuer;
        readonly BossPauseSet _pause = new BossPauseSet();
        float _fallbackHp, _lastShieldHp, _channelStart, _hitFlashUntil;
        Vector3 _braceFrom, _braceTo;
        Vector3 _bubbleScale = Vector3.one;
        float _glowIntensity;
        MaterialPropertyBlock _mpb;
        TelegraphMarker _channelRing;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool TriggerAtThreshold => triggerAtThreshold;
        public float HealthThreshold => healthThreshold;
        public float ChannelDuration => channelDuration;
        public float RegenFraction => regenFraction;
        public Health ShieldHealthComponent => shieldHealth;

        /// <summary>The once-per-fight shield has been raised (it may be over already).</summary>
        public bool HasTriggered { get; private set; }
        /// <summary>The bubble is up and absorbing damage.</summary>
        public bool IsShieldActive { get; private set; }
        /// <summary>The boss is channelling its +25 % regen (same window as IsShieldActive).</summary>
        public bool IsRegenerating => IsShieldActive;
        /// <summary>The shield was shattered before the channel finished.</summary>
        public bool ShieldBroken { get; private set; }
        /// <summary>The channel finished: the boss healed and is enraged.</summary>
        public bool RegenCompleted { get; private set; }
        public bool IsEnraged => RegenCompleted;
        /// <summary>Shield active, or Phase Shield owns the boss's behaviours right now.</summary>
        public bool IsBusy => IsShieldActive;
        public float ShieldMaxHealth => shieldHealth != null ? shieldHealth.MaxHealth : fallbackShieldHealth;
        public float ShieldCurrent => !IsShieldActive ? 0f : shieldHealth != null ? shieldHealth.CurrentHealth : _fallbackHp;
        /// <summary>Remaining shield HP 0..1 (0 when no shield is up), for the HUD.</summary>
        public float ShieldNormalized => ShieldMaxHealth > 0f ? Mathf.Clamp01(ShieldCurrent / ShieldMaxHealth) : 0f;
        /// <summary>Channel progress 0..1 while regenerating.</summary>
        public float ChannelProgress01 => IsShieldActive ? Mathf.Clamp01((Time.time - _channelStart) / channelDuration) : 0f;
        public float HealedAmount { get; private set; }

        public event Action<BossPhaseShield> ShieldRaised;
        public event Action<BossPhaseShield> ShieldShattered;
        public event Action<BossPhaseShield> RegenFinished;

        void Awake()
        {
            _health = GetComponent<Health>();
            _stagger = GetComponent<BossStagger>();
            _evade = GetComponent<BossEvade>();
            _pursuer = GetComponent<EnemyPursuer>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (bubble != null) _bubbleScale = bubble.transform.localScale;
            if (glow != null) _glowIntensity = glow.intensity;
            if (shieldHealth != null)
            {
                foreach (var own in GetComponentsInChildren<Collider>(true))
                    foreach (var sc in shieldHealth.GetComponents<Collider>())
                        if (own != sc && !own.transform.IsChildOf(shieldHealth.transform)) Physics.IgnoreCollision(own, sc, true);
                shieldHealth.gameObject.SetActive(false);
            }
            ShowVisual(false);
        }

        void OnDisable()
        {
            if (IsShieldActive) EndShield(false);
        }

        void Update()
        {
            if (_health.IsDead)
            {
                if (IsShieldActive) EndShield(false);
                return;
            }
            if (!IsShieldActive)
            {
                if (triggerAtThreshold && !HasTriggered && _health.CurrentHealth <= _health.MaxHealth * healthThreshold
                    && (_stagger == null || !_stagger.IsStaggered) && (_evade == null || !_evade.IsEvading))
                    Raise();
                return;
            }

            _health.IsInvulnerable = true; // re-assert: nothing may clear it while the shield is up
            float elapsed = Time.time - _channelStart;
            if (braceBackOff > 0f && elapsed <= braceDuration + Time.deltaTime)
            {
                float t = Mathf.Clamp01(elapsed / braceDuration);
                Vector3 p = Vector3.Lerp(_braceFrom, _braceTo, 1f - (1f - t) * (1f - t));
                if (_pursuer != null) _pursuer.Teleport(p); else transform.position = p;
            }

            float hp = ShieldCurrent;
            if (hp < _lastShieldHp - 0.001f)
            {
                _hitFlashUntil = Time.time + 0.08f;
                if (combatAudio != null) combatAudio.Play(hitSound);
            }
            _lastShieldHp = hp;
            UpdateVisual();

            if (elapsed >= channelDuration) CompleteRegen();
        }

        /// <summary>Raises the once-per-fight shield now. Returns false if it was already used or the boss is dead.</summary>
        public bool Raise()
        {
            if (HasTriggered || _health.IsDead || !isActiveAndEnabled) return false;
            HasTriggered = true;
            IsShieldActive = true;
            ShieldBroken = false;
            _channelStart = Time.time;
            _fallbackHp = fallbackShieldHealth;

            _pause.Pause(gameObject, this);
            _health.IsInvulnerable = true;

            if (shieldHealth != null)
            {
                shieldHealth.gameObject.SetActive(true);
                shieldHealth.Died -= OnShieldDied;
                shieldHealth.Died += OnShieldDied;
            }
            _lastShieldHp = ShieldCurrent;

            // Brace: back off from the nearest threat, arena-safe.
            _braceFrom = _braceTo = transform.position;
            if (braceBackOff > 0f)
            {
                Transform threat = FindThreat();
                Vector3 away = threat != null ? transform.position - threat.position : -transform.forward;
                away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
                if (BossSafeMove.TryResolve(transform, transform.position, transform.position + away.normalized * braceBackOff, bodyRadius, 0.1f, out Vector3 to))
                    _braceTo = to;
            }

            ShowVisual(true);
            UpdateVisual();
            Color ring = shieldColor; ring.a = 0.8f;
            _channelRing = TelegraphMarker.Circle(transform.position, bodyRadius + 1.4f, channelDuration, ring, telegraphMaterial);
            if (combatAudio != null) combatAudio.Play(raiseSound);
            ShieldRaised?.Invoke(this);
            return true;
        }

        /// <summary>Damages the shield (any domain). Returns true when the shield was up and took the damage.</summary>
        public bool DamageShield(float amount)
        {
            if (!IsShieldActive || !(amount > 0f)) return false;
            if (shieldHealth != null) return shieldHealth.TryDamageAnyDomain(amount);
            _fallbackHp = Mathf.Max(0f, _fallbackHp - amount);
            if (_fallbackHp <= 0f) Shatter();
            return true;
        }

        void OnShieldDied(Health _) { if (IsShieldActive) Shatter(); }

        void Shatter()
        {
            ShieldBroken = true;
            EndShield(true);
            Vector3 at = transform.position + Vector3.up * 1.1f;
            if (shatterBurst != null)
            {
                ParticleSystem b = Instantiate(shatterBurst, at, Quaternion.identity);
                var main = b.main; main.stopAction = ParticleSystemStopAction.Destroy;
                b.Play(true);
            }
            Color c = shieldColor; c.a = 0.9f;
            ExpandingRing.Spawn(transform.position, bodyRadius + 2.4f, 0.35f, c, 0.3f, telegraphMaterial);
            if (combatAudio != null) combatAudio.Play(shatterSound);
            if (_stagger != null) _stagger.ForceStagger();
            ShieldShattered?.Invoke(this);
        }

        void CompleteRegen()
        {
            float amount = _health.MaxHealth * regenFraction;
            float before = _health.CurrentHealth;
            EndShield(true);
            if (_health.TryHeal(amount)) HealedAmount = _health.CurrentHealth - before;
            RegenCompleted = true;
            if (_stagger != null) _stagger.EnterPhase(2);
            Color c = shieldColor; c.a = 0.9f;
            ExpandingRing.Spawn(transform.position, bodyRadius + 3f, 0.45f, c, 0.25f, telegraphMaterial);
            if (combatAudio != null) combatAudio.Play(regenSound);
            RegenFinished?.Invoke(this);
        }

        void EndShield(bool releaseBehaviours)
        {
            IsShieldActive = false;
            if (_health != null) _health.IsInvulnerable = false;
            if (_channelRing != null) Destroy(_channelRing.gameObject);
            _channelRing = null;
            if (shieldHealth != null)
            {
                shieldHealth.Died -= OnShieldDied;
                shieldHealth.gameObject.SetActive(false);
            }
            ShowVisual(false);
            if (releaseBehaviours) _pause.Release(_health, _stagger);
            else _pause.Release(null, null); // dead/disabled: forget them, leave them off
        }

        Transform FindThreat()
        {
            if (_pursuer != null && _pursuer.Target != null) return _pursuer.Target;
            var p = FindAnyObjectByType<TheBond.Player.PlayerMotor>();
            return p != null ? p.transform : null;
        }

        void ShowVisual(bool on)
        {
            if (bubble != null) bubble.enabled = on;
            if (glow != null) glow.enabled = on;
        }

        void UpdateVisual()
        {
            float n = ShieldNormalized;
            float pulse = 1f + 0.04f * Mathf.Sin(Time.time * 9f);
            bool flash = Time.time < _hitFlashUntil;
            if (bubble != null)
            {
                bubble.transform.localScale = _bubbleScale * pulse * (flash ? 1.06f : 1f);
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                Color c = flash ? Color.Lerp(shieldColor, Color.white, 0.6f) : shieldColor;
                c.a = shieldColor.a * Mathf.Lerp(0.45f, 1f, n) * (flash ? 1.6f : 1f);
                bubble.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(ColorId, c);
                bubble.SetPropertyBlock(_mpb);
            }
            if (glow != null) glow.intensity = _glowIntensity * Mathf.Lerp(0.5f, 1f, n) * pulse * (flash ? 1.8f : 1f);
        }
    }
}
