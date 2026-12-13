using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S2 ARACHNE-02. Scurries sideways around the target, alternating two telegraphed attacks:
    /// a web shot (line telegraph, then a slowing <see cref="BossWebPool"/> under the target) and a leap slam
    /// (ring telegraph at the target, arcing jump, area damage on landing).
    /// Phase 2: triple web (three pools) and faster leaps (shorter telegraph and cooldown).
    /// After each leap: 360-degree Venom Bolt Ring. It crouches (legs fold, warning ring around it), then
    /// spits a rotating ring of 10 bolts in quick sequence; phase 2 adds a second, offset ring.
    /// </summary>
    public class BossCyberSpider : BossBehaviour
    {
        enum S { Strafe, WebTelegraph, LeapTelegraph, Leaping, RingCrouch, RingFiring, Recover }

        [Header("Strafe")]
        [SerializeField, Min(0f)] float strafeRadius = 6.5f;
        [SerializeField, Min(0f)] float strafeSpeed = 5f;
        [SerializeField, Min(0.1f)] float strafeFlipTime = 1.3f;
        [SerializeField, Min(0.1f)] float attackInterval = 1.35f;
        [SerializeField, Range(0.3f, 1f)] float phaseTwoIntervalScale = 0.7f;
        [Header("Web")]
        [SerializeField, Min(0.05f)] float webTelegraph = 0.45f;
        [SerializeField, Min(0f)] float webPoolRadius = 1.8f;
        [SerializeField, Min(0.1f)] float webPoolLifetime = 5f;
        [SerializeField, Range(0.1f, 1f)] float webSlow = 0.5f;
        [SerializeField, Min(0f)] float tripleWebSpacing = 2.4f;
        [SerializeField] Material webMaterial;
        [SerializeField] Color webColor = new Color(0.85f, 0.95f, 1f, 0.85f);
        [Header("Leap slam")]
        [SerializeField, Min(0.05f)] float leapTelegraph = 0.8f;
        [SerializeField, Min(0.05f)] float phaseTwoLeapTelegraph = 0.5f;
        [SerializeField, Min(0.05f)] float leapDuration = 0.45f;
        [SerializeField, Min(0f)] float leapHeight = 2.2f;
        [SerializeField, Min(0f)] float slamRadius = 2.4f;
        [SerializeField, Min(0f)] float slamDamage = 31f;
        [SerializeField] Color slamColor = new Color(1f, 0.35f, 0.1f, 0.95f);
        [SerializeField, Min(0f)] float recoverTime = 0.38f;
        [Header("Venom Bolt Ring")]
        [SerializeField, Min(0.05f)] float ringCrouchTime = 0.6f;
        [SerializeField, Range(3, 24)] int ringBolts = 10;
        [Tooltip("Seconds to spit the whole ring (bolts leave one after another, rotating).")]
        [SerializeField, Min(0f)] float ringSpinTime = 0.45f;
        [SerializeField, Min(0f)] float ringRadiusTelegraph = 3f;
        [SerializeField] Color venomColor = new Color(0.75f, 1f, 0.2f, 0.95f);
        [Header("Leg motion (CHR_Boss_CyberSpider Leg_L1..L3 / Leg_R1..R3 pivots)")]
        [Tooltip("Empty = every child named Leg_L*/Leg_R* under Model.")]
        [SerializeField] Transform[] legs;
        [SerializeField] float strideDegrees = 16f;
        [SerializeField] float liftDegrees = 14f;
        [SerializeField, Min(0.1f)] float stepsPerMeter = 1.6f;
        [SerializeField] float leapTuckDegrees = 28f;

        S _state = S.Strafe;
        float _stateStart, _nextFlip, _side = 1f;
        bool _nextIsLeap;
        bool _ringNext;
        int _ringFired, _ringsThisAttack;
        float _ringStartAngle;
        Vector3 _leapFrom, _leapTo, _webAt;
        TelegraphMarker _marker;
        Quaternion[] _legRest;
        float[] _legSide;
        int[] _legGroup;
        float _gait, _tuck;
        Vector3 _lastPos;

        public override string State => _state.ToString();
        public override bool CanEvade => _state == S.Strafe || _state == S.Recover;
        public int WebShots { get; private set; }
        public int WebPoolsSpawned { get; private set; }
        public int TripleWebs { get; private set; }
        public int Leaps { get; private set; }
        public int SlamHits { get; private set; }
        public int VenomRings { get; private set; }
        public int VenomBolts { get; private set; }
        public bool IsCrouching => _state == S.RingCrouch;
        public float RingCrouchTime => ringCrouchTime;
        public float CurrentLeapTelegraph => Phase >= 2 ? phaseTwoLeapTelegraph : leapTelegraph;
        public float CurrentAttackInterval => attackInterval * (Phase >= 2 ? phaseTwoIntervalScale : 1f);

        public Transform[] Legs => legs;
        /// <summary>Gait phase in radians; advances with distance moved.</summary>
        public float GaitPhase => _gait;
        /// <summary>0 = legs splayed, 1 = tucked under the body mid-leap.</summary>
        public float LegTuck01 => _tuck;

        protected override void Awake()
        {
            base.Awake();
            if (legs == null || legs.Length == 0)
            {
                var found = new System.Collections.Generic.List<Transform>();
                Transform model = transform.Find("Model");
                if (model != null)
                    foreach (var t in model.GetComponentsInChildren<Transform>(true))
                        if (t.name.StartsWith("Leg_L") || t.name.StartsWith("Leg_R")) found.Add(t);
                legs = found.ToArray();
            }
            _legRest = new Quaternion[legs.Length];
            _legSide = new float[legs.Length];
            _legGroup = new int[legs.Length];
            for (int i = 0; i < legs.Length; i++)
            {
                _legRest[i] = legs[i].localRotation;
                bool left = legs[i].name.StartsWith("Leg_L");
                _legSide[i] = left ? -1f : 1f;
                int n = 1; int.TryParse(legs[i].name.Substring(5), out n);
                // Alternating tripods: L1 R2 L3 step together, then R1 L2 R3.
                _legGroup[i] = ((left ? 0 : 1) + n) % 2;
            }
            _lastPos = transform.position;
        }

        void LateUpdate()
        {
            if (legs == null || legs.Length == 0) return;
            float dt = Time.deltaTime;
            Vector3 delta = transform.position - _lastPos; delta.y = 0f;
            _lastPos = transform.position;
            bool airborne = _state == S.Leaping || _state == S.RingCrouch;
            if (!airborne && !Dead) _gait += delta.magnitude * stepsPerMeter * Mathf.PI * 2f;
            float moving = dt > 0f ? Mathf.Clamp01(delta.magnitude / dt / 2f) : 0f;
            _tuck = Mathf.MoveTowards(_tuck, airborne ? 1f : 0f, dt * 6f);
            // Side-stepping: strafe direction relative to facing tilts the stride.
            float lateral = delta.sqrMagnitude > 0.000001f ? Vector3.Dot(delta.normalized, transform.right) : 0f;
            for (int i = 0; i < legs.Length; i++)
            {
                if (legs[i] == null) continue;
                float ph = _gait + _legGroup[i] * Mathf.PI;
                float swing = Mathf.Sin(ph) * strideDegrees * moving;
                float lift = Mathf.Max(0f, Mathf.Cos(ph)) * liftDegrees * moving;
                float side = _legSide[i];
                // Yaw swings the leg fore/aft, roll lifts the tip; lateral scurry adds a sideways reach.
                Quaternion q = Quaternion.Euler(0f, swing * (1f - Mathf.Abs(lateral) * 0.5f), side * (lift + lateral * side * 6f * moving));
                Quaternion tuck = Quaternion.Euler(0f, 0f, side * leapTuckDegrees * _tuck);
                legs[i].localRotation = _legRest[i] * q * tuck;
            }
        }

        void OnEnable() { Enter(S.Strafe); SetChasing(false); }

        void Enter(S s) { _state = s; _stateStart = Time.time; }

        public override bool IsAirborne => _state == S.Leaping;
        float Elapsed => Time.time - _stateStart;

        void Update()
        {
            if (Dead) return;
            Transform target = Target;
            if (target == null) return;
            switch (_state)
            {
                case S.Strafe:
                    Strafe(target);
                    if (Elapsed >= CurrentAttackInterval)
                    {
                        // Web -> leap slam -> venom ring -> web ...
                        if (_ringNext) { _ringNext = false; StartRing(); }
                        else if (_nextIsLeap) { _nextIsLeap = false; _ringNext = true; StartLeap(target); }
                        else { _nextIsLeap = true; StartWeb(target); }
                    }
                    break;
                case S.WebTelegraph:
                    Face(target.position, 720f);
                    if (Elapsed >= webTelegraph) ShootWeb();
                    break;
                case S.LeapTelegraph:
                    Face(_leapTo, 720f);
                    if (Elapsed >= CurrentLeapTelegraph) { _leapFrom = transform.position; Enter(S.Leaping); }
                    break;
                case S.Leaping:
                    float t = Mathf.Clamp01(Elapsed / leapDuration);
                    Vector3 p = Vector3.Lerp(_leapFrom, _leapTo, t);
                    p.y = _leapFrom.y + leapHeight * 4f * t * (1f - t);
                    transform.position = p;
                    if (t >= 1f) Land();
                    break;
                case S.RingCrouch:
                    Face(target.position, 360f);
                    if (Elapsed >= ringCrouchTime) { Kill(_marker); _ringFired = 0; _ringStartAngle = Random.Range(0f, 360f); Enter(S.RingFiring); Play(CombatSfx.DisruptorPulse); }
                    break;
                case S.RingFiring:
                    FireRing();
                    break;
                case S.Recover:
                    if (Elapsed >= recoverTime) Enter(S.Strafe);
                    break;
            }
        }

        void Strafe(Transform target)
        {
            if (Time.time >= _nextFlip) { _side = -_side; _nextFlip = Time.time + strafeFlipTime * Random.Range(0.8f, 1.2f); }
            Vector3 fromTarget = Flat(transform.position - target.position);
            if (fromTarget.sqrMagnitude < 0.01f) fromTarget = Vector3.back;
            Vector3 radial = fromTarget.normalized;
            Vector3 tangent = Vector3.Cross(Vector3.up, radial) * _side;
            // Hold the strafe ring and slide around it: lateral scurry.
            Vector3 goal = target.position + radial * strafeRadius + tangent * 2.5f;
            goal.y = transform.position.y;
            MoveTowards(goal, strafeSpeed);
            Face(target.position, 540f);
        }

        void StartRing()
        {
            _ringsThisAttack = 0;
            Kill(_marker);
            _marker = TelegraphCircle(transform.position, ringRadiusTelegraph, ringCrouchTime, venomColor);
            Play(CombatSfx.DisruptorBlink);
            Enter(S.RingCrouch);
        }

        void FireRing()
        {
            // Bolts leave one after another around the body: a rotating ring.
            int due = ringSpinTime <= 0f ? ringBolts : Mathf.Min(ringBolts, Mathf.FloorToInt(Elapsed / ringSpinTime * ringBolts) + 1);
            float step = 360f / ringBolts;
            while (_ringFired < due)
            {
                float a = _ringStartAngle + _ringFired * step;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Fire(dir, 0f, transform.position + Vector3.up * 0.8f + dir * 1.2f);
                _ringFired++;
                VenomBolts++;
            }
            if (_ringFired < ringBolts) return;
            VenomRings++;
            _ringsThisAttack++;
            Play(CombatSfx.GlitchHit);
            if (Phase >= 2 && _ringsThisAttack < 2)
            {
                _ringFired = 0;
                _ringStartAngle += step * 0.5f; // offset second ring fills the gaps
                _stateStart = Time.time;
                return;
            }
            Enter(S.Recover);
        }

        void StartWeb(Transform target)
        {
            _webAt = Flat(target.position) + Vector3.up * transform.position.y;
            Kill(_marker);
            _marker = TelegraphLine(transform.position, _webAt, 0.9f, webTelegraph, webColor);
            Enter(S.WebTelegraph);
        }

        void ShootWeb()
        {
            Kill(_marker);
            WebShots++;
            Vector3 dir = DirectionTo(_webAt);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            SpawnPool(_webAt);
            if (Phase >= 2)
            {
                SpawnPool(_webAt + side * tripleWebSpacing);
                SpawnPool(_webAt - side * tripleWebSpacing);
                TripleWebs++;
            }
            Play(CombatSfx.DisruptorPulse);
            Enter(S.Recover);
        }

        void SpawnPool(Vector3 at)
        {
            BossWebPool.Spawn(at, webPoolRadius, webPoolLifetime, webSlow, webMaterial, webColor);
            WebPoolsSpawned++;
        }

        void StartLeap(Transform target)
        {
            _leapTo = Flat(target.position) + Vector3.up * transform.position.y;
            Kill(_marker);
            _marker = TelegraphCircle(_leapTo, slamRadius, CurrentLeapTelegraph, slamColor);
            Play(CombatSfx.DisruptorBlink);
            Enter(S.LeapTelegraph);
        }

        void Land()
        {
            Kill(_marker);
            if (pursuer != null) pursuer.Teleport(_leapTo); else transform.position = _leapTo;
            Leaps++;
            SlamHits += DamageArea(_leapTo, slamRadius, slamDamage);
            ExpandingRing.Spawn(_leapTo, slamRadius * 1.3f, 0.45f, slamColor, 0.3f, telegraphMaterial);
            Play(CombatSfx.ShotgunBoom);
            Enter(S.Recover);
        }

        protected override void OnPaused()
        {
            Kill(_marker);
            if (_state == S.Leaping)
            {
                Vector3 p = transform.position; p.y = _leapFrom.y; transform.position = p; // drop out of the air
            }
            _state = S.Strafe;
        }
    }
}
