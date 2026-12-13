using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>
    /// Soul Energy ammo: a regenerating pool PlayerShooter spends per attack (Handgun 2, Shotgun 5, Melee Blade 0, so
    /// the blade always works and the player can never be soft-locked) and PlayerAltFire spends per right-click skill
    /// (4, or 2 for the blade's Whirlwind). It refills faster near the Digital Partner
    /// (PlayerSoulLink distance). Exposes HUD values only; it never fires.
    /// <para>Reload: the pool reloads to full over <see cref="ReloadDuration"/> when a shot empties it or is refused for
    /// lack of energy, after <see cref="IdleReloadDelay"/> seconds without spending, or on R. Passive regen pauses while
    /// reloading and every attack with a cost is refused (the free Melee Blade slash still works).</para>
    /// <para>Perfect Reload: pressing R again while reloading, with ReloadProgress01 inside
    /// [<see cref="PerfectWindowMin"/>, <see cref="PerfectWindowMax"/>], finishes the reload at once and grants
    /// <see cref="PlayerStatusPresets.PerfectReload"/>. One attempt per reload; a miss costs nothing.</para>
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

        // Renamed from regenNear / regenFar (8 / 2) on purpose: the old values serialized in Player.prefab are
        // ignored, so the slower defaults apply without editing the prefab.
        [Header("Regeneration (per second)")]
        [SerializeField, Min(0f)] private float soulRegenNear = 3f;
        [SerializeField, Min(0f)] private float soulRegenFar = 0.8f;
        [Tooltip("Partner distance (m, XZ) that counts as near.")]
        [SerializeField, Min(0f)] private float nearRadius = 4.5f;

        [Header("Reload")]
        [SerializeField] private InputAction reloadAction = new InputAction("Reload", InputActionType.Button, "<Keyboard>/r");

        /// <summary>Seconds without spending energy after which a partly empty pool reloads by itself.</summary>
        public const float IdleReloadDelay = 3.0f;
        private const float EmptyThreshold = 0.001f;
        /// <summary>Start of the Perfect Reload sweet spot (ReloadProgress01).</summary>
        public const float PerfectWindowMin = 0.55f;
        /// <summary>End of the Perfect Reload sweet spot (ReloadProgress01).</summary>
        public const float PerfectWindowMax = 0.78f;

        private float currentAmmo;
        private bool initialized;
        private float reloadStartAmmo;
        private float timeSinceLastSpend;
        private bool perfectAttemptUsed;
        private int reloadStartFrame = -1;

        /// <summary>True while the pool reloads; attacks with a cost are refused.</summary>
        public bool IsReloading { get; private set; }
        /// <summary>Reload progress 0..1 while reloading, 0 otherwise.</summary>
        public float ReloadProgress01 { get; private set; }
        /// <summary>Seconds a full reload takes (faster near the Partner and with Soul Magnet).</summary>
        public float ReloadDuration => (IsNearPartner ? 1.35f : 1.75f) / Mathf.Lerp(1f, RegenMultiplier, 0.5f);
        /// <summary>Seconds since energy was last spent (reset by SetAmmo too).</summary>
        public float TimeSinceLastSpend => timeSinceLastSpend;
        public int ReloadCount { get; private set; }

        public float CurrentAmmo { get { EnsureInitialized(); return currentAmmo; } }
        public float MaxAmmo => maxAmmo;
        public float AmmoNormalized => maxAmmo > 0f ? Mathf.Clamp01(CurrentAmmo / maxAmmo) : 0f;
        /// <summary>True when the Partner is within <see cref="NearRadius"/> (fast regen).</summary>
        public bool IsNearPartner => soulLink != null && soulLink.IsPartnerWithin(nearRadius);
        public float NearRadius => nearRadius;
        public float RegenNear => soulRegenNear;
        public float RegenFar => soulRegenFar;
        /// <summary>Current regeneration rate per second.</summary>
        public float CurrentRegenRate => (IsNearPartner ? soulRegenNear : soulRegenFar) * RegenMultiplier;
        /// <summary>Regen multiplier from Soul Magnet (+25% / +45% / +70%), 1 without it.</summary>
        public float RegenMultiplier => stats != null ? PlayerUpgradeLevels.SoulMagnetRegen(stats.LevelOf(PlayerUpgradeRun.SoulMagnet)) : 1f;
        public int DryFireCount { get; private set; }
        /// <summary>True while a Perfect Reload attempt would succeed (reloading, attempt unused, inside the window).</summary>
        public bool IsInPerfectReloadWindow => IsReloading && !perfectAttemptUsed && ReloadProgress01 >= PerfectWindowMin && ReloadProgress01 <= PerfectWindowMax;
        /// <summary>True once this reload's single Perfect Reload attempt was spent (resets when a reload starts).</summary>
        public bool IsPerfectAttemptUsed => perfectAttemptUsed;
        /// <summary>Successful Perfect Reloads.</summary>
        public int PerfectReloadCount { get; private set; }

        /// <summary>Raised when the ammo value changes (HUD).</summary>
        public event Action<float> AmmoChanged;
        /// <summary>Raised when an attack was refused for lack of energy.</summary>
        public event Action<WeaponId> DryFired;
        /// <summary>Raised when a reload starts.</summary>
        public event Action ReloadStarted;
        /// <summary>Raised when a reload ends: filled to MaxAmmo, or cut short by SetAmmo / Refill.</summary>
        public event Action ReloadFinished;
        /// <summary>Raised after a successful Perfect Reload (after AmmoChanged and ReloadFinished).</summary>
        public event Action PerfectReloadTriggered;

        private void Awake()
        {
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (reloadAction.bindings.Count == 0) reloadAction.AddBinding("<Keyboard>/r");
            EnsureInitialized();
        }

        private void OnEnable() => reloadAction.Enable();
        private void OnDisable() => reloadAction.Disable();

        private bool IsDead => health != null && health.IsDead;

        private void Update()
        {
            EnsureInitialized();
            if (IsDead) return;
            float dt = Time.deltaTime;

            bool reloadPressed = Time.timeScale > 0f && reloadAction.WasPressedThisFrame();
            if (!IsReloading)
            {
                if (reloadPressed) TryStartReload();
            }
            // R again during a reload: one Perfect Reload attempt (not on the frame the reload itself started).
            else if (reloadPressed && Time.frameCount != reloadStartFrame) TryPerfectReload();

            if (IsReloading)
            {
                float duration = ReloadDuration;
                ReloadProgress01 = duration > 0f ? Mathf.Min(1f, ReloadProgress01 + dt / duration) : 1f;
                if (ReloadProgress01 >= 1f) { FinishReload(); return; }
                currentAmmo = Mathf.Lerp(reloadStartAmmo, maxAmmo, ReloadProgress01);
                AmmoChanged?.Invoke(currentAmmo);
                return;
            }

            if (currentAmmo >= maxAmmo) return;
            timeSinceLastSpend += dt;
            if (timeSinceLastSpend >= IdleReloadDelay && TryStartReload()) return;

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
        public bool CanAfford(WeaponId weapon) => Affordable(CostFor(weapon));

        /// <summary>True when the pool holds enough for this weapon's right-click skill.</summary>
        public bool CanAffordAltFire(WeaponId weapon) => Affordable(AltFireCostFor(weapon));

        // Free attacks are always affordable; anything with a cost is refused while reloading.
        private bool Affordable(float cost) => cost <= 0f || (!IsReloading && CurrentAmmo + 0.0001f >= cost);

        /// <summary>Spends the cost of one attack. Returns false (and raises DryFired) when there is not enough.</summary>
        public bool TryConsume(WeaponId weapon) => TrySpend(weapon, CostFor(weapon));

        /// <summary>Spends the cost of this weapon's right-click skill. Returns false (and raises DryFired) when there is not enough.</summary>
        public bool TryConsumeAltFire(WeaponId weapon) => TrySpend(weapon, AltFireCostFor(weapon));

        private bool TrySpend(WeaponId weapon, float cost)
        {
            EnsureInitialized();
            if (cost <= 0f) return true;
            if (IsReloading) return false; // no dry-fire click spam while the reload runs
            if (currentAmmo + 0.0001f < cost)
            {
                DryFireCount++;
                DryFired?.Invoke(weapon);
                TryStartReload();
                return false;
            }
            currentAmmo = Mathf.Max(0f, currentAmmo - cost);
            timeSinceLastSpend = 0f;
            AmmoChanged?.Invoke(currentAmmo);
            if (currentAmmo <= EmptyThreshold) TryStartReload();
            return true;
        }

        /// <summary>
        /// Starts a reload when not already reloading and the pool is not full: snapshots the current energy, which
        /// then fills smoothly to MaxAmmo over <see cref="ReloadDuration"/>. Returns true when a reload started.
        /// </summary>
        public bool TryStartReload()
        {
            EnsureInitialized();
            if (IsReloading || currentAmmo >= maxAmmo || IsDead) return false;
            IsReloading = true;
            ReloadProgress01 = 0f;
            reloadStartAmmo = currentAmmo;
            perfectAttemptUsed = false;
            reloadStartFrame = Time.frameCount;
            ReloadCount++;
            ReloadStarted?.Invoke();
            return true;
        }

        /// <summary>
        /// The once-per-reload Perfect Reload attempt. Inside [PerfectWindowMin, PerfectWindowMax] it fills the pool at
        /// once, grants PlayerStatusPresets.PerfectReload and raises AmmoChanged, ReloadFinished and
        /// PerfectReloadTriggered (returns true). Outside the window it only spends the attempt: the reload keeps running
        /// at its normal speed. Returns false when not reloading or the attempt was already used.
        /// </summary>
        public bool TryPerfectReload()
        {
            EnsureInitialized();
            if (!IsReloading || perfectAttemptUsed) return false;
            perfectAttemptUsed = true;
            if (ReloadProgress01 < PerfectWindowMin || ReloadProgress01 > PerfectWindowMax) return false;

            currentAmmo = maxAmmo;
            EndReload();
            PerfectReloadCount++;
            if (stats != null) stats.AddStatus(PlayerStatusPresets.PerfectReload);
            AmmoChanged?.Invoke(currentAmmo);
            ReloadFinished?.Invoke();
            PerfectReloadTriggered?.Invoke();
            return true;
        }

        private void FinishReload()
        {
            currentAmmo = maxAmmo;
            EndReload();
            AmmoChanged?.Invoke(currentAmmo);
            ReloadFinished?.Invoke();
        }

        private void EndReload()
        {
            IsReloading = false;
            ReloadProgress01 = 0f;
            timeSinceLastSpend = 0f;
        }

        /// <summary>
        /// Sets the pool (clamped 0..MaxAmmo), e.g. pickups, sector start or tests. Ends a running reload (raising
        /// ReloadFinished) and restarts the idle-reload timer.
        /// </summary>
        public void SetAmmo(float value)
        {
            EnsureInitialized();
            bool wasReloading = IsReloading;
            if (wasReloading) EndReload();
            timeSinceLastSpend = 0f;
            currentAmmo = Mathf.Clamp(value, 0f, maxAmmo);
            AmmoChanged?.Invoke(currentAmmo);
            if (wasReloading) ReloadFinished?.Invoke();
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
