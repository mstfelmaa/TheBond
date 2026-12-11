using System;
using UnityEngine;

namespace TheBond.Shared
{
    /// <summary>
    /// The single production health component for every actor.
    /// Accepts damage only from a matching domain, clamps health and raises Died once.
    /// It never destroys objects, spawns, changes scenes or picks targets: listeners react to Died.
    /// </summary>
    [DisallowMultipleComponent]
    public class Health : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;

        private float currentHealth;
        private bool initialized;
        private bool isDead;

        public DamageDomain Domain => domain;
        public float MaxHealth => maxHealth;
        public float CurrentHealth { get { EnsureInitialized(); return currentHealth; } }
        public bool IsDead => isDead;

        public event Action<Health> Died;

        private void Awake()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// Applies damage. Returns true only when the amount is positive, this target is alive,
        /// and sourceDomain matches Domain.
        /// </summary>
        public bool TryDamage(float amount, DamageDomain sourceDomain)
        {
            EnsureInitialized();
            if (isDead || sourceDomain != domain || !(amount > 0f))
            {
                return false;
            }

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            if (currentHealth <= 0f)
            {
                isDead = true;
                Died?.Invoke(this);
            }
            return true;
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            currentHealth = maxHealth;
        }

        private void OnValidate()
        {
            if (maxHealth < 1f) maxHealth = 1f;
        }
    }
}
