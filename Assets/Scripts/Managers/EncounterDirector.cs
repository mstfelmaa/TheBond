using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Escalating corridor encounters: enemies are grouped into pockets along the corridor (+X). A pocket's
    /// enemies hold position (their behaviours are disabled) until the player passes its trigger X or one of them
    /// is hurt; then the whole pocket wakes up. The first pocket is awake from the start.
    /// Re-enabling the behaviours after scene load also lets NavMesh pursuers find the baked NavMesh.
    /// </summary>
    public class EncounterDirector : MonoBehaviour
    {
        [Serializable]
        public class Pocket
        {
            public string name = "Pocket";
            [Tooltip("The pocket wakes when the player's X passes this value.")]
            public float triggerX;
            public Health[] enemies = Array.Empty<Health>();
            [Tooltip("Enemy behaviours (pursuit, attacks) held until the pocket wakes.")]
            public Behaviour[] behaviours = Array.Empty<Behaviour>();
            [NonSerialized] public bool awake;
        }

        [SerializeField] Transform player;
        [SerializeField] List<Pocket> pockets = new List<Pocket>();

        public IReadOnlyList<Pocket> Pockets => pockets;

        /// <summary>Number of pockets that have woken up.</summary>
        public int AwakePockets
        {
            get
            {
                int count = 0;
                foreach (Pocket pocket in pockets) if (pocket.awake) count++;
                return count;
            }
        }

        public void Configure(Transform playerTransform, List<Pocket> encounterPockets)
        {
            player = playerTransform;
            pockets = encounterPockets;
        }

        void Start()
        {
            foreach (Pocket pocket in pockets)
            {
                SetBehaviours(pocket, false);
                pocket.awake = false;
            }
            Update();
        }

        void Update()
        {
            float x = player != null ? player.position.x : float.NegativeInfinity;
            foreach (Pocket pocket in pockets)
            {
                if (pocket.awake) continue;
                if (x >= pocket.triggerX || Hurt(pocket)) Wake(pocket);
            }
        }

        /// <summary>Wakes a pocket now (also used by tests).</summary>
        public void Wake(Pocket pocket)
        {
            pocket.awake = true;
            SetBehaviours(pocket, true);
        }

        public void WakeAll()
        {
            foreach (Pocket pocket in pockets) if (!pocket.awake) Wake(pocket);
        }

        static bool Hurt(Pocket pocket)
        {
            foreach (Health enemy in pocket.enemies)
                if (enemy != null && enemy.CurrentHealth < enemy.MaxHealth) return true;
            return false;
        }

        static void SetBehaviours(Pocket pocket, bool enabled)
        {
            foreach (Behaviour behaviour in pocket.behaviours)
            {
                if (behaviour == null) continue;
                // Never revive the behaviours of an enemy that already died while its pocket slept.
                Health owner = behaviour.GetComponentInParent<Health>();
                if (enabled && owner != null && owner.IsDead) continue;
                behaviour.enabled = enabled;
            }
        }
    }
}
