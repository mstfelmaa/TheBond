using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// Keeps the digital partner close to a configurable follow target (the player, or a test fixture).
    /// By default the partner glides on a smooth circular orbit around the target (XZ plane only). The
    /// orbit point is pulled in front of solid scenery and every step slides along walls/cover, so the
    /// partner never clips outside the arena. While firing it briefly drifts toward its target, then
    /// resumes the orbit. With orbiting off it falls back to the old fixed rear offset.
    /// If the partner falls too far behind (&gt; 8.5 m) or is snagged on geometry (&gt; 4 m away and moving under
    /// 0.35 m in 1.5 s), it phase-warps to a clear orbit point beside the operative with a cyan ring/flash cue
    /// (2 s cooldown), so it always stays available in the arena.
    /// </summary>
    [DisallowMultipleComponent]
    public class PartnerFollower : MonoBehaviour
    {
        [Tooltip("Who the partner follows. Assign the player root Transform (or a test fixture).")]
        [SerializeField] Transform followTarget;

        [Tooltip("Fallback stand point relative to the follow target, in world XZ, when orbiting is off.")]
        [SerializeField] Vector3 followOffset = new Vector3(-1.5f, 0f, -1f);

        [Tooltip("Distance from the anchor point at which the partner stops moving (rear-follow mode).")]
        [SerializeField, Min(0f)] float arriveDistance = 0.3f;

        [SerializeField, Min(0f)] float moveSpeed = 6f;

        [Tooltip("Beyond this distance from the anchor the partner uses catchUpSpeed.")]
        [SerializeField, Min(0f)] float catchUpDistance = 5f;

        [SerializeField, Min(0f)] float catchUpSpeed = 11f;

        [Tooltip("Beyond this distance the partner snaps to the anchor. 0 disables snapping.")]
        [SerializeField, Min(0f)] float teleportDistance = 18f;

        [SerializeField, Min(0f)] float turnSpeed = 720f;

        [Tooltip("Pull the anchor back in front of solid scenery (non-trigger colliders that are not actors) between the follow target and the offset point, so the partner never stands inside or behind a wall.")]
        [SerializeField] bool keepAnchorInFrontOfWalls = true;

        [Tooltip("Gap kept between the anchor and a blocking wall.")]
        [SerializeField, Min(0f)] float wallClearance = 0.5f;

        [Tooltip("Height above the follow target's pivot used for the wall check.")]
        [SerializeField, Min(0f)] float wallCheckHeight = 1f;

        [Header("Circular orbit")]
        [Tooltip("Orbit the follow target instead of standing at a fixed rear offset.")]
        [SerializeField] bool orbitEnabled = true;
        [SerializeField, Min(0.1f)] float orbitRadius = 2.2f;
        [Tooltip("Orbit speed in radians per second (positive = counter-clockwise seen from above).")]
        [SerializeField] float orbitAngularSpeed = 1.4f;
        [Tooltip("Time to catch up with the moving orbit point (SmoothDamp). Lower = tighter.")]
        [SerializeField, Min(0.01f)] float orbitSmoothTime = 0.22f;
        [Tooltip("Maximum forward lean (degrees) into the partner's velocity.")]
        [SerializeField, Range(0f, 45f)] float maxLeanAngle = 14f;
        [Tooltip("Speed (m/s) at which the lean reaches maxLeanAngle.")]
        [SerializeField, Min(0.1f)] float leanFullSpeed = 4f;
        [SerializeField, Min(0.01f)] float leanSmoothTime = 0.15f;

        [Header("Firing shift")]
        [Tooltip("How far the orbit point slides toward the target the partner is shooting.")]
        [SerializeField, Min(0f)] float targetShiftDistance = 0.7f;
        [Tooltip("How long the partner leans toward its target after a shot before resuming the orbit.")]
        [SerializeField, Min(0f)] float targetShiftHold = 0.3f;
        [SerializeField, Min(0.01f)] float targetShiftBlendTime = 0.12f;

        [Header("Wall sliding")]
        [Tooltip("Radius of the partner's body used when sliding along walls.")]
        [SerializeField, Min(0.01f)] float bodyRadius = 0.35f;

        [Header("Phase-back (unstuck)")]
        [Tooltip("Flat distance to the operative beyond which the partner phase-warps back beside them.")]
        [SerializeField, Min(0f)] float phaseWarpDistance = 8.5f;
        [Tooltip("Beyond this distance, a partner that barely moves for stuckTime is considered snagged.")]
        [SerializeField, Min(0f)] float stuckDistance = 4f;
        [Tooltip("Less movement than this (m) over stuckTime counts as stuck.")]
        [SerializeField, Min(0f)] float stuckMoveThreshold = 0.35f;
        [SerializeField, Min(0.1f)] float stuckTime = 1.5f;
        [Tooltip("Distance from the operative of the clear point the partner phases to.")]
        [SerializeField, Min(0.1f)] float phaseRadius = 2.2f;
        [SerializeField, Min(0f)] float phaseWarpCooldown = 2f;
        [SerializeField] Color phaseColor = new Color(0.2f, 0.95f, 1f, 1f);
        [Tooltip("Ring material for the phase cue. Empty = the partner's beam (LineRenderer) material.")]
        [SerializeField] Material phaseRingMaterial;

        readonly RaycastHit[] _wallHits = new RaycastHit[16];
        bool _orbitInitialised;
        PartnerAutoAttack _attack;
        float _currentAngularSpeed;
        float _orbitAngle;
        Vector3 _velocity, _smoothVelocity;
        Quaternion _yaw = Quaternion.identity;
        float _lean, _leanVelocity;
        Vector3 _leanAxis = Vector3.right;
        Transform _shiftTarget;
        float _shiftUntil = -1f;
        float _shiftWeight, _shiftWeightVelocity;
        Vector3 _shiftDirection;

        /// <summary>Optional point of interest to face (set by the auto-attack). Null faces movement / the player's direction.</summary>
        public Transform LookTarget { get; set; }

        public Transform FollowTarget => followTarget;

        public void SetFollowTarget(Transform target) => followTarget = target;

        public bool IsOrbiting => orbitEnabled;
        public float OrbitRadius { get => orbitRadius; set => orbitRadius = Mathf.Max(0.1f, value); }
        public float OrbitAngularSpeed { get => orbitAngularSpeed; set => orbitAngularSpeed = value; }
        /// <summary>Current orbit phase in radians (unwrapped, keeps growing).</summary>
        public float OrbitAngle => _orbitAngle;
        /// <summary>Current XZ velocity of the partner (m/s).</summary>
        public Vector3 Velocity => _velocity;
        /// <summary>Current lean into the velocity, in degrees.</summary>
        public float LeanDegrees => _lean;
        /// <summary>0..1: how strongly the partner is drifting toward its firing target right now.</summary>
        public float TargetShiftWeight => _shiftWeight;
        /// <summary>Number of steps that were shortened or redirected by a wall (for tests and debugging).</summary>
        public int WallSlides { get; private set; }

        /// <summary>Phase-warps back beside the operative (too far, or snagged on geometry).</summary>
        public int PhaseWarps { get; private set; }
        /// <summary>Why the last phase-warp fired: "Distant" or "Stuck".</summary>
        public string LastPhaseReason { get; private set; } = "";
        public Vector3 LastPhaseFrom { get; private set; }
        public Vector3 LastPhaseTo { get; private set; }
        public float LastPhaseTime { get; private set; } = -100f;
        public float PhaseWarpDistance => phaseWarpDistance;
        public float PhaseWarpCooldown => phaseWarpCooldown;
        /// <summary>Raised right after a phase-warp (the partner is at its new spot).</summary>
        public event System.Action<PartnerFollower> PhaseWarped;

        readonly Collider[] _overlap = new Collider[16];
        Vector3 _stuckRef;
        float _stuckSince;

        /// <summary>
        /// Called by the auto-attack when a shot lands: the partner drifts slightly toward
        /// <paramref name="target"/> for a moment, then resumes its orbit.
        /// </summary>
        public void NotifyFired(Transform target)
        {
            if (target == null) return;
            _shiftTarget = target;
            _shiftUntil = Time.time + targetShiftHold;
        }

        /// <summary>The XZ point the partner is trying to reach (keeps the partner's own height).</summary>
        public Vector3 AnchorPosition
        {
            get
            {
                Vector3 anchor = followTarget.position + DesiredOffset();
                if (keepAnchorInFrontOfWalls)
                    anchor = ClampAnchorToWalls(anchor);
                anchor.y = transform.position.y;
                return anchor;
            }
        }

        Vector3 DesiredOffset()
        {
            // Lead the phase by the smoothing lag so the partner rides the circle instead of cutting inside it.
            float a = _orbitAngle + _currentAngularSpeed * orbitSmoothTime;
            Vector3 offset = orbitEnabled
                ? new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * orbitRadius
                : followOffset;
            if (_shiftWeight > 0.001f)
                offset += _shiftDirection * (targetShiftDistance * _shiftWeight);
            return offset;
        }

        Vector3 ClampAnchorToWalls(Vector3 anchor)
        {
            Vector3 origin = followTarget.position + Vector3.up * wallCheckHeight;
            Vector3 delta = FlatMotion.Flatten(anchor - followTarget.position);
            float length = delta.magnitude;
            if (length < 0.0001f)
                return anchor;

            Vector3 direction = delta / length;
            float reach = length + wallClearance;
            if (!NearestWall(origin, direction, reach, out RaycastHit hit))
                return anchor;
            float allowed = Mathf.Max(0f, hit.distance - wallClearance);
            return followTarget.position + direction * Mathf.Min(length, allowed);
        }

        /// <summary>Nearest solid non-actor hit along a ray (actors and our own colliders never block).</summary>
        bool NearestWall(Vector3 origin, Vector3 direction, float reach, out RaycastHit nearestHit)
        {
            nearestHit = default;
            int count = Physics.RaycastNonAlloc(origin, direction, _wallHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _wallHits[i].collider;
                if (hit == null) continue;
                if ((followTarget != null && hit.transform.IsChildOf(followTarget)) || hit.transform.IsChildOf(transform))
                    continue;
                if (hit.GetComponentInParent<Health>() != null)
                    continue; // actors (player, partner, enemies) never block the follow point
                if (_wallHits[i].distance < nearest)
                {
                    nearest = _wallHits[i].distance;
                    nearestHit = _wallHits[i];
                }
            }
            return nearest < float.MaxValue;
        }

        void Awake()
        {
            _attack = GetComponent<PartnerAutoAttack>();
            _currentAngularSpeed = orbitAngularSpeed;
        }

        void OnEnable()
        {
            _yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            _orbitInitialised = false;
            _stuckRef = transform.position;
            _stuckSince = Time.time;
        }

        void InitialiseOrbit()
        {
            Vector3 rel = FlatMotion.Flatten(transform.position - followTarget.position);
            _orbitAngle = rel.sqrMagnitude > 0.01f ? Mathf.Atan2(rel.z, rel.x) : Mathf.Atan2(followOffset.z, followOffset.x);
            _orbitInitialised = true;
        }

        void Update()
        {
            if (followTarget == null)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!_orbitInitialised) InitialiseOrbit();

            UpdateShift(dt);
            // The orbit spins only while the partner is online: a disabled or offline (Last Stand) partner
            // eases to a stop and hovers in its current slot, dimmed.
            float spinGoal = IsPartnerActive() ? orbitAngularSpeed : 0f;
            _currentAngularSpeed = Mathf.MoveTowards(_currentAngularSpeed, spinGoal, Mathf.Abs(orbitAngularSpeed) * 4f * dt + 0.0001f);
            if (orbitEnabled) _orbitAngle += _currentAngularSpeed * dt;

            Vector3 anchor = AnchorPosition;
            float distance = FlatMotion.FlatDistance(transform.position, anchor);

            if (teleportDistance > 0f && distance > teleportDistance)
            {
                transform.position = anchor;
                _velocity = _smoothVelocity = Vector3.zero;
                distance = 0f;
            }
            if (UpdatePhaseBack())
            {
                anchor = AnchorPosition;
                distance = FlatMotion.FlatDistance(transform.position, anchor);
            }

            Vector3 before = transform.position;
            Vector3 goal;
            if (orbitEnabled)
            {
                float maxSpeed = distance > catchUpDistance ? catchUpSpeed : Mathf.Max(moveSpeed, orbitRadius * Mathf.Abs(orbitAngularSpeed) * 2f);
                goal = Vector3.SmoothDamp(before, anchor, ref _smoothVelocity, orbitSmoothTime, maxSpeed, dt);
                goal.y = before.y;
            }
            else
            {
                float speed = distance > catchUpDistance ? catchUpSpeed : moveSpeed;
                Vector3 delta = FlatMotion.Flatten(anchor - before);
                float d = delta.magnitude;
                goal = d <= arriveDistance ? before : before + delta / d * Mathf.Min(speed * dt, d - arriveDistance);
            }

            int slidesBefore = WallSlides;
            transform.position = SlideAlongWalls(before, goal);
            Vector3 moved = FlatMotion.Flatten(transform.position - before);
            _velocity = moved / dt;
            if (WallSlides != slidesBefore) _smoothVelocity = _velocity; // a wall ate part of the step: drop that momentum

            UpdateRotation(moved, dt);
        }

        // ---------------------------------------------------------------- phase-back (unstuck)

        /// <summary>
        /// Too far from the operative (&gt; phaseWarpDistance), or more than stuckDistance away while barely moving
        /// for stuckTime (snagged behind a pillar): phase-warp to a clear orbit point beside the operative.
        /// Returns true when it warped this frame.
        /// </summary>
        bool UpdatePhaseBack()
        {
            Vector3 pos = transform.position;
            float toOperative = FlatMotion.FlatDistance(pos, followTarget.position);
            float now = Time.time;
            if (toOperative <= stuckDistance || FlatMotion.FlatDistance(pos, _stuckRef) > stuckMoveThreshold)
            {
                _stuckRef = pos;
                _stuckSince = now;
            }
            if (now - LastPhaseTime < phaseWarpCooldown) return false;
            string reason = null;
            if (phaseWarpDistance > 0f && toOperative > phaseWarpDistance) reason = "Distant";
            else if (stuckDistance > 0f && toOperative > stuckDistance && now - _stuckSince >= stuckTime) reason = "Stuck";
            if (reason == null) return false;
            PhaseWarpTo(reason);
            return true;
        }

        /// <summary>Phase-warps the partner beside the operative now (ignores the triggers, respects nothing else).</summary>
        public void PhaseWarpTo(string reason = "Forced")
        {
            if (followTarget == null) return;
            Vector3 from = transform.position;
            Vector3 to = FindClearPhasePoint(out float angle);
            to.y = from.y;
            transform.position = to;
            _orbitAngle = angle - _currentAngularSpeed * orbitSmoothTime; // land on the orbit, not behind it
            _velocity = _smoothVelocity = Vector3.zero;
            _stuckRef = to;
            _stuckSince = Time.time;
            LastPhaseTime = Time.time;
            LastPhaseFrom = from;
            LastPhaseTo = to;
            LastPhaseReason = reason;
            PhaseWarps++;
            PhaseCue(from, to);
            PhaseWarped?.Invoke(this);
        }

        /// <summary>
        /// A point phaseRadius from the operative that is not inside or behind scenery (overlap test + clear line
        /// from the operative) and, where the arena has a NavMesh / floor, over walkable ground. Tries the current
        /// orbit angle first, then fans out both ways.
        /// </summary>
        Vector3 FindClearPhasePoint(out float angle)
        {
            Vector3 c = followTarget.position;
            float start = _orbitAngle;
            bool meshHere = UnityEngine.AI.NavMesh.SamplePosition(c, out _, 2f, UnityEngine.AI.NavMesh.AllAreas);
            bool floorHere = Physics.Raycast(c + Vector3.up * 1f, Vector3.down, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < 16; i++)
            {
                float step = (i + 1) / 2 * (Mathf.PI / 8f) * (i % 2 == 0 ? 1f : -1f);
                float a = start + step;
                Vector3 p = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * phaseRadius;
                if (!IsClearPhasePoint(c, p, meshHere, floorHere)) continue;
                angle = a;
                return p;
            }
            // Boxed in: the wall-clamped point along the orbit direction (never past a wall), at worst the operative.
            angle = start;
            Vector3 dir = new Vector3(Mathf.Cos(start), 0f, Mathf.Sin(start));
            float reach = phaseRadius;
            if (NearestWall(c + Vector3.up * wallCheckHeight, dir, phaseRadius + wallClearance, out RaycastHit hit))
                reach = Mathf.Max(0f, hit.distance - wallClearance);
            return c + dir * reach;
        }

        bool IsClearPhasePoint(Vector3 operative, Vector3 p, bool meshHere, bool floorHere)
        {
            Vector3 dir = FlatMotion.Flatten(p - operative);
            float len = dir.magnitude;
            if (len > 0.001f && NearestWall(operative + Vector3.up * wallCheckHeight, dir / len, len + bodyRadius, out _))
                return false; // behind a wall from the operative
            Vector3 centre = new Vector3(p.x, operative.y + wallCheckHeight, p.z);
            int n = Physics.OverlapSphereNonAlloc(centre, bodyRadius + 0.1f, _overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider col = _overlap[i];
                _overlap[i] = null;
                if (col == null || col.transform.IsChildOf(transform) || col.transform.IsChildOf(followTarget)) continue;
                if (col.GetComponentInParent<Health>() != null) continue;
                return false; // would spawn inside scenery
            }
            if (meshHere && !UnityEngine.AI.NavMesh.SamplePosition(new Vector3(p.x, operative.y, p.z), out _, 0.6f, UnityEngine.AI.NavMesh.AllAreas))
                return false;
            if (floorHere && !Physics.Raycast(new Vector3(p.x, operative.y + 1f, p.z), Vector3.down, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false; // over a void
            return true;
        }

        /// <summary>Crisp cyan phase cue: a collapsing ring where it left, an expanding ring + brief light flash where it lands.</summary>
        void PhaseCue(Vector3 from, Vector3 to)
        {
            Material mat = phaseRingMaterial;
            if (mat == null)
            {
                var line = GetComponentInChildren<LineRenderer>(true);
                if (line != null) mat = line.sharedMaterial;
            }
            Vector3 ground = new Vector3(0f, followTarget.position.y - from.y, 0f);
            ExpandingRing.Spawn(from + ground, 1.1f, 0.22f, phaseColor, 0.16f, mat);
            ExpandingRing.Spawn(to + ground, 1.6f, 0.3f, phaseColor, 0.22f, mat);
            ExpandingRing.Spawn(to + ground, 0.9f, 0.18f, Color.white, 0.1f, mat);
            var flash = new GameObject("FX_PartnerPhaseFlash");
            flash.transform.position = to + Vector3.up * 1f;
            var light = flash.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = phaseColor;
            light.range = 4f;
            light.intensity = 6f;
            light.shadows = LightShadows.None;
            flash.AddComponent<PhaseFlashFade>();
            Destroy(flash, 0.3f);
        }

        /// <summary>Fades the phase flash light out over its short life.</summary>
        sealed class PhaseFlashFade : MonoBehaviour
        {
            Light _light;
            float _start, _peak;
            void Awake() { _light = GetComponent<Light>(); _start = Time.time; _peak = _light != null ? _light.intensity : 0f; }
            void Update() { if (_light != null) _light.intensity = _peak * Mathf.Clamp01(1f - (Time.time - _start) / 0.25f); }
        }

        bool IsPartnerActive()
        {
            if (_attack == null) return true; // bare follower (fixtures): always orbit
            return _attack.isActiveAndEnabled && !_attack.IsOffline;
        }

        void UpdateShift(float dt)
        {
            bool active = _shiftTarget != null && _shiftTarget.gameObject.activeInHierarchy && Time.time < _shiftUntil;
            if (active)
            {
                Vector3 dir = FlatMotion.Flatten(_shiftTarget.position - followTarget.position);
                if (dir.sqrMagnitude > 0.0001f) _shiftDirection = dir.normalized;
            }
            else _shiftTarget = null;
            _shiftWeight = Mathf.SmoothDamp(_shiftWeight, active ? 1f : 0f, ref _shiftWeightVelocity, targetShiftBlendTime, Mathf.Infinity, dt);
            if (!active && _shiftWeight < 0.001f) _shiftWeight = 0f;
        }

        /// <summary>
        /// Moves from <paramref name="from"/> toward <paramref name="to"/>, stopping short of solid scenery and
        /// sliding along it (the blocked component of the step is removed), so the partner never crosses walls.
        /// </summary>
        Vector3 SlideAlongWalls(Vector3 from, Vector3 to)
        {
            Vector3 step = FlatMotion.Flatten(to - from);
            Vector3 position = from;
            for (int pass = 0; pass < 2; pass++)
            {
                float length = step.magnitude;
                if (length < 0.00001f) break;
                Vector3 dir = step / length;
                Vector3 origin = position + Vector3.up * wallCheckHeight;
                if (!NearestWall(origin, dir, length + bodyRadius, out RaycastHit hit))
                {
                    position += step;
                    return new Vector3(position.x, to.y, position.z);
                }
                WallSlides++;
                float allowed = Mathf.Max(0f, hit.distance - bodyRadius);
                position += dir * allowed;
                Vector3 normal = FlatMotion.Flatten(hit.normal);
                if (normal.sqrMagnitude < 0.0001f) break;
                normal.Normalize();
                Vector3 remaining = step - dir * allowed;
                step = remaining - normal * Vector3.Dot(remaining, normal); // slide along the wall
            }
            return new Vector3(position.x, to.y, position.z);
        }

        void UpdateRotation(Vector3 moved, float dt)
        {
            Vector3 facing;
            if (LookTarget != null)
                facing = LookTarget.position - transform.position;
            else if (moved.sqrMagnitude > 0.000001f)
                facing = moved;
            else
                facing = followTarget.forward;

            facing = FlatMotion.Flatten(facing);
            if (facing.sqrMagnitude > 0.0001f)
                _yaw = Quaternion.RotateTowards(_yaw, Quaternion.LookRotation(facing, Vector3.up), turnSpeed * dt);

            // Lean into the direction of travel (orbital velocity), smoothly.
            float speed = _velocity.magnitude;
            if (speed > 0.05f) _leanAxis = Vector3.Cross(Vector3.up, _velocity / speed);
            float leanGoal = orbitEnabled ? maxLeanAngle * Mathf.Clamp01(speed / leanFullSpeed) : 0f;
            _lean = Mathf.SmoothDamp(_lean, leanGoal, ref _leanVelocity, leanSmoothTime, Mathf.Infinity, dt);
            transform.rotation = Quaternion.AngleAxis(_lean, _leanAxis) * _yaw;
        }

        void OnDrawGizmosSelected()
        {
            if (followTarget == null)
                return;
            Gizmos.color = Color.cyan;
            if (orbitEnabled)
            {
                const int segments = 32;
                Vector3 c = followTarget.position;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = i / (float)segments * Mathf.PI * 2f, a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                    Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * orbitRadius,
                                    c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * orbitRadius);
                }
            }
            else
                Gizmos.DrawWireSphere(followTarget.position + followOffset, arriveDistance);
        }
    }
}
