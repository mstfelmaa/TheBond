using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Shared plumbing for the multi-phase boss scripts: the target (EnemyPursuer's target, else the player),
    /// projectile helpers, area damage, telegraphs and phase lookup. Boss scripts are Update-driven state
    /// machines (no coroutines), so <see cref="BossStagger"/> pausing the component freezes them cleanly;
    /// <see cref="OnPaused"/> lets a script clean up a move that was interrupted.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public abstract class BossBehaviour : MonoBehaviour
    {
        [Header("Common")]
        [SerializeField] protected EnemyPursuer pursuer;
        [SerializeField] protected EnemyProjectile projectilePrefab;
        [SerializeField] protected Material telegraphMaterial;
        [SerializeField] protected CombatAudio combatAudio;
        [Tooltip("Height projectiles are fired from.")]
        [SerializeField] protected float muzzleHeight = 1.3f;
        [Tooltip("Height aimed at on the target.")]
        [SerializeField] protected float targetAimHeight = 1f;
        [Tooltip("Damage of this boss's bolts when an attack does not set its own (0 = projectile prefab default).")]
        [SerializeField, Min(0f)] protected float boltDamage = 16f;
        public float BoltDamage => boltDamage;

        protected Health health;
        protected BossStagger stagger;
        static Transform s_player, s_partner;
        static float s_nextPlayerSearch, s_nextPartnerSearch;
        readonly Collider[] _hits = new Collider[32];

        /// <summary>Name of the current state (for tests and debugging).</summary>
        public abstract string State { get; }
        public int Phase => stagger != null ? stagger.CurrentPhase : 1;
        public int ProjectilesFired { get; protected set; }

        /// <summary>The boss's current target (see <see cref="Target"/>), for helpers such as <see cref="BossEvade"/>.</summary>
        public Transform CurrentTarget => Target;

        /// <summary>
        /// True while the boss is between moves, so <see cref="BossEvade"/> may interrupt it with an evasive dash.
        /// Scripts return false during telegraphs, dashes and other committed moves.
        /// </summary>
        public virtual bool CanEvade => true;

        /// <summary>True during a scripted airborne move (leap) that may pass over a gap: off-map ground checks wait.</summary>
        public virtual bool IsAirborne => false;

        protected virtual void Awake()
        {
            health = GetComponent<Health>();
            stagger = GetComponent<BossStagger>();
            if (pursuer == null) pursuer = GetComponent<EnemyPursuer>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
        }

        protected virtual void OnDisable() => OnPaused();

        /// <summary>Called when the script is disabled (stagger, death): cancel any half-finished move.</summary>
        protected virtual void OnPaused() { }

        protected bool Dead => health == null || health.IsDead;

        /// <summary>
        /// The pursuer's target, else the default opponent for this boss's domain: the player for Physical
        /// bosses, the partner for Digital ones (found by component, cached, failed searches throttled).
        /// </summary>
        protected Transform Target
        {
            get
            {
                if (pursuer != null && pursuer.Target != null && pursuer.Target.gameObject.activeInHierarchy) return pursuer.Target;
                bool digital = health != null && health.Domain == DamageDomain.Digital;
                ref Transform cached = ref digital ? ref s_partner : ref s_player;
                ref float next = ref digital ? ref s_nextPartnerSearch : ref s_nextPlayerSearch;
                if (cached == null && Time.unscaledTime >= next)
                {
                    Component found = digital
                        ? FindAnyObjectByType<TheBond.Partner.PartnerFollower>()
                        : FindAnyObjectByType<TheBond.Player.PlayerMotor>();
                    cached = found != null ? found.transform : null;
                    if (cached == null) next = Time.unscaledTime + 0.25f;
                }
                return cached != null && cached.gameObject.activeInHierarchy ? cached : null;
            }
        }

        protected Health TargetHealth => Target != null ? Target.GetComponentInParent<Health>() : null;

        protected Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        protected Vector3 DirectionTo(Vector3 point)
        {
            Vector3 d = Flat(point - transform.position);
            return d.sqrMagnitude > 0.0001f ? d.normalized : transform.forward;
        }

        protected void Face(Vector3 point, float degreesPerSecond)
        {
            FlatMotion.FaceDirection(transform, point - transform.position, degreesPerSecond, Time.deltaTime);
        }

        /// <summary>
        /// Moves on XZ (no pursuer), stopping at <paramref name="stop"/>. Ledge-safe: a step whose leading edge
        /// (<see cref="BossSafeMove.EdgeMargin"/> ahead) would leave solid ground is not taken, so walking bosses
        /// never stroll off a walkway or into a void gap.
        /// </summary>
        protected void MoveTowards(Vector3 point, float speed, float stop = 0f)
        {
            Vector3 before = transform.position;
            FlatMotion.StepTowards(transform, point, speed, stop, Time.deltaTime);
            Vector3 step = Flat(transform.position - before);
            if (step.sqrMagnitude < 1e-8f) return;
            Vector3 lead = transform.position + step.normalized * BossSafeMove.EdgeMargin;
            if (!BossSafeMove.HasGround(transform, lead) && BossSafeMove.HasGround(transform, before))
            {
                transform.position = before;
                LedgeStops++;
            }
        }

        /// <summary>Steps refused by <see cref="MoveTowards"/> because they would have walked off solid ground.</summary>
        public int LedgeStops { get; private set; }

        protected void SetChasing(bool on)
        {
            if (pursuer != null && pursuer.enabled != on) pursuer.enabled = on;
        }

        /// <summary>Fires one projectile along <paramref name="direction"/> in this boss's domain.</summary>
        protected EnemyProjectile Fire(Vector3 direction, float damage = 0f, Vector3? from = null)
        {
            if (projectilePrefab == null) return null;
            direction = Flat(direction);
            if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
            Vector3 origin = from ?? transform.position + Vector3.up * muzzleHeight + direction.normalized * 0.8f;
            EnemyProjectile p = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(direction));
            p.Launch(direction.normalized, health, damage > 0f ? damage : boltDamage);
            ProjectilesFired++;
            return p;
        }

        /// <summary>Fires <paramref name="count"/> projectiles spread over <paramref name="arcDegrees"/> around <paramref name="direction"/>.</summary>
        protected void FireSpread(Vector3 direction, int count, float arcDegrees, float damage = 0f)
        {
            if (count <= 1) { Fire(direction, damage); return; }
            for (int i = 0; i < count; i++)
            {
                float a = -arcDegrees * 0.5f + arcDegrees * i / (count - 1);
                Fire(Quaternion.Euler(0f, a, 0f) * direction, damage);
            }
        }

        /// <summary>Fires <paramref name="count"/> projectiles evenly around <paramref name="center"/>.</summary>
        protected void FireRadial(Vector3 center, int count, float damage = 0f, float startAngle = 0f)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, startAngle + i * 360f / count, 0f) * Vector3.forward;
                Fire(dir, damage, center + Vector3.up * muzzleHeight + dir * 0.9f);
            }
        }

        /// <summary>
        /// Damages every opposing Health (this boss's domain, not an enemy, not itself) within
        /// <paramref name="radius"/> of <paramref name="center"/>. Dash i-frames (Health.IsInvulnerable) are respected
        /// by Health.TryDamage. Returns how many targets took damage.
        /// </summary>
        protected int DamageArea(Vector3 center, float radius, float damage)
        {
            int count = Physics.OverlapSphereNonAlloc(center + Vector3.up * 0.8f, radius, _hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            int damaged = 0;
            var seen = new System.Collections.Generic.HashSet<Health>();
            for (int i = 0; i < count; i++)
            {
                Health h = _hits[i] != null ? _hits[i].GetComponentInParent<Health>() : null;
                _hits[i] = null;
                if (!IsOpponent(h) || !seen.Add(h)) continue;
                if (FlatMotion.FlatDistance(center, h.transform.position) > radius) continue;
                if (h.TryDamage(damage, health.Domain)) damaged++;
            }
            return damaged;
        }

        /// <summary>True for a living Health in this boss's domain that is not an enemy (player for physical bosses, partner for digital).</summary>
        protected bool IsOpponent(Health h) =>
            h != null && h != health && !h.IsDead && h.Domain == health.Domain && h.GetComponentInParent<EnemyPursuer>() == null
            && h.GetComponentInParent<BossPhaseShield>() == null
            && h.GetComponent<LootCache>() == null && h.GetComponent<ExplosiveNode>() == null;

        /// <summary>Damages the target if it stands within <paramref name="halfWidth"/> of the segment (XZ).</summary>
        protected bool DamageAlongLine(Vector3 from, Vector3 to, float halfWidth, float damage, Health only = null)
        {
            Health h = only != null ? only : TargetHealth;
            if (!IsOpponent(h)) return false;
            if (DistanceToSegment(Flat(h.transform.position), Flat(from), Flat(to)) > halfWidth) return false;
            return h.TryDamage(damage, health.Domain);
        }

        public static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        protected TelegraphMarker TelegraphCircle(Vector3 center, float radius, float duration, Color color) =>
            TelegraphMarker.Circle(center, radius, duration, color, telegraphMaterial);

        protected TelegraphMarker TelegraphLine(Vector3 from, Vector3 to, float width, float duration, Color color) =>
            TelegraphMarker.Line(from, to, width, duration, color, telegraphMaterial);

        protected void Play(CombatSfx sfx) { if (combatAudio != null) combatAudio.Play(sfx); }

        protected static void Kill(Object o) { if (o != null) Destroy(o is Component c ? c.gameObject : o); }
    }
}
