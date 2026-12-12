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
    /// </summary>
    public class BossTwinVanguard : BossBehaviour
    {
        public const float EnrageMultiplier = 1.35f;

        [Tooltip("The other twin. Empty = the other BossTwinVanguard found in the scene at start.")]
        [SerializeField] BossTwinVanguard twin;
        [SerializeField, Min(0f)] float flankDistance = 5.5f;
        [SerializeField, Min(0f)] float moveSpeed = 3.2f;
        [SerializeField] float orbitDegrees = 25f;
        [SerializeField, Min(0.1f)] float burstInterval = 1.7f;
        [SerializeField, Range(1, 6)] int burstShots = 3;
        [SerializeField, Min(0.02f)] float burstSpacing = 0.14f;
        [Header("Enrage aura")]
        [SerializeField] Light auraLight;
        [SerializeField] Color auraColor = new Color(1f, 0.12f, 0.2f);
        [SerializeField, Min(0f)] float auraIntensity = 5f;

        float _nextBurst, _nextShot;
        int _shotsLeft;
        Health _twinHealth;

        public override string State => IsEnraged ? "Enraged" : "Flanking";
        public bool IsEnraged { get; private set; }
        public float SpeedMultiplier => IsEnraged ? EnrageMultiplier : 1f;
        public float FireRateMultiplier => IsEnraged ? EnrageMultiplier : 1f;
        public float CurrentMoveSpeed => moveSpeed * SpeedMultiplier;
        public float CurrentBurstInterval => burstInterval / FireRateMultiplier;
        public int Bursts { get; private set; }
        public BossTwinVanguard Twin => twin;
        public Vector3 FlankGoal { get; private set; }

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

        void Update()
        {
            if (Dead) return;
            SetChasing(false); // the pincer drives movement; the pursuer only holds the target
            if (!IsEnraged && (twin == null || _twinHealth == null || _twinHealth.IsDead)) Enrage();
            Transform target = Target;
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
            MoveTowards(goal, CurrentMoveSpeed);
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

        protected override void OnPaused() { _shotsLeft = 0; }
    }
}
