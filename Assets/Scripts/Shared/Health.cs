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

        /// <summary>
        /// While true, TryDamage rejects all damage (returns false). Runtime-only, e.g. dash i-frames.
        /// </summary>
        public bool IsInvulnerable { get; set; }

        public event Action<Health> Died;

        /// <summary>
        /// Invoked when an accepted hit would bring CurrentHealth to 0 or below. Listeners are asked in order; the first
        /// one that returns true cancels the death: Died is not raised and the target stays alive (the listener may heal
        /// it; it is left with at least 1 health). Listeners run while CurrentHealth reads 0 and the target is not yet
        /// dead, so TryHeal works inside them.
        /// </summary>
        public event Func<bool> BeforeFatalDamage;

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
            if (sourceDomain != domain) return false;
            return ApplyDamage(amount);
        }

        /// <summary>
        /// Applies damage regardless of Domain (e.g. Soul Overcharge hits that cut through both layers).
        /// Returns true only when the amount is positive and this target is alive and not invulnerable.
        /// </summary>
        public bool TryDamageAnyDomain(float amount)
        {
            EnsureInitialized();
            return ApplyDamage(amount);
        }

        private bool ApplyDamage(float amount)
        {
            if (isDead || IsInvulnerable || !(amount > 0f)) return false;

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            if (currentHealth <= 0f)
            {
                if (FatalDamageCancelled())
                {
                    if (currentHealth < 1f) currentHealth = Mathf.Min(1f, maxHealth);
                    return true;
                }
                isDead = true;
                Died?.Invoke(this);
            }
            return true;
        }

        private bool FatalDamageCancelled()
        {
            Func<bool> handlers = BeforeFatalDamage;
            if (handlers == null) return false;
            foreach (Delegate d in handlers.GetInvocationList())
            {
                if (((Func<bool>)d)()) return true;
            }
            return false;
        }

        /// <summary>
        /// Restores health up to MaxHealth. Returns true only when the amount is positive, this target is alive
        /// and some health was actually restored. Never revives a dead target.
        /// </summary>
        public bool TryHeal(float amount)
        {
            EnsureInitialized();
            if (isDead || !(amount > 0f) || currentHealth >= maxHealth) return false;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            return true;
        }

        /// <summary>
        /// Raises MaxHealth by a positive bonus (non-positive bonuses are ignored). With alsoHeal, a living target
        /// also gains the same amount of current health. Dead targets keep zero health.
        /// </summary>
        public void IncreaseMaxHealth(float bonus, bool alsoHeal = true)
        {
            EnsureInitialized();
            if (!(bonus > 0f)) return;
            maxHealth += bonus;
            if (alsoHeal && !isDead) currentHealth = Mathf.Min(maxHealth, currentHealth + bonus);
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
