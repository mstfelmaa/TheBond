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

            Destroy(gameObject, removeDelay);
        }
    }
}
