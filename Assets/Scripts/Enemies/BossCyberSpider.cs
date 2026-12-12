using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S2 ARACHNE-02. Scurries sideways around the target, alternating two telegraphed attacks:
    /// a web shot (line telegraph, then a slowing <see cref="BossWebPool"/> under the target) and a leap slam
    /// (ring telegraph at the target, arcing jump, area damage on landing).
    /// Phase 2: triple web (three pools) and faster leaps (shorter telegraph and cooldown).
    /// </summary>
    public class BossCyberSpider : BossBehaviour
    {
        enum S { Strafe, WebTelegraph, LeapTelegraph, Leaping, Recover }

        [Header("Strafe")]
        [SerializeField, Min(0f)] float strafeRadius = 6.5f;
        [SerializeField, Min(0f)] float strafeSpeed = 5f;
        [SerializeField, Min(0.1f)] float strafeFlipTime = 1.3f;
        [SerializeField, Min(0.1f)] float attackInterval = 1.8f;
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
        [SerializeField, Min(0f)] float slamDamage = 24f;
        [SerializeField] Color slamColor = new Color(1f, 0.35f, 0.1f, 0.95f);
        [SerializeField, Min(0f)] float recoverTime = 0.5f;

        S _state = S.Strafe;
        float _stateStart, _nextFlip, _side = 1f;
        bool _nextIsLeap;
        Vector3 _leapFrom, _leapTo, _webAt;
        TelegraphMarker _marker;

        public override string State => _state.ToString();
        public int WebShots { get; private set; }
        public int WebPoolsSpawned { get; private set; }
        public int TripleWebs { get; private set; }
        public int Leaps { get; private set; }
        public int SlamHits { get; private set; }
        public float CurrentLeapTelegraph => Phase >= 2 ? phaseTwoLeapTelegraph : leapTelegraph;
        public float CurrentAttackInterval => attackInterval * (Phase >= 2 ? phaseTwoIntervalScale : 1f);

        void OnEnable() { Enter(S.Strafe); SetChasing(false); }

        void Enter(S s) { _state = s; _stateStart = Time.time; }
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
                        if (_nextIsLeap) StartLeap(target); else StartWeb(target);
                        _nextIsLeap = !_nextIsLeap;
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
