using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Enemies
{
    /// <summary>
    /// Arena-safe destinations for short boss repositioning moves (evasive dash, shield back-off).
    /// On a baked NavMesh the move is clipped by NavMesh.Raycast and the end point is snapped onto the mesh,
    /// so it can never leave the walkable arena. Without a NavMesh it sphere-casts against solid scenery
    /// (ignoring its own colliders and other actors) and requires ground under the end point.
    /// </summary>
    public static class BossSafeMove
    {
        const float NavSample = 1.5f;
        const float WallPadding = 0.35f;
        static readonly RaycastHit[] s_hits = new RaycastHit[16];

        /// <summary>True when <paramref name="position"/> lies on (or within 1.5 m of) a baked NavMesh.</summary>
        public static bool OnNavMesh(Vector3 position, out NavMeshHit hit) =>
            NavMesh.SamplePosition(position, out hit, NavSample, NavMesh.AllAreas);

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
                    float d = Mathf.Max(0f, FlatMotion.FlatDistance(start.position, edge.position) - WallPadding);
                    end = start.position + dir * d;
                }
                else end = goal;
                if (!NavMesh.SamplePosition(end, out NavMeshHit snapped, 0.6f, NavMesh.AllAreas)) return false;
                end = snapped.position;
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

        static bool HasGround(Transform self, Vector3 at)
        {
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 1.5f, Vector3.down, s_hits, 3.5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool ground = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = s_hits[i].collider;
                s_hits[i] = default;
                if (c != null && !(self != null && c.transform.IsChildOf(self))) ground = true;
            }
            return ground;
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
