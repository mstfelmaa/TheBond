using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S3 TWIN VANGUARD (one script on each twin). While both live, each twin moves to the far side of the
    /// target from its partner twin (a coordinated pincer that slowly orbits) and fires short bursts.
    /// When one twin dies the survivor enters Phase 2 Enrage: move speed and fire rate x1.35 and a
    /// crimson (physical) / violet (digital) aura.
    /// Crossfire Sync Barrage (both alive): on a shared timer both twins stop on their flanks, show an aim
    /// line to their target, then fire converging fans in two alternating waves from opposite sides.
    /// </summary>
    public class BossTwinVanguard : BossBehaviour
    {
        public const float EnrageMultiplier = 1.35f;

        [Tooltip("The other twin. Empty = the other BossTwinVanguard found in the scene at start.")]
        [SerializeField] BossTwinVanguard twin;
        [SerializeField, Min(0f)] float flankDistance = 5.5f;
        [SerializeField, Min(0f)] float moveSpeed = 3.2f;
        [SerializeField] float orbitDegrees = 25f;
        [SerializeField, Min(0.1f)] float burstInterval = 1.28f;
        [SerializeField, Range(1, 6)] int burstShots = 3;
        [SerializeField, Min(0.02f)] float burstSpacing = 0.14f;
        [Header("Crossfire Sync Barrage")]
        [SerializeField, Min(0.5f)] float crossfireInterval = 4.5f;
        [SerializeField, Min(0.05f)] float crossfireTelegraph = 0.6f;
        [SerializeField, Range(1, 4)] int crossfireWaves = 2;
        [SerializeField, Range(1, 9)] int crossfireBolts = 5;
        [SerializeField, Range(0f, 90f)] float crossfireArc = 26f;
        [SerializeField, Min(0.02f)] float crossfireWaveGap = 0.25f;
        [SerializeField] Color crossfireColor = new Color(1f, 0.3f, 0.6f, 0.9f);
        [Header("Enrage aura")]
        [SerializeField] Light auraLight;
        [SerializeField] Color auraColor = new Color(1f, 0.12f, 0.2f);
        [SerializeField, Min(0f)] float auraIntensity = 5f;

        [Header("Arena safety")]
        [Tooltip("Body radius used for the walkway-safe flank movement checks.")]
        [SerializeField, Min(0.05f)] float safeMoveRadius = 0.6f;

        float _nextBurst, _nextShot;
        int _shotsLeft;
        readonly OffMapGuard _offMap = new OffMapGuard();
        Vector3 _rawGoal, _safeGoal;
        float _nextGoalResolve;

        /// <summary>Last grounded position (off-map recovery point).</summary>
        public Vector3 LastSafePosition => _offMap.LastSafePosition;
        public int OffMapRecoveries => _offMap.Recoveries;
        /// <summary>True when the last flank goal was cut short to stay on the walkway.</summary>
        public bool SafeGoalClipped { get; private set; }
        Health _twinHealth;
        float _nextCrossfire, _crossfireStart = -1f;
        int _crossfireWave;
        TelegraphMarker _crossfireMarker;

        public override string State => IsEnraged ? "Enraged" : "Flanking";
        public bool IsEnraged { get; private set; }
        public float SpeedMultiplier => IsEnraged ? EnrageMultiplier : 1f;
        public float FireRateMultiplier => IsEnraged ? EnrageMultiplier : 1f;
        public float CurrentMoveSpeed => moveSpeed * SpeedMultiplier;
        public float CurrentBurstInterval => burstInterval / FireRateMultiplier;
        public int Bursts { get; private set; }
        public BossTwinVanguard Twin => twin;
        public Vector3 FlankGoal { get; private set; }
        public bool IsCrossfiring => _crossfireStart >= 0f;
        public override bool CanEvade => !IsCrossfiring && _shotsLeft == 0;
        public int CrossfireBarrages { get; private set; }
        public int CrossfireWavesFired { get; private set; }
        public float LastCrossfireStart { get; private set; } = -1f;
        /// <summary>The twin that owns the shared crossfire timer (lower instance id).</summary>
        public bool IsCrossfireLeader => twin == null || GetInstanceID() < twin.GetInstanceID();

        protected override void Awake()
        {
            base.Awake();
            if (auraLight != null) auraLight.enabled = false;
        }

        void Start()
        {
            if (twin == null)
                foreach (var t in FindObjectsByType<BossTwinVanguard>(FindObjectsSortMode.None))
                    if (t != this && (t.twin == null || t.twin == this)) { twin = t; break; }
            if (twin != null && twin.twin == null) twin.twin = this;
            BindTwin();
            _nextBurst = Time.time + burstInterval * 0.6f;
            _nextCrossfire = Time.time + crossfireInterval * 0.7f;
        }

        /// <summary>Starts this twin's half of a synchronized crossfire barrage.</summary>
        public void BeginCrossfire()
        {
            if (Dead || IsEnraged) return;
            _crossfireStart = Time.time;
            LastCrossfireStart = Time.time;
            _crossfireWave = 0;
            _shotsLeft = 0;
            CrossfireBarrages++;
            Transform target = Target;
            Kill(_crossfireMarker);
            if (target != null)
                _crossfireMarker = TelegraphLine(transform.position, Flat(target.position) + Vector3.up * transform.position.y, 0.5f, crossfireTelegraph, crossfireColor);
            Play(CombatSfx.DisruptorBlink);
        }

        void UpdateCrossfire(Transform target)
        {
            if (target != null) Face(target.position, 720f);
            float t = Time.time - _crossfireStart;
            if (t < crossfireTelegraph) return;
            if (_crossfireWave < crossfireWaves && t >= crossfireTelegraph + _crossfireWave * crossfireWaveGap)
            {
                Kill(_crossfireMarker);
                if (target != null)
                {
                    Vector3 aim = target.position + Vector3.up * targetAimHeight - (transform.position + Vector3.up * muzzleHeight);
                    // Alternate waves: the second fan is offset half a step so bolts interleave as they converge.
                    float step = crossfireBolts > 1 ? crossfireArc / (crossfireBolts - 1) : 0f;
                    Vector3 dir = Quaternion.Euler(0f, (_crossfireWave % 2 == 0 ? -0.5f : 0.5f) * step * 0.5f, 0f) * aim;
                    FireSpread(dir, crossfireBolts, crossfireArc);
                }
                _crossfireWave++;
                CrossfireWavesFired++;
                Play(health.Domain == DamageDomain.Digital ? CombatSfx.GlitchHit : CombatSfx.RangedCrack);
            }
            if (_crossfireWave >= crossfireWaves) { _crossfireStart = -1f; _nextBurst = Time.time + CurrentBurstInterval * 0.5f; }
        }

        /// <summary>Links this twin to <paramref name="other"/> (both ways).</summary>
        public void SetTwin(BossTwinVanguard other)
        {
            twin = other;
            if (other != null) other.twin = this;
            BindTwin();
            if (other != null) other.BindTwin();
        }

        void BindTwin()
        {
            if (_twinHealth != null) _twinHealth.Died -= OnTwinDied;
            _twinHealth = twin != null ? twin.GetComponent<Health>() : null;
            if (_twinHealth != null) _twinHealth.Died += OnTwinDied;
        }

        void OnDestroy() { if (_twinHealth != null) _twinHealth.Died -= OnTwinDied; }

        void OnTwinDied(Health _) => Enrage();

        /// <summary>Phase 2: the survivor speeds up, fires faster and glows.</summary>
        public void Enrage()
        {
            if (IsEnraged || Dead) return;
            IsEnraged = true;
            if (stagger != null) stagger.EnterPhase(2);
            if (auraLight != null) { auraLight.enabled = true; auraLight.color = auraColor; auraLight.intensity = auraIntensity; }
            ExpandingRing.Spawn(transform.position, 3.5f, 0.6f, auraColor, 0.4f, telegraphMaterial);
            Play(CombatSfx.ResonanceSurge);
        }

        /// <summary>
        /// The reachable, grounded part of the way to <paramref name="goal"/> (BossSafeMove: NavMesh-clipped with
        /// an edge margin, ground under the end point). Re-resolved every 0.1 s; holds position when nothing is safe.
        /// </summary>
        Vector3 SafeGoal(Vector3 goal)
        {
            if (Time.time >= _nextGoalResolve || (goal - _rawGoal).sqrMagnitude > 1f)
            {
                _nextGoalResolve = Time.time + 0.1f;
                _rawGoal = goal;
                Vector3 pos = transform.position;
                _safeGoal = FlatMotion.FlatDistance(pos, goal) < 0.05f ? pos
                    : BossSafeMove.TryResolve(transform, pos, goal, safeMoveRadius, 0f, out Vector3 safe) ? safe : pos;
                SafeGoalClipped = FlatMotion.FlatDistance(_safeGoal, goal) > 0.1f;
            }
            return new Vector3(_safeGoal.x, transform.position.y, _safeGoal.z);
        }

        void Update()
        {
            if (Dead) return;
            // Off-map watchdog: a twin that fell or was shoved off a walkway is put back on safe ground.
            if (_offMap.Tick(transform, pursuer)) { _nextGoalResolve = 0f; _safeGoal = transform.position; }
            SetChasing(false); // the pincer drives movement; the pursuer only holds the target
            if (!IsEnraged && (twin == null || _twinHealth == null || _twinHealth.IsDead)) Enrage();
            Transform target = Target;

            // Crossfire: the leader starts both halves at once while both twins live.
            bool bothAlive = !IsEnraged && twin != null && _twinHealth != null && !_twinHealth.IsDead;
            if (bothAlive && IsCrossfireLeader && !IsCrossfiring && Time.time >= _nextCrossfire)
            {
                _nextCrossfire = Time.time + crossfireInterval;
                BeginCrossfire();
                twin.BeginCrossfire();
            }
            if (IsCrossfiring)
            {
                if (!bothAlive) { _crossfireStart = -1f; Kill(_crossfireMarker); }
                else { UpdateCrossfire(target); return; }
            }
            if (target == null) return;

            Vector3 t = Flat(target.position);
            Vector3 away;
            if (!IsEnraged && twin != null)
                away = t - Flat(twin.transform.position);          // stand opposite the other twin
            else
                away = Flat(transform.position) - t;               // alone: keep the current side
            if (away.sqrMagnitude < 0.01f) away = transform.right;
            float orbit = orbitDegrees * Mathf.Sin(Time.time * 0.6f + (GetInstanceID() & 7));
            Vector3 goal = t + Quaternion.Euler(0f, orbit, 0f) * away.normalized * flankDistance;
            goal.y = transform.position.y;
            FlankGoal = goal;
            // The flank point may hang over a walkway edge or void (Sector 3): only walk to its arena-safe part.
            MoveTowards(SafeGoal(goal), CurrentMoveSpeed);
            Face(target.position, 540f);

            if (IsEnraged && auraLight != null)
                auraLight.intensity = auraIntensity * (0.75f + 0.25f * Mathf.Sin(Time.time * 9f));

            if (_shotsLeft == 0 && Time.time >= _nextBurst)
            {
                _shotsLeft = burstShots;
                _nextShot = Time.time;
                _nextBurst = Time.time + CurrentBurstInterval;
                Bursts++;
            }
            if (_shotsLeft > 0 && Time.time >= _nextShot)
            {
                _shotsLeft--;
                _nextShot = Time.time + burstSpacing;
                Vector3 aim = target.position + Vector3.up * targetAimHeight - (transform.position + Vector3.up * muzzleHeight);
                Fire(aim);
                Play(health.Domain == DamageDomain.Digital ? CombatSfx.GlitchHit : CombatSfx.RangedCrack);
            }
        }

        protected override void OnPaused() { _shotsLeft = 0; _crossfireStart = -1f; Kill(_crossfireMarker); }
    }
}
