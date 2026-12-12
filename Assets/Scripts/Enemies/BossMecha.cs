using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S4 TITAN-MECH. Chases, then alternates a telegraphed sweeping red laser (a thin aim line shows where
    /// the sweep starts, then the beam swings across an arc; contact damage goes through Health.TryDamage,
    /// so Dash i-frames pass straight through) and a 5-pellet cannon spread.
    /// Phase 2: the laser sweeps back again (double sweep).
    /// Cycle: laser -> cannon -> laser -> Barrage Salvo. The salvo drops a telegraph ring on the target, then
    /// fires two rapid alternating spread waves of bolts (the second wave interleaves the first), with a fresh
    /// ring before each wave.
    /// </summary>
    public class BossMecha : BossBehaviour
    {
        enum S { Chase, LaserTelegraph, Sweeping, CannonTelegraph, SalvoTelegraph, Salvo, Recover }

        [SerializeField, Min(0f)] float chaseTime = 1.65f;
        [Header("Laser sweep")]
        [SerializeField, Min(0.05f)] float laserTelegraph = 0.9f;
        [SerializeField, Min(0.05f)] float sweepDuration = 1.4f;
        [SerializeField, Range(10f, 270f)] float sweepArc = 110f;
        [SerializeField, Min(1f)] float laserLength = 15f;
        [SerializeField, Min(0.05f)] float laserHalfWidth = 0.45f;
        [SerializeField, Min(0f)] float laserDamage = 39f;
        [SerializeField] Material laserMaterial;
        [SerializeField] Color laserColor = new Color(1f, 0.1f, 0.08f, 1f);
        [SerializeField] float laserHeight = 1.5f;
        [Header("Cannon")]
        [SerializeField, Min(0.05f)] float cannonTelegraph = 0.5f;
        [SerializeField, Range(1, 9)] int cannonPellets = 5;
        [SerializeField, Range(0f, 120f)] float cannonArc = 40f;
        [SerializeField, Min(0f)] float recoverTime = 0.53f;
        [Header("Barrage Salvo")]
        [SerializeField, Min(0.05f)] float salvoTelegraph = 0.55f;
        [SerializeField, Range(1, 4)] int salvoWaves = 2;
        [SerializeField, Range(1, 12)] int salvoBolts = 6;
        [SerializeField, Range(0f, 120f)] float salvoArc = 56f;
        [SerializeField, Min(0.05f)] float salvoWaveGap = 0.32f;
        [SerializeField, Min(0f)] float salvoRingRadius = 2.2f;
        [SerializeField] Color salvoColor = new Color(1f, 0.45f, 0.1f, 0.95f);

        S _state = S.Chase;
        float _stateStart;
        bool _nextIsCannon;
        bool _nextIsSalvo;
        int _salvoWave;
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
        public int Salvos { get; private set; }
        public int SalvoWavesFired { get; private set; }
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
                        // laser -> cannon -> laser -> salvo -> ...
                        if (_nextIsCannon)
                        {
                            if (_nextIsSalvo) StartSalvo(target);
                            else { Enter(S.CannonTelegraph); Play(CombatSfx.DisruptorBlink); }
                            _nextIsSalvo = !_nextIsSalvo;
                        }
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
                case S.SalvoTelegraph:
                    if (target != null) Face(target.position, 360f);
                    if (Elapsed >= salvoTelegraph) { _salvoWave = 0; Enter(S.Salvo); }
                    break;
                case S.Salvo:
                    UpdateSalvo(target);
                    break;
                case S.Recover:
                    if (Elapsed >= recoverTime) Enter(S.Chase);
                    break;
            }
        }

        void StartSalvo(Transform target)
        {
            Salvos++;
            Kill(_marker);
            _marker = TelegraphCircle(Flat(target.position) + Vector3.up * transform.position.y, salvoRingRadius, salvoTelegraph, salvoColor);
            Play(CombatSfx.DisruptorBlink);
            Enter(S.SalvoTelegraph);
        }

        void UpdateSalvo(Transform target)
        {
            if (target != null) Face(target.position, 360f);
            if (_salvoWave < salvoWaves && Elapsed >= _salvoWave * salvoWaveGap)
            {
                Kill(_marker);
                Vector3 dir = target != null ? target.position - transform.position : transform.forward;
                float step = salvoBolts > 1 ? salvoArc / (salvoBolts - 1) : 0f;
                // Alternate the fan by half a step so the second wave fills the first wave's gaps.
                Vector3 waveDir = Quaternion.Euler(0f, (_salvoWave % 2 == 0 ? -0.25f : 0.25f) * step, 0f) * dir;
                FireSpread(waveDir, salvoBolts, salvoArc);
                SalvoWavesFired++;
                _salvoWave++;
                Play(CombatSfx.ShotgunBoom);
                if (_salvoWave < salvoWaves && target != null)
                    _marker = TelegraphCircle(Flat(target.position) + Vector3.up * transform.position.y, salvoRingRadius, salvoWaveGap, salvoColor);
            }
            if (_salvoWave >= salvoWaves && Elapsed >= (salvoWaves - 1) * salvoWaveGap) Enter(S.Recover);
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
