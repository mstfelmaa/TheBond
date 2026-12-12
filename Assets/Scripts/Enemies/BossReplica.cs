using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S5 MIRROR OPERATIVE: an obsidian-crimson copy of the operative using her moves. Keeps mid range, then
    /// picks a tactical dash (sidestep), a telegraphed Rail beam, a shotgun spread, or (when close) a
    /// telegraphed slash. Phase 2: dashes chain straight into a Rail shot, twice.
    /// Triple Dash-Slash Combo: three quick chained lunges, each re-aimed at the target and shown first by a
    /// red arc telegraph at the strike point, ending in a frontal slash (dash i-frames dodge each one).
    /// Drives the operative Animator (Speed float, Shoot trigger, IsDead bool) without a separate driver.
    /// </summary>
    public class BossReplica : BossBehaviour
    {
        enum S { Reposition, Dash, RailTelegraph, SlashTelegraph, ComboTelegraph, ComboLunge, Recover }

        [Header("Movement")]
        [SerializeField, Min(0f)] float preferredRange = 6f;
        [SerializeField, Min(0f)] float moveSpeed = 3.6f;
        [SerializeField, Min(0.1f)] float decideInterval = 1.12f;
        [Header("Dash")]
        [SerializeField, Min(0f)] float dashDistance = 4f;
        [SerializeField, Min(0.02f)] float dashDuration = 0.18f;
        [Header("Rail")]
        [SerializeField, Min(0.05f)] float railTelegraph = 0.7f;
        [SerializeField, Min(0.05f)] float phaseTwoRailTelegraph = 0.45f;
        [SerializeField, Min(1f)] float railLength = 18f;
        [SerializeField, Min(0.05f)] float railHalfWidth = 0.4f;
        [SerializeField, Min(0f)] float railDamage = 36f;
        [SerializeField] Material railMaterial;
        [SerializeField] Color railColor = new Color(1f, 0.15f, 0.25f, 1f);
        [Header("Shotgun")]
        [SerializeField, Range(1, 9)] int shotgunPellets = 5;
        [SerializeField, Range(0f, 90f)] float shotgunArc = 35f;
        [Header("Slash")]
        [SerializeField, Min(0f)] float slashRange = 2.4f;
        [SerializeField, Range(10f, 360f)] float slashArc = 140f;
        [SerializeField, Min(0.05f)] float slashTelegraph = 0.35f;
        [SerializeField, Min(0f)] float slashDamage = 29f;
        [SerializeField, Min(0f)] float recoverTime = 0.34f;
        [Header("Triple Dash-Slash Combo")]
        [SerializeField, Range(1, 5)] int comboSlashes = 3;
        [SerializeField, Min(0.05f)] float comboTelegraph = 0.32f;
        [SerializeField, Min(0.02f)] float comboLungeTime = 0.12f;
        [SerializeField, Min(0f)] float comboLungeDistance = 3.2f;
        [Tooltip("Stops this far short of the target so the slash lands in front of it.")]
        [SerializeField, Min(0f)] float comboStandOff = 1.1f;
        [SerializeField, Min(0f)] float comboSlashRange = 2.3f;
        [SerializeField, Range(10f, 360f)] float comboSlashArc = 120f;
        [SerializeField, Min(0f)] float comboSlashDamage = 21f;
        [Header("Animation")]
        [SerializeField] Animator animator;

        S _state = S.Reposition;
        float _stateStart;
        int _choice;
        int _chainLeft;
        int _comboLeft;
        Vector3 _comboFrom, _comboTo;
        GameObject _arc;
        Vector3 _dashFrom, _dashTo, _railDir;
        TelegraphMarker _marker;
        LineRenderer _rail;
        float _railOff;
        Vector3 _lastPos;
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int ShootId = Animator.StringToHash("Shoot");
        static readonly int DeadId = Animator.StringToHash("IsDead");

        public override string State => _state.ToString();
        public int Dashes { get; private set; }
        public int RailShots { get; private set; }
        public int RailHits { get; private set; }
        public int ShotgunVolleys { get; private set; }
        public int Slashes { get; private set; }
        public int SlashHits { get; private set; }
        public int ChainedDashRails { get; private set; }
        public int ComboSequences { get; private set; }
        public int ComboSlashes { get; private set; }
        public int ComboHits { get; private set; }
        public bool IsComboing => _state == S.ComboTelegraph || _state == S.ComboLunge;

        protected override void Awake()
        {
            base.Awake();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            var go = new GameObject("RailBeam");
            go.transform.SetParent(transform, false);
            _rail = go.AddComponent<LineRenderer>();
            _rail.sharedMaterial = railMaterial != null ? railMaterial : telegraphMaterial;
            _rail.useWorldSpace = true;
            _rail.positionCount = 2;
            _rail.startColor = _rail.endColor = railColor;
            _rail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _rail.enabled = false;
            _lastPos = transform.position;
            health.Died += _ => { if (animator != null && HasParam(DeadId)) animator.SetBool(DeadId, true); };
        }

        bool HasParam(int id)
        {
            foreach (var p in animator.parameters) if (p.nameHash == id) return true;
            return false;
        }

        void OnEnable() { Enter(S.Reposition); }
        void Enter(S s) { _state = s; _stateStart = Time.time; }
        float Elapsed => Time.time - _stateStart;

        void Update()
        {
            if (_rail.enabled && Time.time >= _railOff) _rail.enabled = false;
            if (Dead) return;
            SetChasing(false);
            Transform target = Target;
            if (target != null)
            {
                switch (_state)
                {
                    case S.Reposition: Reposition(target); break;
                    case S.Dash: DashStep(target); break;
                    case S.RailTelegraph:
                        if (Elapsed >= (Phase >= 2 ? phaseTwoRailTelegraph : railTelegraph)) FireRail();
                        break;
                    case S.SlashTelegraph:
                        Face(target.position, 720f);
                        if (Elapsed >= slashTelegraph) Slash(target);
                        break;
                    case S.ComboTelegraph:
                        if (Elapsed >= comboTelegraph) { KillArc(); Enter(S.ComboLunge); Play(CombatSfx.DisruptorBlink); }
                        break;
                    case S.ComboLunge:
                        ComboLungeStep(target);
                        break;
                    case S.Recover:
                        if (Elapsed >= recoverTime) Enter(S.Reposition);
                        break;
                }
            }
            DriveAnimator();
        }

        void DriveAnimator()
        {
            float speed = Flat(transform.position - _lastPos).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            _lastPos = transform.position;
            if (animator != null && animator.runtimeAnimatorController != null && HasParam(SpeedId))
                animator.SetFloat(SpeedId, speed, 0.1f, Time.deltaTime);
        }

        void Shoot() { if (animator != null && animator.runtimeAnimatorController != null && HasParam(ShootId)) animator.SetTrigger(ShootId); }

        void Reposition(Transform target)
        {
            Vector3 t = Flat(target.position);
            Vector3 away = Flat(transform.position) - t;
            if (away.sqrMagnitude < 0.01f) away = Vector3.back;
            Vector3 goal = t + away.normalized * preferredRange;
            goal.y = transform.position.y;
            MoveTowards(goal, moveSpeed, 0.3f);
            Face(target.position, 600f);
            if (Elapsed < decideInterval) return;

            float dist = FlatMotion.FlatDistance(transform.position, target.position);
            if (dist <= slashRange + 0.4f) { StartSlash(); return; }
            switch (_choice++ % 4)
            {
                case 0: StartDash(target, Phase >= 2 ? 2 : 0); break;
                case 1: StartRail(target); break;
                case 3: ComboSequences++; _comboLeft = comboSlashes; StartComboStep(target); break;
                default:
                    FireSpread(target.position - transform.position, shotgunPellets, shotgunArc);
                    ShotgunVolleys++;
                    Shoot();
                    Play(CombatSfx.ShotgunBoom);
                    Enter(S.Recover);
                    break;
            }
        }

        void StartDash(Transform target, int chainRails)
        {
            _chainLeft = chainRails;
            Vector3 toT = DirectionTo(target.position);
            Vector3 side = Vector3.Cross(Vector3.up, toT) * (Random.value < 0.5f ? 1f : -1f);
            _dashFrom = transform.position;
            _dashTo = transform.position + side * dashDistance;
            Dashes++;
            Play(CombatSfx.DisruptorBlink);
            Enter(S.Dash);
        }

        void DashStep(Transform target)
        {
            float t = Mathf.Clamp01(Elapsed / dashDuration);
            Vector3 p = Vector3.Lerp(_dashFrom, _dashTo, t);
            if (pursuer != null) pursuer.Teleport(p); else transform.position = p;
            Face(target.position, 1080f);
            if (t < 1f) return;
            if (_chainLeft > 0) { StartRail(target); return; } // phase 2: dash chains straight into a rail
            Enter(S.Recover);
        }

        void StartRail(Transform target)
        {
            _railDir = DirectionTo(target.position);
            Kill(_marker);
            float tele = Phase >= 2 ? phaseTwoRailTelegraph : railTelegraph;
            _marker = TelegraphLine(transform.position, transform.position + _railDir * railLength, railHalfWidth * 2f, tele, railColor);
            transform.rotation = Quaternion.LookRotation(_railDir);
            Play(CombatSfx.DisruptorBlink);
            Enter(S.RailTelegraph);
        }

        void FireRail()
        {
            Kill(_marker);
            Vector3 from = transform.position + Vector3.up * muzzleHeight + _railDir * 0.6f;
            Vector3 to = from + _railDir * railLength;
            RailShots++;
            if (DamageAlongLine(from, to, railHalfWidth, railDamage)) RailHits++;
            _rail.SetPosition(0, from);
            _rail.SetPosition(1, to);
            _rail.widthMultiplier = railHalfWidth;
            _rail.enabled = true;
            _railOff = Time.time + 0.18f;
            Shoot();
            Play(CombatSfx.RangedCrack);
            if (_chainLeft > 0)
            {
                _chainLeft--;
                ChainedDashRails++;
                if (_chainLeft > 0 && Target != null) { StartDash(Target, _chainLeft); return; }
            }
            Enter(S.Recover);
        }

        void StartComboStep(Transform target)
        {
            Vector3 dir = DirectionTo(target.position);
            float dist = FlatMotion.FlatDistance(transform.position, target.position);
            float travel = Mathf.Clamp(dist - comboStandOff, 0.5f, comboLungeDistance);
            _comboFrom = transform.position;
            _comboTo = transform.position + dir * travel;
            transform.rotation = Quaternion.LookRotation(dir);
            KillArc();
            _arc = SpawnArc(_comboTo, dir, comboSlashRange, comboSlashArc, comboTelegraph, railColor);
            Enter(S.ComboTelegraph);
        }

        void ComboLungeStep(Transform target)
        {
            float t = Mathf.Clamp01(Elapsed / comboLungeTime);
            Vector3 p = Vector3.Lerp(_comboFrom, _comboTo, t);
            if (pursuer != null) pursuer.Teleport(p); else transform.position = p;
            if (t < 1f) return;
            // Slash at the end of the lunge: cone in front, through TryDamage (dash i-frames dodge it).
            ComboSlashes++;
            var h = TargetHealth;
            if (IsOpponent(h) && FlatMotion.FlatDistance(transform.position, h.transform.position) <= comboSlashRange)
            {
                float angle = Vector3.Angle(transform.forward, Flat(h.transform.position - transform.position));
                if (angle <= comboSlashArc * 0.5f && h.TryDamage(comboSlashDamage, health.Domain)) ComboHits++;
            }
            Shoot();
            Play(CombatSfx.MetalHit);
            _comboLeft--;
            if (_comboLeft > 0 && target != null) StartComboStep(target);
            else Enter(S.Recover);
        }

        /// <summary>A flat red arc (the slash's reach) at <paramref name="center"/>, facing <paramref name="dir"/>; fades and self-destructs.</summary>
        GameObject SpawnArc(Vector3 center, Vector3 dir, float radius, float arcDegrees, float duration, Color color)
        {
            var go = new GameObject("Telegraph_ReplicaArc");
            go.transform.position = new Vector3(center.x, transform.position.y + 0.05f, center.z);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = telegraphMaterial;
            l.useWorldSpace = true;
            l.widthMultiplier = 0.14f;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            const int n = 18;
            l.positionCount = n + 2;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            Vector3 c = go.transform.position - dir * radius * 0.35f;
            l.SetPosition(0, c);
            for (int i = 0; i <= n; i++)
            {
                float a = (yaw - arcDegrees * 0.5f + arcDegrees * i / n) * Mathf.Deg2Rad;
                l.SetPosition(i + 1, c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius);
            }
            l.loop = true;
            l.startColor = l.endColor = color;
            Destroy(go, duration + 0.05f);
            return go;
        }

        void KillArc() { if (_arc != null) Destroy(_arc); _arc = null; }

        void StartSlash()
        {
            Kill(_marker);
            _marker = TelegraphCircle(transform.position, slashRange, slashTelegraph, railColor);
            Enter(S.SlashTelegraph);
        }

        void Slash(Transform target)
        {
            Kill(_marker);
            Slashes++;
            var h = TargetHealth;
            if (IsOpponent(h) && FlatMotion.FlatDistance(transform.position, h.transform.position) <= slashRange)
            {
                float angle = Vector3.Angle(transform.forward, Flat(h.transform.position - transform.position));
                if (angle <= slashArc * 0.5f && h.TryDamage(slashDamage, health.Domain)) SlashHits++;
            }
            ExpandingRing.Spawn(transform.position, slashRange, 0.25f, railColor, 0.25f, telegraphMaterial);
            Play(CombatSfx.MetalHit);
            Enter(S.Recover);
        }

        protected override void OnPaused()
        {
            KillArc();
            _comboLeft = 0;
            Kill(_marker);
            if (_rail != null) _rail.enabled = false;
            _chainLeft = 0;
        }
    }
}
