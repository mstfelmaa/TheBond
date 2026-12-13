using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// S1 DUNE-WORM. Chases for a while, then burrows (sinks, untargetable: Health.IsInvulnerable and colliders
    /// off), telegraphs a glowing amber eruption ring under the target, and erupts there: area damage plus a
    /// radial bolt burst. Phase 2: a second eruption follows at the target's new position (double eruption).
    /// Alternates with Seismic Line Surge: surfaced and rearing, it sends three sequential glowing tremor
    /// eruptions chasing along the target's heading, each telegraphed by an amber floor ring (dash-dodgeable).
    /// </summary>
    public class BossSandWorm : BossBehaviour
    {
        enum S { Chase, Burrowing, Telegraph, Erupting, Surge, Recover }

        [Header("Timing")]
        [SerializeField, Min(0f)] float chaseTime = 1.95f;
        [SerializeField, Min(0.05f)] float burrowTime = 0.6f;
        [SerializeField, Min(0.05f)] float telegraphTime = 1.1f;
        [SerializeField, Min(0.05f)] float phaseTwoSecondTelegraph = 0.75f;
        [SerializeField, Min(0.05f)] float eruptTime = 0.45f;
        [SerializeField, Min(0f)] float recoverTime = 0.68f;
        [Header("Eruption")]
        [SerializeField, Min(0f)] float eruptionRadius = 2.3f;
        [SerializeField, Min(0f)] float eruptionDamage = 34f;
        [SerializeField, Range(0, 32)] int burstBolts = 10;
        [SerializeField] Color telegraphColor = new Color(1f, 0.62f, 0.12f, 0.95f);
        [Header("Seismic Line Surge")]
        [SerializeField, Range(1, 6)] int surgeTremors = 3;
        [Tooltip("Seconds between successive tremor telegraphs.")]
        [SerializeField, Min(0.05f)] float surgeSpacingTime = 0.38f;
        [Tooltip("Each tremor's telegraph before it erupts.")]
        [SerializeField, Min(0.05f)] float surgeTelegraph = 0.65f;
        [Tooltip("How far ahead of the target, along its heading, each tremor lands (metres).")]
        [SerializeField, Min(0f)] float surgeLead = 1.6f;
        [SerializeField, Min(0f)] float surgeRadius = 1.4f;
        [SerializeField, Min(0f)] float surgeDamage = 23f;
        [Header("Visual")]
        [Tooltip("Visual rig that sinks underground while burrowed (a child of Model).")]
        [SerializeField] Transform rig;
        [SerializeField] float burrowDepth = 2.6f;
        [Header("Head / jaws (CHR_Boss_SandWorm)")]
        [Tooltip("Head pivot: lunges forward and down on every eruption. Empty = child named 'Head' under the rig.")]
        [SerializeField] Transform head;
        [Tooltip("Jaw pivot: snaps open then shut on eruptions and idle chomps. Empty = child named 'Jaws'.")]
        [SerializeField] Transform jaws;
        [SerializeField, Min(0.05f)] float lungeDuration = 0.55f;
        [SerializeField] float lungePitch = 32f;
        [SerializeField] float lungeReach = 0.45f;
        [SerializeField] float jawOpenDegrees = 38f;
        [SerializeField, Min(0.1f)] float idleChompInterval = 2.2f;

        S _state = S.Chase;
        float _stateStart;
        Vector3 _eruptAt;
        bool _secondPending;
        int _cycleEruptions;
        int _cycles;
        int _surgeIssued, _surgeErupted;
        readonly System.Collections.Generic.List<(Vector3 at, float erupt, TelegraphMarker marker)> _tremors = new System.Collections.Generic.List<(Vector3, float, TelegraphMarker)>();
        Vector3 _targetLast, _heading = Vector3.forward;
        TelegraphMarker _marker;
        Vector3 _rigBase;
        Collider[] _colliders;
        Quaternion _headRot, _jawRot;
        Vector3 _headPos;
        float _lungeStart = -10f, _chompStart = -10f, _nextChomp;

        public override string State => _state.ToString();
        public bool IsBurrowed => _state == S.Burrowing || _state == S.Telegraph;
        public int Burrows { get; private set; }
        public int Eruptions { get; private set; }
        public int DoubleEruptions { get; private set; }
        public int EruptionHits { get; private set; }
        public Vector3 LastEruptionPoint { get; private set; }
        public float TelegraphTime => telegraphTime;
        public bool IsSurging => _state == S.Surge;
        public int SurgeLines { get; private set; }
        public int SurgeTremorsErupted { get; private set; }
        public int SurgeHits { get; private set; }
        public System.Collections.Generic.List<Vector3> LastSurgePoints { get; } = new System.Collections.Generic.List<Vector3>();
        public float SurgeTelegraph => surgeTelegraph;
        public int HeadLunges { get; private set; }
        public int JawSnaps { get; private set; }
        /// <summary>0 = jaws shut, 1 = fully open (this frame).</summary>
        public float JawOpen01 { get; private set; }
        /// <summary>0 = head at rest, 1 = full lunge (this frame).</summary>
        public float Lunge01 { get; private set; }
        public Transform Head => head;
        public Transform Jaws => jaws;

        // ---------------------------------------------------------------- knockback immunity
        /// <summary>The worm is rooted in the ground: no shove (Concussion Blast, explosions, collisions) moves it.</summary>
        public bool IsKnockbackImmune => true;
        /// <summary>XZ point the surfaced worm is anchored to (its emerge point).</summary>
        public Vector3 EmergeAnchor => _anchor;
        /// <summary>True in the states where the worm is locked to <see cref="EmergeAnchor"/> (everything but Chase).</summary>
        public bool IsAnchored => _state != S.Chase || !isActiveAndEnabled;
        /// <summary>How many times an external push was undone.</summary>
        public int PushesCancelled { get; private set; }

        Vector3 _anchor;
        Rigidbody _body;
        AnchorGuard _guard;

        /// <summary>
        /// Keeps the worm on its anchor while the boss script itself is paused (stagger, Phase Shield), when its
        /// own Update/LateUpdate do not run. Runtime-only helper, never serialized.
        /// </summary>
        sealed class AnchorGuard : MonoBehaviour
        {
            public BossSandWorm Worm;
            void LateUpdate() { if (Worm != null && !Worm.isActiveAndEnabled) Worm.HoldWhilePaused(); }
            void FixedUpdate() { if (Worm != null && !Worm.isActiveAndEnabled) Worm.HoldWhilePaused(); }
        }

        void HoldWhilePaused()
        {
            if (Dead) return;
            var shield = GetComponent<BossPhaseShield>();
            if (shield != null && shield.IsShieldActive) { _anchor = transform.position; return; } // its brace back-off owns the body
            EnforceAnchor();
        }

        void SetAnchor(Vector3 at) => _anchor = new Vector3(at.x, 0f, at.z);

        /// <summary>Strips any external push and snaps the worm's XZ back onto the anchor.</summary>
        void EnforceAnchor()
        {
            CancelExternalPush();
            Vector3 p = transform.position;
            float dx = p.x - _anchor.x, dz = p.z - _anchor.z;
            if (dx * dx + dz * dz < 1e-6f) return;
            Vector3 at = new Vector3(_anchor.x, p.y, _anchor.z);
            if (pursuer != null && pursuer.UsingNavMesh) pursuer.Teleport(at); else transform.position = at;
            if (_body != null) _body.position = at;
            PushesCancelled++;
        }

        /// <summary>Removes skill knockback slides and horizontal rigidbody velocity (keeps vertical).</summary>
        void CancelExternalPush()
        {
            var kb = GetComponent<TheBond.Player.PlayerKnockback>();
            if (kb != null) Destroy(kb);
            if (_body == null) _body = GetComponent<Rigidbody>(); // may be added at runtime
            if (_body != null && !_body.isKinematic)
            {
                Vector3 v = _body.linearVelocity;
                if (v.x != 0f || v.z != 0f) _body.linearVelocity = new Vector3(0f, v.y, 0f);
                _body.angularVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// While chasing, the worm may only move as fast as its own pursuit allows; anything beyond that this
        /// frame (an instant shove) is undone. Otherwise the anchor follows the worm.
        /// </summary>
        void LimitChaseDisplacement(float dt)
        {
            CancelExternalPush();
            Vector3 p = transform.position;
            Vector3 d = new Vector3(p.x - _anchor.x, 0f, p.z - _anchor.z);
            float speed = pursuer != null ? pursuer.CurrentSpeed + 3f : 3f; // + separation slack
            float allowed = speed * dt + 0.02f;
            if (d.magnitude > allowed)
            {
                Vector3 at = new Vector3(_anchor.x, p.y, _anchor.z) + d.normalized * allowed;
                if (pursuer != null && pursuer.UsingNavMesh) pursuer.Teleport(at); else transform.position = at;
                PushesCancelled++;
            }
            SetAnchor(transform.position);
        }

        void FixedUpdate()
        {
            if (Dead) return;
            if (_state != S.Chase) EnforceAnchor();
            else CancelExternalPush();
        }

        protected override void Awake()
        {
            base.Awake();
            _body = GetComponent<Rigidbody>();
            SetAnchor(transform.position);
            _guard = gameObject.AddComponent<AnchorGuard>();
            _guard.Worm = this;
            _guard.hideFlags = HideFlags.HideInInspector | HideFlags.DontSaveInEditor;
            if (rig == null) { Transform m = transform.Find("Model"); if (m != null && m.childCount > 0) rig = m.GetChild(0); }
            if (rig != null) _rigBase = rig.localPosition;
            if (head == null && rig != null) head = FindDeep(rig, "Head");
            if (jaws == null && (head != null || rig != null)) jaws = FindDeep(head != null ? head : rig, "Jaws");
            if (head != null) { _headRot = head.localRotation; _headPos = head.localPosition; }
            if (jaws != null) _jawRot = jaws.localRotation;
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { Transform f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }

        /// <summary>Head lunge + jaw snap (eruptions; also usable by other attacks).</summary>
        public void Lunge()
        {
            _lungeStart = Time.time;
            HeadLunges++;
            JawSnaps++;
        }

        void LateUpdate()
        {
            // Rooted: after every other script (skill knockback, separation) has moved this frame, undo any shove.
            if (!Dead)
            {
                if (_state == S.Chase) LimitChaseDisplacement(Time.deltaTime);
                else EnforceAnchor();
            }
            if (head == null && jaws == null) return;
            float now = Time.time;
            // Lunge: fast strike out (first 35%), slower recovery.
            float lt = (now - _lungeStart) / lungeDuration;
            float lunge = lt < 0f || lt > 1f ? 0f : lt < 0.35f ? Mathf.SmoothStep(0f, 1f, lt / 0.35f) : Mathf.SmoothStep(1f, 0f, (lt - 0.35f) / 0.65f);
            // Jaws: open wide during the strike, then snap shut hard at the peak.
            float jaw = lt < 0f || lt > 1f ? 0f : lt < 0.3f ? lt / 0.3f : lt < 0.42f ? 1f - (lt - 0.3f) / 0.12f : 0f;
            // Idle chomp while hunting above ground.
            if (!Dead && _state == S.Chase && now >= _nextChomp) { _chompStart = now; _nextChomp = now + idleChompInterval * Random.Range(0.8f, 1.2f); JawSnaps++; }
            float ct = (now - _chompStart) / 0.35f;
            if (ct >= 0f && ct <= 1f) jaw = Mathf.Max(jaw, 0.45f * Mathf.Sin(ct * Mathf.PI));
            Lunge01 = lunge;
            JawOpen01 = jaw;
            if (head != null)
            {
                head.localRotation = _headRot * Quaternion.Euler(lungePitch * lunge, 0f, 0f);
                head.localPosition = _headPos + new Vector3(0f, -0.2f * lunge, lungeReach * lunge);
            }
            if (jaws != null) jaws.localRotation = _jawRot * Quaternion.Euler(jawOpenDegrees * jaw, 0f, 0f);
            _colliders = GetComponentsInChildren<Collider>(true);
        }

        void OnEnable() { Enter(S.Chase); }

        void Enter(S s)
        {
            _state = s;
            _stateStart = Time.time;
            SetAnchor(transform.position); // emerge / surfaced attacks lock here (Erupt teleports first)
            SetChasing(s == S.Chase);
        }

        float Elapsed => Time.time - _stateStart;

        void TrackHeading(Transform target)
        {
            if (target == null) return;
            Vector3 v = Flat(target.position - _targetLast);
            _targetLast = target.position;
            if (v.sqrMagnitude > 0.0004f) _heading = Vector3.Lerp(_heading, v.normalized, 0.35f).normalized;
        }

        void BeginSurge()
        {
            SurgeLines++;
            _surgeIssued = 0;
            _surgeErupted = 0;
            _tremors.Clear();
            LastSurgePoints.Clear();
            Transform t = Target;
            // A standing target: the line runs from the worm through the target.
            if (t != null && Flat(t.position - _targetLast).sqrMagnitude < 0.0004f) _heading = DirectionTo(t.position);
            Lunge();
            Play(CombatSfx.DisruptorPulse);
            Enter(S.Surge);
        }

        void UpdateSurge(Transform target)
        {
            if (target != null) Face(target.position, 300f);
            // Issue tremors one after another, each placed ahead of the target along its current heading.
            if (_surgeIssued < surgeTremors && Elapsed >= _surgeIssued * surgeSpacingTime)
            {
                Vector3 at = target != null ? Flat(target.position) + _heading * surgeLead * (_surgeIssued == 0 ? 0.5f : 1f) : transform.position + transform.forward * (2f + _surgeIssued * 2f);
                at.y = transform.position.y;
                _tremors.Add((at, Time.time + surgeTelegraph, TelegraphCircle(at, surgeRadius, surgeTelegraph, telegraphColor)));
                _surgeIssued++;
                Play(CombatSfx.DisruptorBlink);
            }
            for (int i = 0; i < _tremors.Count; i++)
            {
                var tr = _tremors[i];
                if (tr.erupt < 0f || Time.time < tr.erupt) continue;
                Kill(tr.marker);
                SurgeHits += DamageArea(tr.at, surgeRadius, surgeDamage);
                ExpandingRing.Spawn(tr.at, surgeRadius * 1.5f, 0.4f, telegraphColor, 0.3f, telegraphMaterial);
                Play(CombatSfx.Explosion);
                LastSurgePoints.Add(tr.at);
                SurgeTremorsErupted++;
                _surgeErupted++;
                JawSnaps++;
                _tremors[i] = (tr.at, -1f, null);
            }
            if (_surgeErupted >= surgeTremors) { _tremors.Clear(); Enter(S.Recover); }
        }

        void Update()
        {
            TrackHeading(Target);
            if (Dead) return;
            Transform target = Target;
            switch (_state)
            {
                case S.Chase:
                    if (target != null && Elapsed >= chaseTime)
                    {
                        // Burrow eruption and Seismic Line Surge alternate (burrow first).
                        if (_cycles++ % 2 == 0) { Burrows++; _cycleEruptions = 0; SetUnderground(true); Enter(S.Burrowing); }
                        else BeginSurge();
                    }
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
                case S.Surge:
                    UpdateSurge(target);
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
            Lunge();
            // Phase 2: the first eruption of a cycle is followed by a second one.
            _cycleEruptions++;
            _secondPending = Phase >= 2 && _cycleEruptions == 1;
            Enter(S.Erupting);
        }

        void SetUnderground(bool under)
        {
            if (health != null) health.IsInvulnerable = under;
            if (_colliders == null) return; // paused before Awake (inactive scene object)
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
            foreach (var tr in _tremors) Kill(tr.marker);
            _tremors.Clear();
            if (health != null && !health.IsDead) SetUnderground(false);
            SetRigDepth(0f);
            _secondPending = false;
        }
    }
}
