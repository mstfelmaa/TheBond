using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Procedural four-legged mechanical gait for the quad missile mech (CHR_QuadMissileMech).
    /// Diagonal pairs (FL+BR, FR+BL) alternate: each hip swings forward/back about its vertical axis and lifts the
    /// foot while it swings forward, the knee (Leg_XX_Lower) tucks with it. The gait phase advances ONLY by real
    /// horizontal travel of the enemy root (distance / stride), so standing still means no stepping and the feet
    /// never slide. The chassis bobs on each footfall and rolls/tilts with the stride. When the
    /// <see cref="MissileLauncherAttack"/> fires, the pod that launched kicks back and pitches up, then settles.
    /// Every reference is optional and found by name under this object when left empty.
    /// </summary>
    public class QuadMechLegMotion : MonoBehaviour
    {
        [Header("Rig (auto-found by name when empty)")]
        [SerializeField] Transform chassis;
        [SerializeField] Transform legFL;
        [SerializeField] Transform legFR;
        [SerializeField] Transform legBL;
        [SerializeField] Transform legBR;
        [SerializeField] Transform podL;
        [SerializeField] Transform podR;
        [Tooltip("Transform whose horizontal travel drives the gait. Empty = the Health root above this object.")]
        [SerializeField] Transform motionRoot;
        [Tooltip("Launcher whose shots kick the pods. Empty = the one on the motion root.")]
        [SerializeField] MissileLauncherAttack launcher;

        [Header("Gait")]
        [Tooltip("Metres of travel for one full gait cycle (both diagonal pairs step once).")]
        [SerializeField, Min(0.1f)] float strideLength = 1.5f;
        [SerializeField, Min(0f)] float hipSwingDegrees = 22f;
        [SerializeField, Min(0f)] float hipLiftDegrees = 16f;
        [SerializeField, Min(0f)] float kneeLiftDegrees = 22f;
        [Tooltip("Speed (m/s) at which the gait reaches full amplitude.")]
        [SerializeField, Min(0.1f)] float fullSpeed = 2.1f;
        [Tooltip("Below this real speed (m/s) the mech counts as standing.")]
        [SerializeField, Min(0f)] float idleThreshold = 0.15f;
        [SerializeField, Min(0.01f)] float strengthSmoothing = 0.12f;

        [Header("Chassis")]
        [SerializeField, Min(0f)] float chassisBob = 0.06f;
        [SerializeField, Min(0f)] float chassisRollDegrees = 2.5f;
        [SerializeField, Min(0f)] float chassisLeanDegrees = 4f;

        [Header("Pod recoil")]
        [SerializeField, Min(0f)] float recoilDistance = 0.14f;
        [SerializeField, Min(0f)] float recoilPitchDegrees = 12f;
        [SerializeField, Min(0.02f)] float recoilDuration = 0.22f;

        Transform[] _legs;
        Transform[] _lowers;
        Quaternion[] _legRest, _lowerRest;
        Vector3[] _liftAxis;
        Vector3 _chassisRestPos;
        Quaternion _chassisRestRot;
        Vector3 _podLRest, _podRRest;
        Quaternion _podLRestRot, _podRRestRot;
        float _kickL = -1f, _kickR = -1f;
        Vector3 _lastPos;
        bool _hasLast;
        float _phase;
        float _strength;
        Health _health;

        // FL, FR, BL, BR: diagonal pairs FL+BR (0) and FR+BL (pi).
        static readonly float[] PhaseOffset = { 0f, Mathf.PI, Mathf.PI, 0f };

        public float Speed { get; private set; }
        public bool IsMoving => Speed > 0f;
        public float Strength => _strength;
        public float Phase => _phase;
        public float TravelDistance { get; private set; }
        public int Footfalls { get; private set; }
        public int PodKicks { get; private set; }
        public float StrideLength => strideLength;
        /// <summary>Current forward/back hip swing in degrees per leg (FL, FR, BL, BR); positive = forward.</summary>
        public float[] HipSwing { get; } = new float[4];
        /// <summary>Current foot lift 0..1 per leg (FL, FR, BL, BR).</summary>
        public float[] FootLift { get; } = new float[4];
        /// <summary>0 = pod at rest, 1 = full recoil (this frame).</summary>
        public float PodKickL01 { get; private set; }
        public float PodKickR01 { get; private set; }
        public Transform PodL => podL;
        public Transform PodR => podR;
        public Transform Chassis => chassis;

        void Awake()
        {
            if (chassis == null) chassis = FindDeep(transform, "Chassis");
            if (legFL == null) legFL = FindDeep(transform, "Leg_FL");
            if (legFR == null) legFR = FindDeep(transform, "Leg_FR");
            if (legBL == null) legBL = FindDeep(transform, "Leg_BL");
            if (legBR == null) legBR = FindDeep(transform, "Leg_BR");
            if (podL == null) podL = FindDeep(transform, "Pod_L");
            if (podR == null) podR = FindDeep(transform, "Pod_R");
            _health = GetComponentInParent<Health>();
            if (motionRoot == null) motionRoot = _health != null ? _health.transform : transform;
            if (launcher == null) launcher = motionRoot.GetComponentInChildren<MissileLauncherAttack>();

            _legs = new[] { legFL, legFR, legBL, legBR };
            _lowers = new Transform[4];
            _legRest = new Quaternion[4];
            _lowerRest = new Quaternion[4];
            _liftAxis = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                Transform leg = _legs[i];
                if (leg == null) continue;
                _legRest[i] = leg.localRotation;
                _lowers[i] = leg.Find(leg.name + "_Lower");
                if (_lowers[i] != null) _lowerRest[i] = _lowers[i].localRotation;
                // Outward direction of the leg on the ground plane; lifting rotates the foot up about up x outward.
                Vector3 outward = _lowers[i] != null ? _lowers[i].localPosition : leg.localPosition;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.0001f) outward = leg.localPosition.x < 0f ? Vector3.left : Vector3.right;
                _liftAxis[i] = Vector3.Cross(Vector3.up, outward.normalized).normalized;
            }
            if (chassis != null) { _chassisRestPos = chassis.localPosition; _chassisRestRot = chassis.localRotation; }
            if (podL != null) { _podLRest = podL.localPosition; _podLRestRot = podL.localRotation; }
            if (podR != null) { _podRRest = podR.localPosition; _podRRestRot = podR.localRotation; }
        }

        void OnEnable()
        {
            _hasLast = false;
            if (launcher != null) launcher.MissileLaunched += OnMissileLaunched;
        }

        void OnDisable()
        {
            if (launcher != null) launcher.MissileLaunched -= OnMissileLaunched;
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform t = FindDeep(c, name);
                if (t != null) return t;
            }
            return null;
        }

        void OnMissileLaunched(HomingMissileProjectile missile)
        {
            if (missile == null) { KickPod(true); return; }
            Vector3 p = missile.transform.position;
            float dl = podL != null ? (podL.position - p).sqrMagnitude : float.MaxValue;
            float dr = podR != null ? (podR.position - p).sqrMagnitude : float.MaxValue;
            KickPod(dl <= dr);
        }

        /// <summary>Kicks one pod back (also called by the launcher event).</summary>
        public void KickPod(bool left)
        {
            if (left) _kickL = Time.time; else _kickR = Time.time;
            PodKicks++;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 pos = motionRoot.position;
            float dist = 0f;
            if (_hasLast)
            {
                Vector3 d = pos - _lastPos; d.y = 0f;
                dist = d.magnitude;
                if (dist > 20f * dt + 0.5f) dist = 0f; // teleport / respawn: no steps
            }
            _lastPos = pos;
            _hasLast = true;

            bool dead = _health != null && _health.IsDead;
            float rawSpeed = dead ? 0f : dist / dt;
            Speed = rawSpeed <= idleThreshold ? 0f : rawSpeed;
            if (Speed <= 0f) dist = 0f;

            float targetStrength = Mathf.Clamp01(Speed / fullSpeed);
            _strength = Mathf.Lerp(_strength, targetStrength, 1f - Mathf.Exp(-dt / strengthSmoothing));
            if (targetStrength <= 0f && _strength < 0.01f) _strength = 0f;

            // The gait advances only with real travel.
            float before = _phase;
            _phase += dist / strideLength * Mathf.PI * 2f;
            TravelDistance += dist;
            Footfalls += Mathf.FloorToInt(_phase / Mathf.PI) - Mathf.FloorToInt(before / Mathf.PI);
            if (_phase > 1000f * Mathf.PI) _phase -= 1000f * Mathf.PI;

            ApplyLegs();
            ApplyChassis();
            ApplyPods();
        }

        void ApplyLegs()
        {
            for (int i = 0; i < 4; i++)
            {
                Transform leg = _legs[i];
                if (leg == null) continue;
                float p = _phase + PhaseOffset[i];
                // sin: forward/back position of the foot; the foot lifts while it swings forward (cos > 0).
                float swing = Mathf.Sin(p) * hipSwingDegrees * _strength;
                float lift = Mathf.Max(0f, Mathf.Cos(p)) * _strength;
                HipSwing[i] = swing;
                FootLift[i] = lift;
                // Positive swing = foot forward = yaw that moves the outward foot toward +Z.
                float yawSign = leg.localPosition.x < 0f ? 1f : -1f;
                Quaternion yaw = Quaternion.AngleAxis(swing * yawSign, Vector3.up);
                Quaternion raise = Quaternion.AngleAxis(-hipLiftDegrees * lift, _liftAxis[i]);
                leg.localRotation = yaw * raise * _legRest[i];
                if (_lowers[i] != null)
                    _lowers[i].localRotation = Quaternion.AngleAxis(-kneeLiftDegrees * lift, _liftAxis[i]) * _lowerRest[i];
            }
        }

        void ApplyChassis()
        {
            if (chassis == null) return;
            // Two footfalls per cycle: lowest right as a pair plants (phase = pi/2 + k*pi).
            float bob = -chassisBob * _strength * (0.5f - 0.5f * Mathf.Cos(2f * _phase + Mathf.PI));
            float roll = Mathf.Sin(_phase) * chassisRollDegrees * _strength;
            float pitch = chassisLeanDegrees * _strength;
            chassis.localPosition = _chassisRestPos + Vector3.up * bob;
            chassis.localRotation = Quaternion.Euler(pitch, 0f, roll) * _chassisRestRot;
        }

        void ApplyPods()
        {
            PodKickL01 = Kick(_kickL);
            PodKickR01 = Kick(_kickR);
            if (podL != null) Pose(podL, _podLRest, _podLRestRot, PodKickL01);
            if (podR != null) Pose(podR, _podRRest, _podRRestRot, PodKickR01);
        }

        float Kick(float at)
        {
            if (at < 0f) return 0f;
            float t = (Time.time - at) / recoilDuration;
            if (t >= 1f) return 0f;
            // Snap back fast, settle smoothly.
            return t < 0.15f ? Mathf.Lerp(0.6f, 1f, t / 0.15f) : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.15f) / 0.85f);
        }

        void Pose(Transform pod, Vector3 restPos, Quaternion restRot, float k)
        {
            pod.localPosition = restPos - Vector3.forward * recoilDistance * k;
            pod.localRotation = Quaternion.AngleAxis(-recoilPitchDegrees * k, Vector3.right) * restRot;
        }
    }
}
