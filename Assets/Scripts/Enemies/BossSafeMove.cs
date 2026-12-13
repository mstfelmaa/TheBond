using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Enemies
{
    /// <summary>
    /// Arena-safe destinations for short boss repositioning moves (evasive dash, shield back-off).
    /// On a baked NavMesh the move is clipped by NavMesh.Raycast, kept <see cref="EdgeMargin"/> inside the mesh
    /// edge and snapped onto the mesh, and the end point must still have solid ground under it, so it can never
    /// leave the walkable arena or end over a void gap. Without a NavMesh it sphere-casts against solid scenery
    /// (ignoring its own colliders and other actors) and requires ground under the end point.
    /// </summary>
    public static class BossSafeMove
    {
        const float NavSample = 1.5f;
        const float WallPadding = 0.35f;
        /// <summary>Inward safety margin kept from NavMesh edges (ledges, bridge sides, void gaps).</summary>
        public const float EdgeMargin = 0.65f;
        /// <summary>Ground probe: a ray cast down from this height above the point...</summary>
        public const float GroundProbeLift = 1.2f;
        /// <summary>...this long (finds ground up to ~2.3 m below the feet).</summary>
        public const float GroundProbeLength = 3.5f;
        static readonly RaycastHit[] s_hits = new RaycastHit[16];

        /// <summary>True when <paramref name="position"/> lies on (or within 1.5 m of) a baked NavMesh.</summary>
        public static bool OnNavMesh(Vector3 position, out NavMeshHit hit) =>
            NavMesh.SamplePosition(position, out hit, NavSample, NavMesh.AllAreas);

        /// <summary>
        /// Pushes <paramref name="point"/> (on the NavMesh) inward until it is at least <see cref="EdgeMargin"/>
        /// from the nearest NavMesh edge. Returns false when no such point exists nearby (a sliver of mesh).
        /// </summary>
        public static bool KeepInsideEdge(Vector3 point, out Vector3 result)
        {
            result = point;
            if (!NavMesh.FindClosestEdge(point, out NavMeshHit edge, NavMesh.AllAreas)) return true; // no edge found: open mesh
            if (edge.distance >= EdgeMargin - 0.001f) return true;
            Vector3 inward = point - edge.position; inward.y = 0f; // from the edge toward the (inside) point
            if (inward.sqrMagnitude < 0.0001f) { inward = edge.normal; inward.y = 0f; }
            if (inward.sqrMagnitude < 0.0001f) return false;
            Vector3 moved = point + inward.normalized * (EdgeMargin - edge.distance + 0.02f);
            if (!NavMesh.SamplePosition(moved, out NavMeshHit snapped, 0.4f, NavMesh.AllAreas)) return false;
            if (NavMesh.FindClosestEdge(snapped.position, out NavMeshHit again, NavMesh.AllAreas) && again.distance < EdgeMargin * 0.7f)
                return false; // still on a ledge lip (narrow strip): not safe
            result = snapped.position;
            return true;
        }

        /// <summary>
        /// Resolves a move from <paramref name="from"/> to <paramref name="to"/>. Returns false when less than
        /// <paramref name="minFraction"/> of the distance is safe; otherwise <paramref name="result"/> is the furthest
        /// safe point (same height as <paramref name="from"/>).
        /// </summary>
        public static bool TryResolve(Transform self, Vector3 from, Vector3 to, float radius, float minFraction, out Vector3 result)
        {
            result = from;
            Vector3 delta = to - from; delta.y = 0f;
            float want = delta.magnitude;
            if (want < 0.01f) return false;
            Vector3 dir = delta / want;
            Vector3 end;

            if (OnNavMesh(from, out NavMeshHit start))
            {
                Vector3 goal = new Vector3(to.x, start.position.y, to.z);
                if (NavMesh.Raycast(start.position, goal, out NavMeshHit edge, NavMesh.AllAreas))
                {
                    float d = Mathf.Max(0f, FlatMotion.FlatDistance(start.position, edge.position) - EdgeMargin);
                    end = start.position + dir * d;
                }
                else end = goal;
                if (!NavMesh.SamplePosition(end, out NavMeshHit snapped, 0.6f, NavMesh.AllAreas)) return false;
                if (!KeepInsideEdge(snapped.position, out end)) return false;
                // The NavMesh alone is not trusted: the end point needs real floor under it (no void / gap).
                if (!HasGround(self, end)) return false;
            }
            else
            {
                float allowed = want;
                Vector3 origin = from + Vector3.up * 0.9f;
                int n = Physics.SphereCastNonAlloc(origin, Mathf.Max(0.05f, radius), dir, s_hits, want + WallPadding,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    RaycastHit h = s_hits[i];
                    s_hits[i] = default;
                    Collider c = h.collider;
                    if (c == null || IsOwnOrActor(self, c)) continue;
                    if (h.distance <= 0f) continue; // started overlapping (floor contact): not a wall ahead
                    allowed = Mathf.Min(allowed, Mathf.Max(0f, h.distance - WallPadding));
                }
                end = from + dir * allowed;
                if (!HasGround(self, end)) return false;
            }

            float got = FlatMotion.FlatDistance(from, end);
            if (got < want * minFraction) return false;
            result = new Vector3(end.x, from.y, end.z);
            return true;
        }

        static bool IsOwnOrActor(Transform self, Collider c) =>
            (self != null && c.transform.IsChildOf(self)) || c.GetComponentInParent<Health>() != null;

        /// <summary>
        /// Solid floor under <paramref name="at"/>: a ray cast down from <see cref="GroundProbeLift"/> above it,
        /// <see cref="GroundProbeLength"/> long, ignoring triggers, <paramref name="self"/> and actors (Health).
        /// </summary>
        public static bool HasGround(Transform self, Vector3 at)
        {
            int n = Physics.RaycastNonAlloc(at + Vector3.up * GroundProbeLift, Vector3.down, s_hits, GroundProbeLength,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool ground = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = s_hits[i].collider;
                s_hits[i] = default;
                if (c != null && !IsOwnOrActor(self, c)) ground = true;
            }
            return ground;
        }

        /// <summary>
        /// A point to recover a fallen / off-map body to: the nearest grounded NavMesh point around
        /// <paramref name="near"/> (then around <paramref name="lastSafe"/>), else <paramref name="lastSafe"/> itself.
        /// </summary>
        public static bool FindRecoveryPoint(Transform self, Vector3 near, Vector3? lastSafe, out Vector3 result)
        {
            result = near;
            if (lastSafe.HasValue && TryGroundedNavPoint(self, lastSafe.Value, 3f, out result)) return true;
            Vector3 flat = new Vector3(near.x, lastSafe.HasValue ? lastSafe.Value.y : 0f, near.z);
            if (TryGroundedNavPoint(self, flat, 6f, out result)) return true;
            if (lastSafe.HasValue) { result = lastSafe.Value; return true; }
            return false;
        }

        static bool TryGroundedNavPoint(Transform self, Vector3 around, float radius, out Vector3 result)
        {
            result = around;
            if (!NavMesh.SamplePosition(around, out NavMeshHit hit, radius, NavMesh.AllAreas)) return false;
            Vector3 p = hit.position;
            if (KeepInsideEdge(p, out Vector3 inside)) p = inside;
            if (!HasGround(self, p)) return false;
            result = p;
            return true;
        }
    }

    /// <summary>
    /// Off-map watchdog for walking enemies and bosses (owned per component). Remembers the last grounded
    /// position; when the body falls below <see cref="FallHeight"/>, or drifts off the NavMesh with no solid
    /// ground under it, it is warped back (NavMeshAgent-safe) to the nearest grounded NavMesh point or the last
    /// safe position, and any external push/velocity on it is cleared.
    /// </summary>
    public sealed class OffMapGuard
    {
        public const float FallHeight = -1f;
        const float ProbeInterval = 0.1f;
        Vector3 _lastSafe;
        bool _hasSafe;
        float _nextProbe;

        public bool HasSafePosition => _hasSafe;
        public Vector3 LastSafePosition => _lastSafe;
        public int Recoveries { get; private set; }

        /// <summary>Records <paramref name="position"/> as safe (e.g. a spawn point known to be on the floor).</summary>
        public void MarkSafe(Vector3 position) { _lastSafe = position; _hasSafe = true; }

        /// <summary>Checks the body (every frame for a fall, every 0.1 s for ground); returns true when it was recovered.</summary>
        public bool Tick(Transform self, EnemyPursuer pursuer, bool airborne = false)
        {
            if (self == null) return false;
            Vector3 p = self.position;
            bool fallen = p.y < FallHeight;
            if (!fallen)
            {
                if (airborne || Time.time < _nextProbe) return false; // a scripted leap may cross a gap
                _nextProbe = Time.time + ProbeInterval;
                bool ground = BossSafeMove.HasGround(self, p);
                bool onMesh = BossSafeMove.OnNavMesh(p, out _);
                if (ground) { MarkSafe(p); return false; }
                if (onMesh) return false; // on the mesh, e.g. over a thin trigger floor: leave it
            }
            if (!BossSafeMove.FindRecoveryPoint(self, p, _hasSafe ? _lastSafe : (Vector3?)null, out Vector3 safe)) return false;
            Warp(self, pursuer, safe);
            Recoveries++;
            _nextProbe = 0f;
            return true;
        }

        public static void Warp(Transform self, EnemyPursuer pursuer, Vector3 at)
        {
            var agent = self.GetComponent<NavMeshAgent>();
            if (pursuer != null) pursuer.Teleport(at);
            else if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Warp(at);
            else self.position = at;
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.velocity = Vector3.zero;
            var body = self.GetComponent<Rigidbody>();
            if (body != null)
            {
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.position = self.position;
            }
            var push = self.GetComponent<TheBond.Player.PlayerKnockback>();
            if (push != null) Object.Destroy(push); // a skill shove in progress would carry it off again
            Physics.SyncTransforms();
        }
    }

    /// <summary>
    /// Pauses a boss's movement/attack behaviours for a scripted move and hands them back afterwards.
    /// When the boss is STAGGERED at release time they are given to <see cref="BossStagger"/>, which re-enables
    /// them when the stagger ends; when the boss is dead they stay off.
    /// </summary>
    public sealed class BossPauseSet
    {
        readonly List<Behaviour> _paused = new List<Behaviour>();
        public bool IsHolding => _paused.Count > 0;

        public void Pause(GameObject boss, Behaviour except = null)
        {
            foreach (var b in boss.GetComponents<MonoBehaviour>())
            {
                if (b == null || b == except || !b.enabled) continue;
                if (b is EnemyPursuer || b is EnemyRangedAttack || b is EnemyRadialBurst || b is EnemyContactAttack
                    || b is BossBehaviour || b is BossEvade)
                {
                    b.enabled = false;
                    _paused.Add(b);
                }
            }
        }

        public void Release(Health health, BossStagger stagger)
        {
            bool dead = health == null || health.IsDead;
            foreach (var b in _paused)
            {
                if (b == null || dead) continue;
                if (stagger != null) stagger.ResumeOrHold(b);
                else b.enabled = true;
            }
            _paused.Clear();
        }
    }
}
