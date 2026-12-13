using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>On Health.Died: stop every enemy behaviour and colliders, then remove the enemy.</summary>
    [RequireComponent(typeof(Health))]
    public class EnemyDeathHandler : MonoBehaviour
    {
        [SerializeField, Min(0f)] float removeDelay = 0.2f;
        [Tooltip("Behaviours to disable immediately on death (pursuer, attacks). Empty = all MonoBehaviours except Health and this.")]
        [SerializeField] Behaviour[] disableOnDeath;

        [Header("Loot drop")]
        [SerializeField] LootPickup ramPickup;
        [Tooltip("Total RAM dropped (standard 12, elite 25, boss 50).")]
        [SerializeField, Min(0)] int ramAmount = 12;
        [Tooltip("How many chips the RAM is split into.")]
        [SerializeField, Min(1)] int ramChips = 1;
        [SerializeField] LootPickup cpuPickup;
        [Tooltip("CPU cores dropped (1 each). Standard 0, elite 1, boss 2.")]
        [SerializeField, Min(0)] int cpuCount;
        [SerializeField, Min(0f)] float scatterRadius = 1.1f;

        public int RamAmount => ramPickup != null ? ramAmount : 0;
        public int CpuCount => cpuPickup != null ? cpuCount : 0;

        Health _health;

        void Awake() => _health = GetComponent<Health>();
        void OnEnable() => _health.Died += HandleDied;
        void OnDisable() => _health.Died -= HandleDied;

        void HandleDied(Health _)
        {
            if (disableOnDeath != null && disableOnDeath.Length > 0)
            {
                foreach (Behaviour b in disableOnDeath)
                    if (b != null) b.enabled = false;
            }
            else
            {
                foreach (MonoBehaviour b in GetComponents<MonoBehaviour>())
                    if (b != this && b != _health) b.enabled = false;
            }

            foreach (Collider c in GetComponentsInChildren<Collider>())
                c.enabled = false;

            DropLoot();
            // Bosses only: grand burst + slow-mo on the last boss, a medium burst while a twin is still alive.
            // Runs on a detached runner, so the Destroy below cannot cut it short.
            if (GetComponent<EnemyBoss>() != null)
                BossDeathShowcase.HandleBossDeath(gameObject);
            Destroy(gameObject, removeDelay);
        }

        void DropLoot()
        {
            Vector3 at = transform.position;
            LootPickup.SpawnBurst(ramPickup, at, ramAmount, ramChips, scatterRadius);
            for (int i = 0; i < cpuCount && cpuPickup != null; i++)
            {
                float angle = (i * 360f / Mathf.Max(1, cpuCount) + Random.Range(0f, 360f)) * Mathf.Deg2Rad;
                LootPickup.Spawn(cpuPickup, at, at + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * scatterRadius * 0.6f, 1);
            }
        }
    }
}
