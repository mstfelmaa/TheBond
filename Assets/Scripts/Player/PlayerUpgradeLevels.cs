using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// What each upgrade does at Lv 1 / 2 / 3. Level-taking helpers return the "off" value for level 0 (not owned).
    /// The parameterless helpers read the run's level (<see cref="PlayerUpgradeRun.GetLevel"/>), for COMBAT /
    /// Integration systems that have no PlayerStats (e.g. BondSynergy: Twin Beam, Resonance Capacitor, Tether Siphon).
    /// </summary>
    public static class PlayerUpgradeLevels
    {
        private static float Pick(int level, float off, float l1, float l2, float l3) =>
            level <= 0 ? off : level == 1 ? l1 : level == 2 ? l2 : l3;

        // ---------- Offense ----------
        /// <summary>RicochetRounds: wall bounces per bolt (1 / 2 / 3).</summary>
        public static int RicochetBounces(int level) => Mathf.Clamp(level, 0, PlayerUpgradeRun.MaxLevel);
        /// <summary>PiercingRail: extra targets per bolt (1 / 2 / 3).</summary>
        public static int PierceCount(int level) => Mathf.Clamp(level, 0, PlayerUpgradeRun.MaxLevel);
        /// <summary>OverclockedCadence fire-rate multiplier (+25% / +45% / +65%).</summary>
        public static float CadenceFireRate(int level) => Pick(level, 1f, 1.25f, 1.45f, 1.65f);
        /// <summary>VolatileImpact blast radius and damage scale (1.0x / 1.4x / 1.85x).</summary>
        public static float VolatileScale(int level) => Pick(level, 1f, 1f, 1.4f, 1.85f);

        // ---------- Mobility / defense ----------
        /// <summary>PhaseDash dash-cooldown multiplier (-30% / -45% / -55%).</summary>
        public static float PhaseDashCooldown(int level) => Pick(level, 1f, 0.7f, 0.55f, 0.45f);
        /// <summary>PhaseDash wake damage scale (1.0x / 1.45x / 1.9x).</summary>
        public static float PhaseWakeScale(int level) => Pick(level, 1f, 1f, 1.45f, 1.9f);
        /// <summary>KineticPlating max-health bonus (+30 / +65 / +105).</summary>
        public static float KineticPlatingBonus(int level) => Pick(level, 0f, 30f, 65f, 105f);
        /// <summary>AdrenalineLoop kill surge length (2 / 3 / 4 s).</summary>
        public static float AdrenalineDuration(int level) => Pick(level, 0f, 2f, 3f, 4f);
        /// <summary>AdrenalineLoop kill surge move-speed multiplier.</summary>
        public static float AdrenalineSpeed(int level) => Pick(level, 1f, 1.35f, 1.45f, 1.55f);

        // ---------- Partner / Bond ----------
        /// <summary>TwinBeam partner bonus multiplier by level.</summary>
        public static float TwinBeamMultiplier(int level) => Pick(level, 1f, 1f, 1.35f, 1.7f);
        /// <summary>ResonanceCapacitor Q (Bond Sync / Resonance Surge) radius multiplier by level.</summary>
        public static float ResonanceRadiusMultiplier(int level) => Pick(level, 1f, 1f, 1.2f, 1.4f);
        /// <summary>ResonanceCapacitor Bond Sync charge-rate multiplier by level (on top of Lv 1's own bonus).</summary>
        public static float ResonanceSyncRateMultiplier(int level) => Pick(level, 1f, 1f, 1.25f, 1.5f);
        /// <summary>TetherSiphon heal on a partner kill (8 / 13 / 19 HP).</summary>
        public static float TetherSiphonHeal(int level) => Pick(level, 0f, 8f, 13f, 19f);

        // ---------- Build-defining ----------
        /// <summary>FrostRounds chill length (2.0 / 2.5 / 3.0 s).</summary>
        public static float FrostDuration(int level) => Pick(level, 0f, 2f, 2.5f, 3f);
        /// <summary>FrostRounds slow fraction of NavMeshAgent.speed (20% / 32% / 45%).</summary>
        public static float FrostSlow(int level) => Pick(level, 0f, 0.2f, 0.32f, 0.45f);
        /// <summary>FrostRounds bonus damage multiplier against already-chilled targets (Lv 3 only: +10%).</summary>
        public static float FrostChilledBonus(int level) => level >= 3 ? 1.1f : 1f;
        /// <summary>VampiricEdge heal per melee hit (3 / 5 / 8 HP).</summary>
        public static float VampiricMeleeHeal(int level) => Pick(level, 0f, 3f, 5f, 8f);
        /// <summary>VampiricEdge heal per weapon kill (4 / 7 / 11 HP).</summary>
        public static float VampiricKillHeal(int level) => Pick(level, 0f, 4f, 7f, 11f);
        /// <summary>VampiricEdge internal heal cooldown (s), per heal kind.</summary>
        public const float VampiricHealCooldown = 0.5f;
        /// <summary>OverloadShield capacity (20 / 35 / 50).</summary>
        public static float OverloadShieldMax(int level) => Pick(level, 0f, 20f, 35f, 50f);
        /// <summary>OverloadShield recharges after this many seconds without taking damage.</summary>
        public const float OverloadShieldRechargeDelay = 5f;
        /// <summary>SoulMagnet Soul Energy regen multiplier (+25% / +45% / +70%).</summary>
        public static float SoulMagnetRegen(int level) => Pick(level, 1f, 1.25f, 1.45f, 1.7f);
        /// <summary>SoulMagnet pickup radius multiplier (1.35x / 1.7x / 2.1x).</summary>
        public static float SoulMagnetPickupRadius(int level) => Pick(level, 1f, 1.35f, 1.7f, 2.1f);
        /// <summary>SoulMagnet Bond gain multiplier (1.2x / 1.35x / 1.55x).</summary>
        public static float SoulMagnetBondGain(int level) => Pick(level, 1f, 1.2f, 1.35f, 1.55f);
        /// <summary>HeavyCaliber weapon damage multiplier (+18% / +34% / +52%).</summary>
        public static float HeavyCaliberDamage(int level) => Pick(level, 1f, 1.18f, 1.34f, 1.52f);
        /// <summary>HeavyCaliber knockback distance and stagger impulse multiplier.</summary>
        public static float HeavyCaliberImpact(int level) => Pick(level, 1f, 1.2f, 1.4f, 1.6f);

        // ---------- run-level helpers (no PlayerStats needed) ----------
        /// <summary>Twin Beam multiplier for the run's TwinBeam level (1 when not owned).</summary>
        public static float GetTwinBeamMultiplier() => TwinBeamMultiplier(PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.TwinBeam));
        /// <summary>Resonance Capacitor Q radius multiplier for the run's level (1 when not owned).</summary>
        public static float GetResonanceRadiusMultiplier() => ResonanceRadiusMultiplier(PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.ResonanceCapacitor));
        /// <summary>Resonance Capacitor Bond Sync charge multiplier for the run's level (1 when not owned).</summary>
        public static float GetResonanceSyncRateMultiplier() => ResonanceSyncRateMultiplier(PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.ResonanceCapacitor));
        /// <summary>Tether Siphon heal for the run's level (0 when not owned).</summary>
        public static float GetTetherSiphonHeal() => TetherSiphonHeal(PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.TetherSiphon));
        /// <summary>Soul Magnet pickup radius multiplier for the run (1 when not owned).</summary>
        public static float PickupRadiusMultiplier => SoulMagnetPickupRadius(PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.SoulMagnet));
        /// <summary>Soul Magnet Bond gain multiplier for the run (1 when not owned).</summary>
        public static float BondGainMultiplier => SoulMagnetBondGain(PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.SoulMagnet));

        /// <summary>
        /// The effect's multipliers at a level, for the catalog upgrades whose level changes a stat multiplier
        /// (OverclockedCadence fire rate, PhaseDash dash cooldown, KineticPlating max health, HeavyCaliber damage).
        /// Other effects are returned unchanged.
        /// </summary>
        public static StatusEffect Scale(StatusEffect e, int level)
        {
            if (level <= 0) return e;
            switch (e.Id)
            {
                case PlayerUpgradeRun.OverclockedCadence: e.FireRate = CadenceFireRate(level); break;
                case PlayerUpgradeRun.PhaseDash: e.DashCooldown = PhaseDashCooldown(level); break;
                case PlayerUpgradeRun.KineticPlating: e.MaxHealthBonus = KineticPlatingBonus(level); break;
                case PlayerUpgradeRun.HeavyCaliber: e.Damage = HeavyCaliberDamage(level); break;
            }
            return e;
        }
    }
}
