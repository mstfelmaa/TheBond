using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Player
{
    /// <summary>
    /// Runtime-only knockback added by player skills (Concussion Blast) to a mobile enemy: slides it a set distance
    /// along XZ with an ease-out over a short time, then removes itself. Moves through the NavMeshAgent when one is
    /// active on a NavMesh (stays on the mesh), otherwise moves the transform and stops at walls/cover. A new
    /// knockback on the same target replaces the old one. Never changes health or behaviour.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerKnockback : MonoBehaviour
    {
        private const float WallPadding = 0.35f;

        private readonly RaycastHit[] hits = new RaycastHit[8];
        private Vector3 direction;
        private float distance;
        private float duration;
        private float elapsed;
        private float applied;
        private NavMeshAgent agent;
        private Health health;

        /// <summary>Distance (m) moved so far.</summary>
        public float Travelled { get; private set; }
        public float Distance => distance;
        public bool IsActive => enabled && elapsed < duration;

        /// <summary>Knocks <paramref name="target"/> back along <paramref name="dir"/> (XZ). Returns the component.</summary>
        public static PlayerKnockback Apply(Transform target, Vector3 dir, float meters, float seconds)
        {
            if (target == null || !(meters > 0f)) return null;
            if (!target.TryGetComponent(out PlayerKnockback kb)) kb = target.gameObject.AddComponent<PlayerKnockback>();
            dir.y = 0f;
            kb.direction = dir.sqrMagnitude > 0.0001f ? dir.normalized : target.forward;
            kb.distance = meters;
            kb.duration = Mathf.Max(0.02f, seconds);
            kb.elapsed = 0f;
            kb.applied = 0f;
            kb.Travelled = 0f;
            kb.enabled = true;
            return kb;
        }

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            health = GetComponent<Health>();
        }

        private void Update()
        {
            if (health != null && health.IsDead) { Finish(); return; }
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - (1f - t) * (1f - t);
            float target = distance * eased;
            float step = target - applied;
            applied = target;

            if (step > 0f)
            {
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    Vector3 before = transform.position;
                    agent.Move(direction * step);
                    Vector3 moved = transform.position - before; moved.y = 0f;
                    Travelled += moved.magnitude;
                }
                else
                {
                    float free = FreeDistance(step);
                    transform.position += direction * free;
                    Travelled += free;
                    if (free < step - 0.0001f) { Finish(); return; } // hit a wall
                }
            }
            if (t >= 1f) Finish();
        }

        // How far the target can slide before a non-actor collider (wall, cover) blocks it.
        private float FreeDistance(float step)
        {
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            int count = Physics.RaycastNonAlloc(origin, direction, hits, step + WallPadding, ~0, QueryTriggerInteraction.Ignore);
            float free = step;
            Transform root = transform.root;
            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.root == root || col.GetComponentInParent<Health>() != null) continue;
                free = Mathf.Min(free, Mathf.Max(0f, hits[i].distance - WallPadding));
            }
            return free;
        }

        private void Finish()
        {
            elapsed = duration;
            Destroy(this);
        }
    }
}
