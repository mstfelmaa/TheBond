using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Soul Energy ammo: a regenerating pool PlayerShooter spends per attack (Handgun 1, Shotgun 3, Melee Blade 0, so
    /// the blade always works and the player can never be soft-locked). It refills faster near the Digital Partner
    /// (PlayerSoulLink distance). Exposes HUD values only; it never fires.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerEnergyAmmo : MonoBehaviour
    {
        [SerializeField] private PlayerSoulLink soulLink;
        [SerializeField] private Health health;

        [SerializeField, Min(1f)] private float maxAmmo = 16f;
        [SerializeField, Min(0f)] private float handgunCost = 1f;
        [SerializeField, Min(0f)] private float shotgunCost = 3f;
        [SerializeField, Min(0f)] private float bladeCost = 0f;

        [Header("Regeneration (per second)")]
        [SerializeField, Min(0f)] private float regenNear = 8f;
        [SerializeField, Min(0f)] private float regenFar = 2f;
        [Tooltip("Partner distance (m, XZ) that counts as near.")]
        [SerializeField, Min(0f)] private float nearRadius = 4.5f;

        private float currentAmmo;
        private bool initialized;

        public float CurrentAmmo { get { EnsureInitialized(); return currentAmmo; } }
        public float MaxAmmo => maxAmmo;
        public float AmmoNormalized => maxAmmo > 0f ? Mathf.Clamp01(CurrentAmmo / maxAmmo) : 0f;
        /// <summary>True when the Partner is within <see cref="NearRadius"/> (fast regen).</summary>
        public bool IsNearPartner => soulLink != null && soulLink.IsPartnerWithin(nearRadius);
        public float NearRadius => nearRadius;
        public float RegenNear => regenNear;
        public float RegenFar => regenFar;
        /// <summary>Current regeneration rate per second.</summary>
        public float CurrentRegenRate => IsNearPartner ? regenNear : regenFar;
        public int DryFireCount { get; private set; }

        /// <summary>Raised when the ammo value changes (HUD).</summary>
        public event Action<float> AmmoChanged;
        /// <summary>Raised when an attack was refused for lack of energy.</summary>
        public event Action<WeaponId> DryFired;

        private void Awake()
        {
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (health == null) health = GetComponent<Health>();
            EnsureInitialized();
        }

        private void Update()
        {
            EnsureInitialized();
            if (currentAmmo >= maxAmmo || (health != null && health.IsDead)) return;
            float rate = CurrentRegenRate;
            if (!(rate > 0f)) return;
            currentAmmo = Mathf.Min(maxAmmo, currentAmmo + rate * Time.deltaTime);
            AmmoChanged?.Invoke(currentAmmo);
        }

        /// <summary>Energy one attack with this weapon costs.</summary>
        public float CostFor(WeaponId weapon) =>
            weapon == WeaponId.Shotgun ? shotgunCost : weapon == WeaponId.MeleeBlade ? bladeCost : handgunCost;

        /// <summary>True when the pool holds enough for one attack.</summary>
        public bool CanAfford(WeaponId weapon) => CurrentAmmo + 0.0001f >= CostFor(weapon);

        /// <summary>Spends the cost of one attack. Returns false (and raises DryFired) when there is not enough.</summary>
        public bool TryConsume(WeaponId weapon)
        {
            EnsureInitialized();
            float cost = CostFor(weapon);
            if (cost <= 0f) return true;
            if (currentAmmo + 0.0001f < cost)
            {
                DryFireCount++;
                DryFired?.Invoke(weapon);
                return false;
            }
            currentAmmo = Mathf.Max(0f, currentAmmo - cost);
            AmmoChanged?.Invoke(currentAmmo);
            return true;
        }

        /// <summary>Sets the pool (clamped 0..MaxAmmo), e.g. pickups, sector start or tests.</summary>
        public void SetAmmo(float value)
        {
            EnsureInitialized();
            currentAmmo = Mathf.Clamp(value, 0f, maxAmmo);
            AmmoChanged?.Invoke(currentAmmo);
        }

        /// <summary>Fills the pool.</summary>
        public void Refill() => SetAmmo(maxAmmo);

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            currentAmmo = maxAmmo;
        }
    }
}
