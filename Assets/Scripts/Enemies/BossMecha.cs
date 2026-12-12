using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S4 TITAN-MECH. Chases, then alternates a telegraphed sweeping red laser (a thin aim line shows where
    /// the sweep starts, then the beam swings across an arc; contact damage goes through Health.TryDamage,
    /// so Dash i-frames pass straight through) and a 5-pellet cannon spread.
    /// Phase 2: the laser sweeps back again (double sweep).
    /// </summary>
    public class BossMecha : BossBehaviour
    {
        enum S { Chase, LaserTelegraph, Sweeping, CannonTelegraph, Recover }

        [SerializeField, Min(0f)] float chaseTime = 2.2f;
        [Header("Laser sweep")]
        [SerializeField, Min(0.05f)] float laserTelegraph = 0.9f;
        [SerializeField, Min(0.05f)] float sweepDuration = 1.4f;
        [SerializeField, Range(10f, 270f)] float sweepArc = 110f;
        [SerializeField, Min(1f)] float laserLength = 15f;
        [SerializeField, Min(0.05f)] float laserHalfWidth = 0.45f;
        [SerializeField, Min(0f)] float laserDamage = 30f;
        [SerializeField] Material laserMaterial;
        [SerializeField] Color laserColor = new Color(1f, 0.1f, 0.08f, 1f);
        [SerializeField] float laserHeight = 1.5f;
        [Header("Cannon")]
        [SerializeField, Min(0.05f)] float cannonTelegraph = 0.5f;
        [SerializeField, Range(1, 9)] int cannonPellets = 5;
        [SerializeField, Range(0f, 120f)] float cannonArc = 40f;
        [SerializeField, Min(0f)] float recoverTime = 0.7f;

        S _state = S.Chase;
        float _stateStart;
        bool _nextIsCannon;
        float _sweepStartYaw;
        int _sweepPass;
        bool _hitThisPass;
        LineRenderer _beam;
        TelegraphMarker _marker;

        public override string State => _state.ToString();
        public int Sweeps { get; private set; }
        public int DoubleSweeps { get; private set; }
        public int LaserHits { get; private set; }
        public int CannonVolleys { get; private set; }
        public bool IsLaserActive => _state == S.Sweeping;
        public Vector3 BeamStart { get; private set; }
        public Vector3 BeamEnd { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            var go = new GameObject("SweepLaser");
            go.transform.SetParent(transform, false);
            _beam = go.AddComponent<LineRenderer>();
            _beam.sharedMaterial = laserMaterial != null ? laserMaterial : telegraphMaterial;
            _beam.useWorldSpace = true;
            _beam.positionCount = 2;
            _beam.widthMultiplier = laserHalfWidth * 1.2f;
            _beam.startColor = _beam.endColor = laserColor;
            _beam.numCapVertices = 4;
            _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _beam.enabled = false;
        }

        void OnEnable() { Enter(S.Chase); }
        void Enter(S s) { _state = s; _stateStart = Time.time; SetChasing(s == S.Chase); }
        float Elapsed => Time.time - _stateStart;

        void Update()
        {
            if (Dead) return;
            Transform target = Target;
            switch (_state)
            {
                case S.Chase:
                    if (target != null && Elapsed >= chaseTime)
                    {
                        if (_nextIsCannon) { Enter(S.CannonTelegraph); Play(CombatSfx.DisruptorBlink); }
                        else StartLaser(target);
                        _nextIsCannon = !_nextIsCannon;
                    }
                    break;
                case S.LaserTelegraph:
                    if (Elapsed >= laserTelegraph) { Kill(_marker); _sweepPass = 0; BeginPass(); }
                    break;
                case S.Sweeping:
                    Sweep();
                    break;
                case S.CannonTelegraph:
                    if (target != null) Face(target.position, 360f);
                    if (Elapsed >= cannonTelegraph)
                    {
                        Vector3 dir = target != null ? target.position - transform.position : transform.forward;
                        FireSpread(dir, cannonPellets, cannonArc);
                        CannonVolleys++;
                        Play(CombatSfx.ShotgunBoom);
                        Enter(S.Recover);
                    }
                    break;
                case S.Recover:
                    if (Elapsed >= recoverTime) Enter(S.Chase);
                    break;
            }
        }

        void StartLaser(Transform target)
        {
            Vector3 toTarget = DirectionTo(target.position);
            float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
            _sweepStartYaw = targetYaw - sweepArc * 0.5f;
            transform.rotation = Quaternion.Euler(0f, targetYaw, 0f);
            Vector3 start = Quaternion.Euler(0f, _sweepStartYaw, 0f) * Vector3.forward;
            Kill(_marker);
            _marker = TelegraphLine(transform.position, transform.position + start * laserLength, laserHalfWidth * 2f, laserTelegraph, laserColor);
            Play(CombatSfx.DisruptorBlink);
            Enter(S.LaserTelegraph);
        }

        void BeginPass()
        {
            _hitThisPass = false;
            _state = S.Sweeping;
            _stateStart = Time.time;
            _beam.enabled = true;
            Sweeps++;
            if (_sweepPass == 1) DoubleSweeps++;
            Play(CombatSfx.DigitalZap);
        }

        void Sweep()
        {
            float t = Mathf.Clamp01(Elapsed / sweepDuration);
            float k = _sweepPass % 2 == 0 ? t : 1f - t; // the second pass sweeps back
            float yaw = _sweepStartYaw + sweepArc * k;
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            transform.rotation = Quaternion.LookRotation(dir);
            BeamStart = transform.position + Vector3.up * laserHeight + dir * 0.9f;
            BeamEnd = BeamStart + dir * laserLength;
            _beam.SetPosition(0, BeamStart);
            _beam.SetPosition(1, BeamEnd);
            _beam.widthMultiplier = laserHalfWidth * (1f + 0.25f * Mathf.Sin(Time.time * 40f));
            // One hit per pass; while the target has dash i-frames TryDamage refuses, so the beam passes through.
            if (!_hitThisPass && DamageAlongLine(BeamStart, BeamEnd, laserHalfWidth, laserDamage)) { _hitThisPass = true; LaserHits++; }
            if (t < 1f) return;
            _sweepPass++;
            if (Phase >= 2 && _sweepPass == 1) { BeginPass(); return; }
            _beam.enabled = false;
            Enter(S.Recover);
        }

        protected override void OnPaused()
        {
            Kill(_marker);
            if (_beam != null) _beam.enabled = false;
        }
    }
}
