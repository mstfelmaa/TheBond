using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S1 DUNE-WORM. Chases for a while, then burrows (sinks, untargetable: Health.IsInvulnerable and colliders
    /// off), telegraphs a glowing amber eruption ring under the target, and erupts there: area damage plus a
    /// radial bolt burst. Phase 2: a second eruption follows at the target's new position (double eruption).
    /// </summary>
    public class BossSandWorm : BossBehaviour
    {
        enum S { Chase, Burrowing, Telegraph, Erupting, Recover }

        [Header("Timing")]
        [SerializeField, Min(0f)] float chaseTime = 2.6f;
        [SerializeField, Min(0.05f)] float burrowTime = 0.6f;
        [SerializeField, Min(0.05f)] float telegraphTime = 1.1f;
        [SerializeField, Min(0.05f)] float phaseTwoSecondTelegraph = 0.75f;
        [SerializeField, Min(0.05f)] float eruptTime = 0.45f;
        [SerializeField, Min(0f)] float recoverTime = 0.9f;
        [Header("Eruption")]
        [SerializeField, Min(0f)] float eruptionRadius = 2.3f;
        [SerializeField, Min(0f)] float eruptionDamage = 26f;
        [SerializeField, Range(0, 32)] int burstBolts = 10;
        [SerializeField] Color telegraphColor = new Color(1f, 0.62f, 0.12f, 0.95f);
        [Header("Visual")]
        [Tooltip("Visual rig that sinks underground while burrowed (a child of Model).")]
        [SerializeField] Transform rig;
        [SerializeField] float burrowDepth = 2.6f;

        S _state = S.Chase;
        float _stateStart;
        Vector3 _eruptAt;
        bool _secondPending;
        int _cycleEruptions;
        TelegraphMarker _marker;
        Vector3 _rigBase;
        Collider[] _colliders;

        public override string State => _state.ToString();
        public bool IsBurrowed => _state == S.Burrowing || _state == S.Telegraph;
        public int Burrows { get; private set; }
        public int Eruptions { get; private set; }
        public int DoubleEruptions { get; private set; }
        public int EruptionHits { get; private set; }
        public Vector3 LastEruptionPoint { get; private set; }
        public float TelegraphTime => telegraphTime;

        protected override void Awake()
        {
            base.Awake();
            if (rig == null) { Transform m = transform.Find("Model"); if (m != null && m.childCount > 0) rig = m.GetChild(0); }
            if (rig != null) _rigBase = rig.localPosition;
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        void OnEnable() { Enter(S.Chase); }

        void Enter(S s)
        {
            _state = s;
            _stateStart = Time.time;
            SetChasing(s == S.Chase);
        }

        float Elapsed => Time.time - _stateStart;

        void Update()
        {
            if (Dead) return;
            Transform target = Target;
            switch (_state)
            {
                case S.Chase:
                    if (target != null && Elapsed >= chaseTime) { Burrows++; _cycleEruptions = 0; SetUnderground(true); Enter(S.Burrowing); }
                    break;
                case S.Burrowing:
                    SetRigDepth(Elapsed / burrowTime);
                    if (Elapsed >= burrowTime) BeginTelegraph(target, telegraphTime);
                    break;
                case S.Telegraph:
                    if (Elapsed >= (_cycleEruptions > 0 ? phaseTwoSecondTelegraph : telegraphTime)) Erupt();
                    break;
                case S.Erupting:
                    SetRigDepth(1f - Elapsed / eruptTime);
                    if (Elapsed >= eruptTime)
                    {
                        if (_secondPending)
                        {
                            _secondPending = false;
                            DoubleEruptions++;
                            SetUnderground(true);
                            SetRigDepth(1f);
                            BeginTelegraph(Target, phaseTwoSecondTelegraph);
                        }
                        else Enter(S.Recover);
                    }
                    break;
                case S.Recover:
                    if (target != null) Face(target.position, 240f);
                    if (Elapsed >= recoverTime) Enter(S.Chase);
                    break;
            }
        }

        void BeginTelegraph(Transform target, float duration)
        {
            _eruptAt = target != null ? Flat(target.position) + Vector3.up * transform.position.y : transform.position;
            Kill(_marker);
            _marker = TelegraphCircle(_eruptAt, eruptionRadius, duration, telegraphColor);
            Play(CombatSfx.DisruptorBlink);
            Enter(S.Telegraph);
        }

        void Erupt()
        {
            Kill(_marker);
            if (pursuer != null) pursuer.Teleport(_eruptAt); else transform.position = _eruptAt;
            SetUnderground(false);
            Eruptions++;
            LastEruptionPoint = _eruptAt;
            EruptionHits += DamageArea(_eruptAt, eruptionRadius, eruptionDamage);
            FireRadial(_eruptAt, burstBolts, 0f, Random.Range(0f, 36f));
            ExpandingRing.Spawn(_eruptAt, eruptionRadius * 1.4f, 0.5f, telegraphColor, 0.35f, telegraphMaterial);
            Play(CombatSfx.Explosion);
            // Phase 2: the first eruption of a cycle is followed by a second one.
            _cycleEruptions++;
            _secondPending = Phase >= 2 && _cycleEruptions == 1;
            Enter(S.Erupting);
        }

        void SetUnderground(bool under)
        {
            if (health != null) health.IsInvulnerable = under;
            foreach (var c in _colliders) if (c != null) c.enabled = !under;
        }

        void SetRigDepth(float t)
        {
            if (rig == null) return;
            rig.localPosition = _rigBase + Vector3.down * burrowDepth * Mathf.Clamp01(t);
        }

        protected override void OnPaused()
        {
            Kill(_marker);
            if (health != null && !health.IsDead) SetUnderground(false);
            SetRigDepth(0f);
            _secondPending = false;
        }
    }
}
