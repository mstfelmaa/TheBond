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

        Health _health;
        float _nextAttackTime;
        float _fireAt = -1f;
        float _baseLightIntensity;
        readonly RaycastHit[] _los = new RaycastHit[16];

        public bool IsTelegraphing => _fireAt >= 0f;
        public int ShotsFired { get; private set; }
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

        void OnDisable() => CancelTelegraph(); // death or pause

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
            if (IsTelegraphing)
            {
                float t = 1f - Mathf.Clamp01((_fireAt - Time.time) / telegraphTime);
                ShowTelegraph(aimPoint, t);
                if (Time.time >= _fireAt)
                    Fire(aimPoint);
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
                aimLaser.widthMultiplier = Mathf.Lerp(0.02f, 0.07f, t);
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

        void Fire(Vector3 aimPoint)
        {
            CancelTelegraph();
            _nextAttackTime = Time.time + attackInterval;
            if (projectilePrefab == null) return;
            Vector3 dir = aimPoint - muzzle.position;
            dir.y = 0f;
            EnemyProjectile shot = Instantiate(projectilePrefab, muzzle.position, Quaternion.identity);
            shot.Launch(dir, _health);
            LastProjectile = shot;
            ShotsFired++;
            if (combatAudio != null) combatAudio.Play(CombatSfx.MetalHit);
        }
    }
}
