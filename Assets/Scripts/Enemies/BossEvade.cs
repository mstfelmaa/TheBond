using System;
using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Tactical evade for agile bosses. On a cooldown, when the player crowds within <see cref="CrowdDistance"/>
    /// or the boss takes sustained damage, it shows a short line telegraph and then dashes
    /// <see cref="DashDistance"/> sideways/backwards away from the player, leaving a brief trail. Destinations go
    /// through <see cref="BossSafeMove"/> (NavMesh-clipped when the arena has one), so it never leaves the arena.
    /// Only fires while the boss script is between moves (<see cref="BossBehaviour.CanEvade"/>), not staggered,
    /// not shielding. The boss's behaviours are paused for the dash and handed back afterwards.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class BossEvade : MonoBehaviour
    {
        [Header("Trigger")]
        [SerializeField, Min(0.1f)] float cooldown = 8.5f;
        [Tooltip("Seconds after spawn before the first evade.")]
        [SerializeField, Min(0f)] float initialDelay = 2f;
        [SerializeField, Min(0f)] float crowdDistance = 3.5f;
        [Tooltip("Damage (fraction of MaxHealth) within the window that counts as sustained damage.")]
        [SerializeField, Range(0.01f, 1f)] float sustainedDamageFraction = 0.08f;
        [SerializeField, Min(0.1f)] float sustainedWindow = 2.5f;
        [Tooltip("Optional threat override (else the player, else the boss target).")]
        [SerializeField] Transform threat;

        [Header("Dash")]
        [SerializeField, Min(0.1f)] float dashDistance = 3.2f;
        [SerializeField, Min(0.02f)] float telegraphTime = 0.22f;
        [SerializeField, Min(0.02f)] float dashDuration = 0.2f;
        [Tooltip("Shortest share of the dash distance that still counts as a valid evade.")]
        [SerializeField, Range(0.1f, 1f)] float minDashFraction = 0.6f;
        [SerializeField, Min(0.05f)] float bodyRadius = 0.6f;

        [Header("Feedback")]
        [SerializeField] Material trailMaterial;
        [SerializeField] Color trailColor = new Color(1f, 0.35f, 0.15f, 1f);
        [SerializeField, Min(0.05f)] float trailTime = 0.3f;
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] CombatSfx evadeSound = CombatSfx.DisruptorBlink;

        enum S { Idle, Telegraph, Dashing }

        Health _health;
        BossStagger _stagger;
        BossBehaviour _brain;
        BossPhaseShield _shield;
        EnemyPursuer _pursuer;
        TrailRenderer _trail;
        TelegraphMarker _marker;
        readonly BossPauseSet _pause = new BossPauseSet();
        readonly OffMapGuard _offMap = new OffMapGuard();
        readonly Queue<(float time, float amount)> _damage = new Queue<(float, float)>();
        float _recentDamage, _lastHealth, _nextAllowed, _stateStart;
        S _state;
        Vector3 _from, _to;
        static Transform s_player;
        static float s_nextSearch;

        public float Cooldown => cooldown;
        public float CrowdDistance => crowdDistance;
        public float DashDistance => dashDistance;
        public bool IsEvading => _state != S.Idle;
        public bool IsDashing => _state == S.Dashing;
        public float CooldownRemaining => Mathf.Max(0f, _nextAllowed - Time.time);
        public int Evades { get; private set; }
        /// <summary>Last grounded position (off-map recovery point).</summary>
        public Vector3 LastSafePosition => _offMap.LastSafePosition;
        public int OffMapRecoveries => _offMap.Recoveries;
        public Vector3 LastEvadeFrom { get; private set; }
        public Vector3 LastEvadeTo { get; private set; }
        /// <summary>Why the last evade fired: "Crowded", "Damage" or "Forced".</summary>
        public string LastReason { get; private set; } = "";

        public event Action<BossEvade> EvadeStarted;
        public event Action<BossEvade> EvadeFinished;

        void Awake()
        {
            _health = GetComponent<Health>();
            _stagger = GetComponent<BossStagger>();
            _brain = GetComponent<BossBehaviour>();
            _shield = GetComponent<BossPhaseShield>();
            _pursuer = GetComponent<EnemyPursuer>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            _lastHealth = _health.CurrentHealth;
            _nextAllowed = Time.time + initialDelay;
        }

        void OnEnable() { if (_health != null) _lastHealth = _health.CurrentHealth; }

        void OnDisable()
        {
            // Paused from outside (stagger / shield) mid-move: drop the move, hand the brain back.
            if (_state != S.Idle) Abort();
        }

        Transform Threat
        {
            get
            {
                if (threat != null && threat.gameObject.activeInHierarchy) return threat;
                if (s_player == null && Time.unscaledTime >= s_nextSearch)
                {
                    var p = FindAnyObjectByType<TheBond.Player.PlayerMotor>();
                    s_player = p != null ? p.transform : null;
                    if (s_player == null) s_nextSearch = Time.unscaledTime + 0.5f;
                }
                if (s_player != null && s_player.gameObject.activeInHierarchy) return s_player;
                return _brain != null ? _brain.CurrentTarget : null;
            }
        }

        void Update()
        {
            TrackDamage();
            if (_health.IsDead) { if (_state != S.Idle) Abort(); return; }
            // Off-map watchdog: never let a dash, back-off or shove leave the boss over a void.
            if (_offMap.Tick(transform, _pursuer, _brain != null && _brain.enabled && _brain.IsAirborne) && _state != S.Idle) Abort();

            switch (_state)
            {
                case S.Idle:
                    if (Time.time < _nextAllowed || !Ready()) return;
                    Transform t = Threat;
                    if (t == null) return;
                    bool crowded = FlatMotion.FlatDistance(transform.position, t.position) < crowdDistance;
                    bool hurt = _recentDamage >= _health.MaxHealth * sustainedDamageFraction;
                    if (crowded || hurt) Begin(t, crowded ? "Crowded" : "Damage");
                    break;
                case S.Telegraph:
                    if (Time.time - _stateStart >= telegraphTime) StartDash();
                    break;
                case S.Dashing:
                    DashStep();
                    break;
            }
        }

        void TrackDamage()
        {
            float current = _health.CurrentHealth;
            if (current < _lastHealth)
            {
                float dealt = _lastHealth - current;
                _damage.Enqueue((Time.time, dealt));
                _recentDamage += dealt;
            }
            _lastHealth = current;
            while (_damage.Count > 0 && Time.time - _damage.Peek().time > sustainedWindow)
                _recentDamage -= _damage.Dequeue().amount;
            if (_damage.Count == 0) _recentDamage = 0f;
        }

        bool Ready()
        {
            if (_stagger != null && _stagger.IsStaggered) return false;
            if (_shield != null && _shield.IsBusy) return false;
            if (_brain != null && (!_brain.enabled || !_brain.CanEvade)) return false;
            return true;
        }

        /// <summary>Evades now if the boss is free to (ignores the trigger conditions, respects the cooldown unless <paramref name="ignoreCooldown"/>).</summary>
        public bool TryEvade(bool ignoreCooldown = false)
        {
            if (_health.IsDead || _state != S.Idle || (!ignoreCooldown && Time.time < _nextAllowed) || !Ready()) return false;
            Transform t = Threat;
            return Begin(t, "Forced");
        }

        bool Begin(Transform t, string reason)
        {
            if (!PickDestination(t, out _to))
            {
                _nextAllowed = Time.time + 0.5f; // boxed in: try again shortly
                return false;
            }
            _from = transform.position;
            LastReason = reason;
            _pause.Pause(gameObject, this);
            Color c = trailColor; c.a = 0.85f;
            _marker = TelegraphMarker.Line(_from, _to, bodyRadius * 1.6f, telegraphTime, c, trailMaterial);
            if (combatAudio != null) combatAudio.Play(evadeSound);
            _state = S.Telegraph;
            _stateStart = Time.time;
            _nextAllowed = Time.time + cooldown;
            EvadeStarted?.Invoke(this);
            return true;
        }

        bool PickDestination(Transform t, out Vector3 dest)
        {
            Vector3 pos = transform.position;
            Vector3 away = t != null ? pos - t.position : -transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
            away.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, away) * (UnityEngine.Random.value < 0.5f ? 1f : -1f);
            // Lateral-back diagonals first (keeps the player in view), then straight back, then pure sidesteps.
            Vector3[] dirs =
            {
                (away * 0.5f + side * 0.866f).normalized,
                (away * 0.5f - side * 0.866f).normalized,
                away, side, -side,
            };
            foreach (var d in dirs)
                if (BossSafeMove.TryResolve(transform, pos, pos + d * dashDistance, bodyRadius, minDashFraction, out dest))
                    return true;
            dest = pos;
            return false;
        }

        void StartDash()
        {
            if (_marker != null) Destroy(_marker.gameObject);
            _marker = null;
            EnsureTrail();
            _trail.Clear();
            _trail.emitting = true;
            _state = S.Dashing;
            _stateStart = Time.time;
        }

        void DashStep()
        {
            float t = Mathf.Clamp01((Time.time - _stateStart) / dashDuration);
            float eased = 1f - (1f - t) * (1f - t);
            Vector3 p = Vector3.Lerp(_from, _to, eased);
            if (_pursuer != null) _pursuer.Teleport(p); else transform.position = p;
            Transform th = Threat;
            if (th != null) FlatMotion.FaceDirection(transform, th.position - transform.position, 1080f, Time.deltaTime);
            if (t < 1f) return;
            Evades++;
            LastEvadeFrom = _from;
            LastEvadeTo = transform.position;
            Finish();
            EvadeFinished?.Invoke(this);
        }

        void Finish()
        {
            if (_trail != null) _trail.emitting = false;
            _state = S.Idle;
            _damage.Clear();
            _recentDamage = 0f;
            _pause.Release(_health, _stagger);
        }

        void Abort()
        {
            if (_marker != null) Destroy(_marker.gameObject);
            _marker = null;
            Finish();
        }

        void EnsureTrail()
        {
            if (_trail != null) return;
            var go = new GameObject("EvadeTrail");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.9f;
            _trail = go.AddComponent<TrailRenderer>();
            _trail.sharedMaterial = trailMaterial;
            _trail.time = trailTime;
            _trail.minVertexDistance = 0.08f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            _trail.widthMultiplier = bodyRadius * 1.6f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(trailColor, 0f), new GradientColorKey(trailColor, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            _trail.colorGradient = g;
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.emitting = false;
        }
    }
}
