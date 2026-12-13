using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Run-scoped upgrades that survive sector scene loads (Sector 1 -> 2 -> 3). Every PlayerStats applies them
    /// in Awake. Call <see cref="Reset"/> when a new run starts (title screen, restart from Sector 1, tests).
    /// Plain static state, also cleared when Play Mode starts so nothing leaks between editor sessions.
    /// Each upgrade has a level 1..<see cref="MaxLevel"/>: adding an owned upgrade again levels it up (capped at
    /// MaxLevel); <see cref="PlayerUpgradeLevels"/> holds what each level does.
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
        // Build-defining upgrades
        public const string FrostRounds = "FrostRounds";
        public const string VampiricEdge = "VampiricEdge";
        public const string OverloadShield = "OverloadShield";
        public const string SoulMagnet = "SoulMagnet";
        public const string HeavyCaliber = "HeavyCaliber";

        /// <summary>Highest upgrade level.</summary>
        public const int MaxLevel = 3;

        private static readonly List<StatusEffect> upgrades = new List<StatusEffect>();
        private static readonly Dictionary<string, int> levels = new Dictionary<string, int>();

        // Sector checkpoint: a deep copy of upgrades + levels taken on sector entry, restored on death in that sector.
        private static readonly List<StatusEffect> checkpointUpgrades = new List<StatusEffect>();
        private static readonly Dictionary<string, int> checkpointLevels = new Dictionary<string, int>();
        private static bool hasCheckpoint;

        /// <summary>Raised after any change to the run's upgrade list.</summary>
        public static event Action Changed;

        public static IReadOnlyList<StatusEffect> Upgrades => upgrades;
        public static int Count => upgrades.Count;

        /// <summary>
        /// Adds a run upgrade at level 1, or, when its Id is already owned, raises its level by one (capped at
        /// <see cref="MaxLevel"/>) and keeps the new definition. Raises Changed either way. Durations are ignored: run
        /// upgrades are permanent for the run.
        /// </summary>
        public static void Add(StatusEffect upgrade)
        {
            if (string.IsNullOrEmpty(upgrade.Id)) throw new ArgumentException("Upgrade needs an Id", nameof(upgrade));
            upgrade.Duration = 0f;
            int i = upgrades.FindIndex(u => u.Id == upgrade.Id);
            if (i >= 0)
            {
                upgrades[i] = upgrade;
                levels[upgrade.Id] = Mathf.Min(MaxLevel, GetLevel(upgrade.Id) + 1);
            }
            else
            {
                upgrades.Add(upgrade);
                levels[upgrade.Id] = 1;
            }
            Changed?.Invoke();
        }

        public static bool Remove(string id)
        {
            int removed = upgrades.RemoveAll(u => u.Id == id);
            if (id != null) levels.Remove(id);
            if (removed > 0) Changed?.Invoke();
            return removed > 0;
        }

        /// <summary>Level of an upgrade: 0 when not owned, else 1..<see cref="MaxLevel"/>.</summary>
        public static int GetLevel(string id)
        {
            if (string.IsNullOrEmpty(id) || !Contains(id)) return 0;
            return levels.TryGetValue(id, out int l) ? Mathf.Clamp(l, 1, MaxLevel) : 1;
        }

        /// <summary>True when the upgrade is owned at <see cref="MaxLevel"/>.</summary>
        public static bool IsMaxed(string id) => GetLevel(id) >= MaxLevel;

        /// <summary>
        /// Sets an upgrade's level, clamped to 0..<see cref="MaxLevel"/>. 0 removes it; a level on an upgrade that is
        /// not owned adds its catalog definition (or a bare one when the Id is not in the catalog). Raises Changed.
        /// </summary>
        public static void SetLevel(string id, int level)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Upgrade needs an Id", nameof(id));
            level = Mathf.Clamp(level, 0, MaxLevel);
            if (level == 0) { Remove(id); return; }
            if (!Contains(id))
            {
                if (!PlayerStatusPresets.TryGet(id, out StatusEffect e)) e = new StatusEffect(id, id, false, Color.white);
                e.Duration = 0f;
                upgrades.Add(e);
            }
            levels[id] = level;
            Changed?.Invoke();
        }

        public static bool Contains(string id) => upgrades.Exists(u => u.Id == id);

        /// <summary>True after <see cref="SaveSectorCheckpoint"/> until <see cref="Reset"/> or Play Mode start.</summary>
        public static bool HasSectorCheckpoint => hasCheckpoint;

        /// <summary>
        /// Snapshots the owned upgrades and their exact levels (call on sector entry). Replaces any earlier checkpoint.
        /// </summary>
        public static void SaveSectorCheckpoint()
        {
            checkpointUpgrades.Clear();
            checkpointUpgrades.AddRange(upgrades); // StatusEffect is a struct: values are copied.
            checkpointLevels.Clear();
            foreach (var u in upgrades) checkpointLevels[u.Id] = GetLevel(u.Id);
            hasCheckpoint = true;
        }

        /// <summary>
        /// Rolls upgrades and levels back to the last <see cref="SaveSectorCheckpoint"/>: upgrades gained since are
        /// removed and level-ups since are undone. The checkpoint is kept, so repeated deaths in the same sector restore
        /// the same state. Does nothing without a checkpoint. Raises Changed only when the state actually changed.
        /// </summary>
        public static void RestoreSectorCheckpoint()
        {
            if (!hasCheckpoint) return;
            bool differs = !MatchesCheckpoint();
            upgrades.Clear();
            upgrades.AddRange(checkpointUpgrades);
            levels.Clear();
            foreach (var kv in checkpointLevels) levels[kv.Key] = kv.Value;
            if (differs) Changed?.Invoke();
        }

        private static bool MatchesCheckpoint()
        {
            if (upgrades.Count != checkpointUpgrades.Count) return false;
            for (int i = 0; i < upgrades.Count; i++)
            {
                if (!EqualityComparer<StatusEffect>.Default.Equals(upgrades[i], checkpointUpgrades[i])) return false;
                string id = upgrades[i].Id;
                if (!checkpointLevels.TryGetValue(id, out int saved) || GetLevel(id) != saved) return false;
            }
            return true;
        }

        private static void ClearCheckpoint()
        {
            checkpointUpgrades.Clear();
            checkpointLevels.Clear();
            hasCheckpoint = false;
        }

        /// <summary>Starts a fresh run with no upgrades and no sector checkpoint.</summary>
        public static void Reset()
        {
            bool had = upgrades.Count > 0;
            upgrades.Clear();
            levels.Clear();
            ClearCheckpoint();
            if (had) Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayModeStart()
        {
            upgrades.Clear();
            levels.Clear();
            ClearCheckpoint();
            Changed = null;
        }
    }
}
