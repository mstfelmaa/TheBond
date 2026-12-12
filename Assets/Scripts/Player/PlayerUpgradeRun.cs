using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Run-scoped upgrades that survive sector scene loads (Sector 1 -> 2 -> 3). Every PlayerStats applies them
    /// in Awake. Call <see cref="Reset"/> when a new run starts (title screen, restart from Sector 1, tests).
    /// Plain static state, also cleared when Play Mode starts so nothing leaks between editor sessions.
    /// </summary>
    public static class PlayerUpgradeRun
    {
        // Catalog Ids. Player effects query PlayerStats.HasStatus(id); COMBAT/Integration may query Contains(id).
        public const string RicochetRounds = "RicochetRounds";
        public const string PiercingRail = "PiercingRail";
        public const string OverclockedCadence = "OverclockedCadence";
        public const string VolatileImpact = "VolatileImpact";
        public const string PhaseDash = "PhaseDash";
        public const string KineticPlating = "KineticPlating";
        public const string AdrenalineLoop = "AdrenalineLoop";
        public const string TwinBeam = "TwinBeam";
        public const string ResonanceCapacitor = "ResonanceCapacitor";
        public const string TetherSiphon = "TetherSiphon";

        private static readonly List<StatusEffect> upgrades = new List<StatusEffect>();

        /// <summary>Raised after any change to the run's upgrade list.</summary>
        public static event Action Changed;

        public static IReadOnlyList<StatusEffect> Upgrades => upgrades;
        public static int Count => upgrades.Count;

        /// <summary>Adds (or replaces by Id) a run upgrade. Durations are ignored: run upgrades are permanent for the run.</summary>
        public static void Add(StatusEffect upgrade)
        {
            if (string.IsNullOrEmpty(upgrade.Id)) throw new ArgumentException("Upgrade needs an Id", nameof(upgrade));
            upgrade.Duration = 0f;
            int i = upgrades.FindIndex(u => u.Id == upgrade.Id);
            if (i >= 0) upgrades[i] = upgrade; else upgrades.Add(upgrade);
            Changed?.Invoke();
        }

        public static bool Remove(string id)
        {
            int removed = upgrades.RemoveAll(u => u.Id == id);
            if (removed > 0) Changed?.Invoke();
            return removed > 0;
        }

        public static bool Contains(string id) => upgrades.Exists(u => u.Id == id);

        /// <summary>Starts a fresh run with no upgrades.</summary>
        public static void Reset()
        {
            bool had = upgrades.Count > 0;
            upgrades.Clear();
            if (had) Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayModeStart()
        {
            upgrades.Clear();
            Changed = null;
        }
    }
}
