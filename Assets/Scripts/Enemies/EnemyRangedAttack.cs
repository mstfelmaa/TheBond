using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Ranged attack for a standoff unit: when the target is within range and in clear line of
    /// sight, it telegraphs (amber aim laser + charge glow) for a short moment, then fires one
    /// <see cref="EnemyProjectile"/> straight at where the target was when the telegraph ended.
    /// The shot does not lead the target, so moving or dashing sideways dodges it, and cover blocks it.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class EnemyRangedAttack : MonoBehaviour
    {
        [SerializeField] EnemyPursuer pursuer;
        [SerializeField] EnemyProjectile projectilePrefab;
        [Tooltip("Where shots leave the body; also the laser origin.")]
        [SerializeField] Transform muzzle;
        [SerializeField] LineRenderer aimLaser;
        [Tooltip("Light that charges up during the telegraph (the amber GlowLight).")]
        [SerializeField] Light chargeLight;
        [SerializeField, Min(0f)] float chargeLightBoost = 4f;
        [SerializeField, Min(0f)] float range = 11f;
        [SerializeField, Min(0.05f)] float telegraphTime = 0.4f;
        [SerializeField, Min(0.1f)] float attackInterval = 2.2f;
        [Tooltip("Aim height on the target (chest).")]
        [SerializeField] float targetAimHeight = 1f;
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] CombatSfx fireSound = CombatSfx.RangedCrack;

        [Header("Volley pattern")]
        [Tooltip("Shots per volley, fired one after another at the point locked when the telegraph ended.")]
        [SerializeField, Min(1)] int burstCount = 1;
        [SerializeField, Min(0.01f)] float burstSpacing = 0.12f;
        [Tooltip("Projectiles per shot, fanned evenly across spreadAngle (3 = shotgun).")]
        [SerializeField, Min(1)] int spreadCount = 1;
        [SerializeField, Range(0f, 120f)] float spreadAngle = 0f;
        [Tooltip("Damage per projectile; 0 = the projectile prefab's own damage.")]
        [SerializeField, Min(0f)] float projectileDamage = 0f;

        [Header("Alternate pattern (bosses)")]
        [Tooltip("If on, every other volley uses the alternate burst/spread below.")]
        [SerializeField] bool alternatePatterns = false;
        [SerializeField, Min(1)] int altBurstCount = 4;
        [SerializeField, Min(1)] int altSpreadCount = 1;
        [SerializeField, Range(0f, 120f)] float altSpreadAngle = 0f;

        Health _health;
        float _nextAttackTime;
        float _fireAt = -1f;
        float _baseLightIntensity;
        readonly RaycastHit[] _los = new RaycastHit[16];

        int _burstLeft;
        float _nextBurstShot;
        Vector3 _lockedAim;
        bool _altNext;
        bool _currentAlt;

        public bool IsTelegraphing => _fireAt >= 0f;
        /// <summary>True from the end of the telegraph until the last shot of the volley.</summary>
        public bool IsFiringVolley => _burstLeft > 0;
        /// <summary>Number of shots (each may hold several spread projectiles).</summary>
        public int ShotsFired { get; private set; }
        public int ProjectilesFired { get; private set; }
        public int VolleysFired { get; private set; }
        /// <summary>True if the last started volley used the alternate pattern.</summary>
        public bool LastVolleyWasAlternate => _currentAlt;
        public float TelegraphTime => telegraphTime;
        public EnemyProjectile LastProjectile { get; private set; }

        void Awake()
        {
            _health = GetComponent<Health>();
            if (pursuer == null) pursuer = GetComponent<EnemyPursuer>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (muzzle == null) muzzle = transform;
            if (aimLaser != null) aimLaser.enabled = false;
            if (chargeLight != null) _baseLightIntensity = chargeLight.intensity;
            _nextAttackTime = Time.time + attackInterval * 0.5f;
        }

        void OnDisable()
        {
            CancelTelegraph(); // death or pause
            _burstLeft = 0;
        }

        Transform Target => pursuer != null ? pursuer.Target : null;

        void Update()
        {
            Transform target = Target;
            if (_health.IsDead || target == null || !target.gameObject.activeInHierarchy)
            {
                CancelTelegraph();
                return;
            }

            Vector3 aimPoint = target.position + Vector3.up * targetAimHeight;
            if (_burstLeft > 0)
            {
                if (Time.time >= _nextBurstShot)
                {
                    FireShot(_lockedAim);
                    _burstLeft--;
                    _nextBurstShot = Time.time + burstSpacing;
                    if (_burstLeft == 0) _nextAttackTime = Time.time + attackInterval;
                }
                return;
            }
            if (IsTelegraphing)
            {
                float t = 1f - Mathf.Clamp01((_fireAt - Time.time) / telegraphTime);
                ShowTelegraph(aimPoint, t);
                if (Time.time >= _fireAt)
                    StartVolley(aimPoint);
                return;
            }

            if (Time.time < _nextAttackTime) return;
            if (FlatMotion.FlatDistance(transform.position, target.position) > range) return;
            if (!HasLineOfSight(aimPoint, target)) return;

            _fireAt = Time.time + telegraphTime;
            ShowTelegraph(aimPoint, 0f);
        }

        bool HasLineOfSight(Vector3 aimPoint, Transform target)
        {
            Vector3 from = muzzle.position;
            Vector3 to = aimPoint - from;
            float dist = to.magnitude;
            if (dist < 0.01f) return true;
            int n = Physics.RaycastNonAlloc(from, to / dist, _los, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = _los[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || c.transform.IsChildOf(target)) continue;
                if (c.GetComponentInParent<Health>() != null) continue; // actors don't block the decision
                return false;
            }
            return true;
        }

        void ShowTelegraph(Vector3 aimPoint, float t)
        {
            if (aimLaser != null)
            {
                aimLaser.enabled = true;
                aimLaser.positionCount = 2;
                aimLaser.SetPosition(0, muzzle.position);
                aimLaser.SetPosition(1, aimPoint);
                aimLaser.widthMultiplier = Mathf.Lerp(0.03f, 0.1f, t * t);
                // Amber at first, hot red just before the shot.
                Color c = Color.Lerp(new Color(1f, 0.6f, 0.15f), new Color(1f, 0.12f, 0.05f), t);
                aimLaser.startColor = c;
                aimLaser.endColor = new Color(c.r, c.g, c.b, 0.6f);
            }
            if (chargeLight != null)
                chargeLight.intensity = _baseLightIntensity * Mathf.Lerp(1f, chargeLightBoost, t);
        }

        void CancelTelegraph()
        {
            _fireAt = -1f;
            if (aimLaser != null) aimLaser.enabled = false;
            if (chargeLight != null) chargeLight.intensity = _baseLightIntensity;
        }

        void StartVolley(Vector3 aimPoint)
        {
            CancelTelegraph();
            _lockedAim = aimPoint; // no tracking during the volley: sidestep or dash to dodge
            _currentAlt = alternatePatterns && _altNext;
            _altNext = !_altNext;
            _burstLeft = _currentAlt ? altBurstCount : burstCount;
            _nextBurstShot = Time.time;
            VolleysFired++;
            FireShot(_lockedAim);
            _burstLeft--;
            _nextBurstShot = Time.time + burstSpacing;
            if (_burstLeft == 0) _nextAttackTime = Time.time + attackInterval;
        }

        void FireShot(Vector3 aimPoint)
        {
            ShotsFired++;
            if (combatAudio != null) combatAudio.Play(fireSound);
            if (projectilePrefab == null) return;
            Vector3 dir = aimPoint - muzzle.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
            int count = _currentAlt ? altSpreadCount : spreadCount;
            float angle = _currentAlt ? altSpreadAngle : spreadAngle;
            for (int i = 0; i < count; i++)
            {
                float a = count == 1 ? 0f : Mathf.Lerp(-angle * 0.5f, angle * 0.5f, i / (float)(count - 1));
                Vector3 d = Quaternion.Euler(0f, a, 0f) * dir;
                EnemyProjectile shot = Instantiate(projectilePrefab, muzzle.position, Quaternion.identity);
                shot.Launch(d, _health, projectileDamage);
                LastProjectile = shot;
                ProjectilesFired++;
            }
        }
    }
}
