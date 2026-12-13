using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Soul Energy ammo: a regenerating pool PlayerShooter spends per attack (Handgun 2, Shotgun 5, Melee Blade 0, so
    /// the blade always works and the player can never be soft-locked) and PlayerAltFire spends per right-click skill
    /// (4, or 2 for the blade's Whirlwind). It refills faster near the Digital Partner
    /// (PlayerSoulLink distance). Exposes HUD values only; it never fires.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerEnergyAmmo : MonoBehaviour
    {
        [SerializeField] private PlayerSoulLink soulLink;
        [SerializeField] private Health health;
        [Tooltip("Optional; Soul Magnet speeds up regen. Leave empty to use one on this object.")]
        [SerializeField] private PlayerStats stats;

        [SerializeField, Min(1f)] private float maxAmmo = 16f;
        [SerializeField, Min(0f)] private float handgunCost = 2f;
        [SerializeField, Min(0f)] private float shotgunCost = 5f;
        [SerializeField, Min(0f)] private float bladeCost = 0f;

        [Header("Right-click skills")]
        [Tooltip("Rail Piercer (Handgun) and Concussion Blast (Shotgun).")]
        [SerializeField, Min(0f)] private float altFireCost = 4f;
        [Tooltip("Whirlwind Plasma Slash (Melee Blade): cheaper so melee stays fluid.")]
        [SerializeField, Min(0f)] private float bladeAltFireCost = 2f;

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
        public float CurrentRegenRate => (IsNearPartner ? regenNear : regenFar) * RegenMultiplier;
        /// <summary>Regen multiplier from Soul Magnet (+25% / +45% / +70%), 1 without it.</summary>
        public float RegenMultiplier => stats != null ? PlayerUpgradeLevels.SoulMagnetRegen(stats.LevelOf(PlayerUpgradeRun.SoulMagnet)) : 1f;
        public int DryFireCount { get; private set; }

        /// <summary>Raised when the ammo value changes (HUD).</summary>
        public event Action<float> AmmoChanged;
        /// <summary>Raised when an attack was refused for lack of energy.</summary>
        public event Action<WeaponId> DryFired;

        private void Awake()
        {
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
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

        /// <summary>Energy the right-click skill of this weapon costs.</summary>
        public float AltFireCostFor(WeaponId weapon) => weapon == WeaponId.MeleeBlade ? bladeAltFireCost : altFireCost;

        /// <summary>True when the pool holds enough for one attack.</summary>
        public bool CanAfford(WeaponId weapon) => CurrentAmmo + 0.0001f >= CostFor(weapon);

        /// <summary>True when the pool holds enough for this weapon's right-click skill.</summary>
        public bool CanAffordAltFire(WeaponId weapon) => CurrentAmmo + 0.0001f >= AltFireCostFor(weapon);

        /// <summary>Spends the cost of one attack. Returns false (and raises DryFired) when there is not enough.</summary>
        public bool TryConsume(WeaponId weapon) => TrySpend(weapon, CostFor(weapon));

        /// <summary>Spends the cost of this weapon's right-click skill. Returns false (and raises DryFired) when there is not enough.</summary>
        public bool TryConsumeAltFire(WeaponId weapon) => TrySpend(weapon, AltFireCostFor(weapon));

        private bool TrySpend(WeaponId weapon, float cost)
        {
            EnsureInitialized();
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
