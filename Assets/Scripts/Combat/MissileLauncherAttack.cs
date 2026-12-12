using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Reusable enemy attack: when the target is in range it paints a red lock-on telegraph (a laser from
    /// each pod plus a lock ring under the target) for <see cref="TelegraphTime"/>, then fires a salvo of
    /// <see cref="HomingMissileProjectile"/>s from left/right pod offsets. The missiles leave angled
    /// outward and curve in, so a dash or a sharp sidestep shakes them off and the player can shoot them down.
    /// Target: an explicit Transform, or the EnemyPursuer's target when one is on the same object.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class MissileLauncherAttack : MonoBehaviour
    {
        [SerializeField] HomingMissileProjectile missilePrefab;
        [Tooltip("Who to shoot at. Empty = the EnemyPursuer's target (if any).")]
        [SerializeField] Transform target;
        [Tooltip("Optional pod transforms. Empty = podOffset mirrored left/right in local space.")]
        [SerializeField] Transform leftPod;
        [SerializeField] Transform rightPod;
        [Tooltip("Local offset of the right pod; the left pod mirrors X.")]
        [SerializeField] Vector3 podOffset = new Vector3(0.75f, 1.5f, 0.2f);
        [SerializeField, Min(0f)] float range = 13f;
        [SerializeField, Min(0.05f)] float telegraphTime = 0.55f;
        [SerializeField, Min(0.1f)] float attackInterval = 3.4f;
        [Tooltip("Delay before the first salvo after spawning.")]
        [SerializeField, Min(0f)] float firstAttackDelay = 1.2f;
        [Tooltip("Missiles per salvo; alternated left/right pod.")]
        [SerializeField, Min(1)] int missilesPerSalvo = 2;
        [Tooltip("Spacing between missiles of one salvo (0 = all at once).")]
        [SerializeField, Min(0f)] float salvoSpacing = 0.08f;
        [Tooltip("Missiles leave this many degrees outward from the aim line, then curve in.")]
        [SerializeField, Range(0f, 90f)] float launchSplayAngle = 35f;
        [Tooltip("Missile damage override; 0 = the prefab's own damage.")]
        [SerializeField, Min(0f)] float missileDamage = 0f;

        [Header("Telegraph")]
        [SerializeField] Material telegraphMaterial;
        [SerializeField] Color telegraphColor = new Color(1f, 0.18f, 0.08f, 0.9f);
        [SerializeField, Min(0f)] float lockRingRadius = 0.9f;
        [Tooltip("Aim height on the target for the lock lasers (chest).")]
        [SerializeField] float targetAimHeight = 1f;
        [Tooltip("Light that charges during the telegraph (optional).")]
        [SerializeField] Light chargeLight;
        [SerializeField, Min(0f)] float chargeLightBoost = 4f;

        [Header("Audio")]
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] CombatSfx launchSound = CombatSfx.MissileLaunch;

        Health _health;
        TheBond.Enemies.EnemyPursuer _pursuer;
        float _nextAttackTime;
        float _fireAt = -1f;
        int _salvoLeft;
        float _nextSalvoShot;
        int _salvoIndex;
        float _baseLightIntensity;
        LineRenderer _leftLaser, _rightLaser;
        TelegraphMarker _lockRing;
        readonly List<HomingMissileProjectile> _lastSalvo = new List<HomingMissileProjectile>();

        public float TelegraphTime => telegraphTime;
        public bool IsTelegraphing => _fireAt >= 0f;
        public bool IsFiringSalvo => _salvoLeft > 0;
        public int SalvosFired { get; private set; }
        public int MissilesFired { get; private set; }
        public int MissilesPerSalvo => missilesPerSalvo;
        /// <summary>Missiles of the most recent salvo (destroyed ones read as null).</summary>
        public IReadOnlyList<HomingMissileProjectile> LastSalvo => _lastSalvo;
        public event System.Action<HomingMissileProjectile> MissileLaunched;

        public Transform Target
        {
            get
            {
                if (target != null) return target;
                if (_pursuer != null) return _pursuer.Target;
                return null;
            }
        }

        public void SetTarget(Transform newTarget) => target = newTarget;
        public void SetMissilePrefab(HomingMissileProjectile prefab) => missilePrefab = prefab;

        public Vector3 LeftPodPosition => leftPod != null ? leftPod.position : transform.TransformPoint(new Vector3(-podOffset.x, podOffset.y, podOffset.z));
        public Vector3 RightPodPosition => rightPod != null ? rightPod.position : transform.TransformPoint(podOffset);

        void Awake()
        {
            _health = GetComponent<Health>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            _pursuer = GetComponent<TheBond.Enemies.EnemyPursuer>();
            if (chargeLight != null) _baseLightIntensity = chargeLight.intensity;
            _leftLaser = MakeLaser("LockLaser_L");
            _rightLaser = MakeLaser("LockLaser_R");
            _nextAttackTime = Time.time + firstAttackDelay;
        }

        LineRenderer MakeLaser(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = telegraphMaterial;
            l.useWorldSpace = true;
            l.positionCount = 2;
            l.numCapVertices = 2;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.enabled = false;
            return l;
        }

        void OnDisable()
        {
            CancelTelegraph();
            _salvoLeft = 0;
        }

        /// <summary>Starts the lock-on telegraph now if a target exists (ignores interval and range).</summary>
        public bool BeginTelegraph()
        {
            if (Target == null || _health.IsDead || IsTelegraphing || IsFiringSalvo) return false;
            StartTelegraph(Target);
            return true;
        }

        void Update()
        {
            Transform t = Target;
            if (_health.IsDead || t == null || !t.gameObject.activeInHierarchy)
            {
                CancelTelegraph();
                _salvoLeft = 0;
                return;
            }

            if (_salvoLeft > 0)
            {
                if (Time.time >= _nextSalvoShot) FireNext(t);
                return;
            }

            if (IsTelegraphing)
            {
                float p = 1f - Mathf.Clamp01((_fireAt - Time.time) / telegraphTime);
                ShowTelegraph(t, p);
                if (Time.time >= _fireAt) StartSalvo(t);
                return;
            }

            if (Time.time < _nextAttackTime) return;
            if (FlatMotion.FlatDistance(transform.position, t.position) > range) return;
            StartTelegraph(t);
        }

        void StartTelegraph(Transform t)
        {
            _fireAt = Time.time + telegraphTime;
            if (_lockRing != null) Destroy(_lockRing.gameObject);
            _lockRing = TelegraphMarker.Circle(t.position, lockRingRadius, telegraphTime, telegraphColor, telegraphMaterial);
            ShowTelegraph(t, 0f);
        }

        void ShowTelegraph(Transform t, float p)
        {
            Vector3 aim = t.position + Vector3.up * targetAimHeight;
            Color c = Color.Lerp(new Color(1f, 0.55f, 0.12f, telegraphColor.a), telegraphColor, p);
            float width = Mathf.Lerp(0.025f, 0.09f, p * p);
            DrawLaser(_leftLaser, LeftPodPosition, aim, c, width);
            DrawLaser(_rightLaser, RightPodPosition, aim, c, width);
            if (_lockRing != null) _lockRing.transform.position = new Vector3(t.position.x, t.position.y + 0.06f, t.position.z);
            if (chargeLight != null) chargeLight.intensity = _baseLightIntensity * Mathf.Lerp(1f, chargeLightBoost, p);
        }

        static void DrawLaser(LineRenderer l, Vector3 from, Vector3 to, Color c, float width)
        {
            if (l == null) return;
            l.enabled = true;
            l.SetPosition(0, from);
            l.SetPosition(1, to);
            l.startColor = c;
            l.endColor = new Color(c.r, c.g, c.b, c.a * 0.5f);
            l.widthMultiplier = width;
        }

        void CancelTelegraph()
        {
            _fireAt = -1f;
            if (_leftLaser != null) _leftLaser.enabled = false;
            if (_rightLaser != null) _rightLaser.enabled = false;
            if (_lockRing != null) { Destroy(_lockRing.gameObject); _lockRing = null; }
            if (chargeLight != null) chargeLight.intensity = _baseLightIntensity;
        }

        void StartSalvo(Transform t)
        {
            CancelTelegraph();
            SalvosFired++;
            _lastSalvo.Clear();
            _salvoLeft = missilesPerSalvo;
            _salvoIndex = 0;
            if (combatAudio != null) combatAudio.Play(launchSound);
            FireNext(t);
            while (_salvoLeft > 0 && salvoSpacing <= 0f) FireNext(t);
        }

        void FireNext(Transform t)
        {
            bool right = _salvoIndex % 2 == 1;
            Vector3 pod = right ? RightPodPosition : LeftPodPosition;
            _salvoIndex++;
            _salvoLeft--;
            _nextSalvoShot = Time.time + salvoSpacing;
            if (_salvoLeft == 0) _nextAttackTime = Time.time + attackInterval;

            Vector3 aim = FlatMotion.Flatten(t.position - pod);
            if (aim.sqrMagnitude < 0.0001f) aim = FlatMotion.Flatten(transform.forward);
            aim.Normalize();
            Vector3 dir = Quaternion.Euler(0f, right ? launchSplayAngle : -launchSplayAngle, 0f) * aim;
            MissilesFired++;
            if (missilePrefab == null) return;
            HomingMissileProjectile missile = Instantiate(missilePrefab, pod, Quaternion.LookRotation(dir, Vector3.up));
            missile.Launch(dir, t, _health, missileDamage);
            _lastSalvo.Add(missile);
            MissileLaunched?.Invoke(missile);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.1f);
            Gizmos.DrawWireSphere(transform.position, range);
            Gizmos.DrawWireSphere(LeftPodPosition, 0.12f);
            Gizmos.DrawWireSphere(RightPodPosition, 0.12f);
        }
    }
}
