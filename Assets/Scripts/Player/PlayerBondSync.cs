using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>Bond tier as seen by Bond Sync. Thresholds mirror the run's Bond tiers (Low &lt; 35 &lt;= Mid &lt; 65 &lt;= High).</summary>
    public enum BondSyncTier { Low, Mid, High }

    /// <summary>
    /// Q "Bond Sync": charges from player hits and kills (BondSyncCharge01). At full charge, Q fires SyncTriggered and
    /// a temporary Operative overdrive status. Integration calls ApplyBondTier(bondValue):
    /// High Bond adds a healing pulse to the sync; Low Bond swaps the overdrive for "Cold Protocol" (stronger solo damage).
    /// </summary>
    public class PlayerBondSync : MonoBehaviour
    {
        public const int LowBelow = 35;
        public const int HighFrom = 65;

        [Header("References")]
        [SerializeField] private PlayerCombatEvents combat;
        [SerializeField] private PlayerStats stats;
        [SerializeField] private Health health;

        [Header("Charge")]
        [SerializeField, Min(0f)] private float chargePerHit = 0.025f;
        [SerializeField, Min(0f)] private float chargePerKill = 0.12f;

        [Header("Sync")]
        [Tooltip("Healing pulse at High Bond (Health.TryHeal).")]
        [SerializeField, Min(0f)] private float highBondHeal = 30f;
        [SerializeField, Min(0f)] private float pulseRadius = 3.2f;
        [SerializeField] private Material pulseMaterial;
        [SerializeField] private Color pulseColor = new Color(0.8f, 4.5f, 5.5f, 1f);
        [SerializeField] private Color coldColor = new Color(6f, 3.2f, 0.9f, 1f);

        [SerializeField] private InputAction syncAction = new InputAction("BondSync", InputActionType.Button, "<Keyboard>/q");

        private float charge;
        private float overdriveRemaining;

        /// <summary>0..1; Q works at 1.</summary>
        public float BondSyncCharge01 => charge;
        public bool IsSyncReady => charge >= 1f && (health == null || !health.IsDead);
        public bool IsOverdriveActive => overdriveRemaining > 0f;
        public float OverdriveRemaining => overdriveRemaining;
        public BondSyncTier Tier { get; private set; } = BondSyncTier.Mid;
        public int BondValue { get; private set; } = 50;
        public int SyncCount { get; private set; }
        /// <summary>The status the next sync applies for the current tier.</summary>
        public StatusEffect OverdriveStatus => Tier == BondSyncTier.Low ? PlayerStatusPresets.ColdProtocol : PlayerStatusPresets.SyncOverdrive;

        /// <summary>Raised when Q fires a sync, with the tier it fired at.</summary>
        public event Action<BondSyncTier> SyncTriggered;
        /// <summary>Raised when the charge changes (HUD).</summary>
        public event Action<float> ChargeChanged;

        private void Awake()
        {
            if (combat == null) combat = GetComponent<PlayerCombatEvents>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (health == null) health = GetComponent<Health>();
            if (syncAction.bindings.Count == 0) syncAction.AddBinding("<Keyboard>/q");
        }

        private void OnEnable()
        {
            syncAction.Enable();
            if (combat != null) { combat.HitLanded += HandleHit; combat.Killed += HandleKill; }
        }

        private void OnDisable()
        {
            syncAction.Disable();
            if (combat != null) { combat.HitLanded -= HandleHit; combat.Killed -= HandleKill; }
        }

        private void Update()
        {
            if (overdriveRemaining > 0f) overdriveRemaining = Mathf.Max(0f, overdriveRemaining - Time.deltaTime);
            if (syncAction.WasPressedThisFrame()) TryTriggerSync();
        }

        /// <summary>Integration: sets the Bond value (0-100) that shapes the next sync.</summary>
        public void ApplyBondTier(int bondValue)
        {
            BondValue = Mathf.Clamp(bondValue, 0, 100);
            Tier = BondValue < LowBelow ? BondSyncTier.Low : BondValue < HighFrom ? BondSyncTier.Mid : BondSyncTier.High;
        }

        /// <summary>Resonance Capacitor level scaling for charge gain (Lv 2 x1.25, Lv 3 x1.5; Lv 1 and none = 1).</summary>
        public float ChargeRateMultiplier => PlayerUpgradeLevels.ResonanceSyncRateMultiplier(ResonanceLevel);
        /// <summary>Resonance Capacitor level scaling for the Q pulse radius (Lv 2 x1.2, Lv 3 x1.4).</summary>
        public float PulseRadius => pulseRadius * PlayerUpgradeLevels.ResonanceRadiusMultiplier(ResonanceLevel);
        private int ResonanceLevel => stats != null ? stats.LevelOf(PlayerUpgradeRun.ResonanceCapacitor) : PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.ResonanceCapacitor);

        /// <summary>Adds charge (0..1 scale), e.g. from partner kills, times <see cref="ChargeRateMultiplier"/>. Clamped to 1.</summary>
        public void AddCharge(float amount)
        {
            if (!(amount > 0f) || charge >= 1f) return;
            charge = Mathf.Min(1f, charge + amount * ChargeRateMultiplier);
            ChargeChanged?.Invoke(charge);
        }

        /// <summary>Fires the sync at full charge. Returns false if not ready.</summary>
        public bool TryTriggerSync()
        {
            if (!IsSyncReady) return false;
            charge = 0f;
            ChargeChanged?.Invoke(charge);
            SyncCount++;

            StatusEffect status = OverdriveStatus;
            overdriveRemaining = status.Duration;
            if (stats != null) stats.AddStatus(status);

            bool high = Tier == BondSyncTier.High;
            if (high && health != null) health.TryHeal(highBondHeal);
            PlayerVfx.Ring("VFX_BondSyncPulse", pulseMaterial, Tier == BondSyncTier.Low ? coldColor : pulseColor,
                transform.position, PulseRadius, high ? 0.22f : 0.14f, 0.45f);

            SyncTriggered?.Invoke(Tier);
            return true;
        }

        private void HandleHit(Health _, float __, Vector3 ___, PlayerDamageSource ____) => AddCharge(chargePerHit);
        private void HandleKill(Health _, Vector3 __, PlayerDamageSource ___) => AddCharge(chargePerKill);
    }
}
