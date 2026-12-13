using System;
using UnityEngine;

namespace TheBond.Shared
{
    /// <summary>The operative's primary weapons. Values are persisted; do not renumber.</summary>
    public enum WeaponId { Handgun = 0, Shotgun = 1, MeleeBlade = 2 }

    /// <summary>
    /// Shared economy contract.
    /// RAM is run currency: plain static state, cleared by <see cref="ResetRun"/> and when Play Mode starts.
    /// CPU is meta currency, saved in PlayerPrefs, spent on permanent weapon unlocks.
    /// The equipped weapon is saved too. Handgun is always unlocked; Shotgun costs 3 CPU, MeleeBlade 4 CPU.
    /// Each weapon also has a saved level 1..5 (CPU upgrades); <see cref="GetWeaponPowerMultiplier"/> maps it to a
    /// damage multiplier where Lv 5 is the weapon's full serialized damage.
    /// No UI, scene or spawning logic lives here.
    /// </summary>
    public static class RunEconomy
    {
        public const int ShotgunCost = 3;
        public const int MeleeBladeCost = 4;

        private const string CpuKey = "TheBond.Economy.Cpu";
        private const string UnlockKeyPrefix = "TheBond.Economy.Unlocked.";
        private const string EquippedKey = "TheBond.Economy.Equipped";
        private const string LevelKeyPrefix = "TheBond.Economy.WeaponLevel.";

        /// <summary>Highest weapon level; Lv 5 deals the weapon's full (serialized) damage.</summary>
        public const int MaxWeaponLevel = 5;

        // Index = level - 1.
        private static readonly int[] UpgradeCosts = { 2, 3, 4, 5, 0 };
        private static readonly float[] PowerMultipliers = { 0.52f, 0.64f, 0.76f, 0.88f, 1.00f };

        private static int runRam;

        /// <summary>Raised with the new RAM total.</summary>
        public static event Action<int> RamChanged;
        /// <summary>Raised with the new CPU total.</summary>
        public static event Action<int> CpuChanged;
        /// <summary>Raised with the newly equipped weapon.</summary>
        public static event Action<WeaponId> WeaponChanged;
        /// <summary>Raised with the weapon and its new level (1..5).</summary>
        public static event Action<WeaponId, int> WeaponLevelChanged;

        // ---------- Run RAM ----------

        public static int RunRam => runRam;

        /// <summary>Adds RAM for this run. Non-positive amounts do nothing.</summary>
        public static void AddRam(int amount)
        {
            if (amount <= 0) return;
            runRam += amount;
            RamChanged?.Invoke(runRam);
        }

        /// <summary>Spends RAM if there is enough. Returns false (and spends nothing) otherwise.</summary>
        public static bool TrySpendRam(int amount)
        {
            if (amount < 0 || amount > runRam) return false;
            if (amount == 0) return true;
            runRam -= amount;
            RamChanged?.Invoke(runRam);
            return true;
        }

        /// <summary>Starts a fresh run: RAM back to 0. CPU, unlocks and loadout are kept.</summary>
        public static void ResetRun()
        {
            bool changed = runRam != 0;
            runRam = 0;
            if (changed) RamChanged?.Invoke(runRam);
        }

        // ---------- Meta CPU ----------

        public static int SavedCpu => Mathf.Max(0, PlayerPrefs.GetInt(CpuKey, 0));

        /// <summary>Adds CPU and saves it. Non-positive amounts do nothing.</summary>
        public static void AddCpu(int amount)
        {
            if (amount <= 0) return;
            SetCpu(SavedCpu + amount);
        }

        /// <summary>Spends saved CPU if there is enough. Returns false (and spends nothing) otherwise.</summary>
        public static bool TrySpendCpu(int amount)
        {
            int cpu = SavedCpu;
            if (amount < 0 || amount > cpu) return false;
            if (amount == 0) return true;
            SetCpu(cpu - amount);
            return true;
        }

        private static void SetCpu(int value)
        {
            PlayerPrefs.SetInt(CpuKey, Mathf.Max(0, value));
            PlayerPrefs.Save();
            CpuChanged?.Invoke(SavedCpu);
        }

        // ---------- Weapon unlocks and loadout ----------

        /// <summary>CPU cost to unlock a weapon (0 for the Handgun).</summary>
        public static int GetWeaponCost(WeaponId weapon)
        {
            switch (weapon)
            {
                case WeaponId.Shotgun: return ShotgunCost;
                case WeaponId.MeleeBlade: return MeleeBladeCost;
                default: return 0;
            }
        }

        public static bool IsWeaponUnlocked(WeaponId weapon)
        {
            if (weapon == WeaponId.Handgun) return true;
            if (!Enum.IsDefined(typeof(WeaponId), weapon)) return false;
            return PlayerPrefs.GetInt(UnlockKeyPrefix + weapon, 0) == 1;
        }

        /// <summary>
        /// Unlocks a weapon permanently by spending its CPU cost. Returns true if it is unlocked afterwards
        /// (already unlocked costs nothing); false if CPU is short.
        /// </summary>
        public static bool TryUnlockWeapon(WeaponId weapon)
        {
            if (!Enum.IsDefined(typeof(WeaponId), weapon)) return false;
            if (IsWeaponUnlocked(weapon)) return true;
            if (!TrySpendCpu(GetWeaponCost(weapon))) return false;
            PlayerPrefs.SetInt(UnlockKeyPrefix + weapon, 1);
            PlayerPrefs.Save();
            return true;
        }

        /// <summary>The saved equipped weapon; falls back to the Handgun if it is not unlocked.</summary>
        public static WeaponId EquippedWeapon
        {
            get
            {
                var w = (WeaponId)PlayerPrefs.GetInt(EquippedKey, (int)WeaponId.Handgun);
                return IsWeaponUnlocked(w) ? w : WeaponId.Handgun;
            }
        }

        /// <summary>Equips an unlocked weapon and saves the choice. Returns false for a locked weapon.</summary>
        public static bool TryEquipWeapon(WeaponId weapon)
        {
            if (!IsWeaponUnlocked(weapon)) return false;
            if (EquippedWeapon == weapon) return true;
            PlayerPrefs.SetInt(EquippedKey, (int)weapon);
            PlayerPrefs.Save();
            WeaponChanged?.Invoke(weapon);
            return true;
        }

        // ---------- Weapon levels ----------

        /// <summary>The saved level of a weapon, 1..<see cref="MaxWeaponLevel"/> (1 when never upgraded or invalid).</summary>
        public static int GetWeaponLevel(WeaponId weapon)
        {
            if (!Enum.IsDefined(typeof(WeaponId), weapon)) return 1;
            return Mathf.Clamp(PlayerPrefs.GetInt(LevelKeyPrefix + weapon, 1), 1, MaxWeaponLevel);
        }

        /// <summary>CPU cost of the next level (Lv1->2: 2, 2->3: 3, 3->4: 4, 4->5: 5); 0 at max level.</summary>
        public static int GetWeaponUpgradeCost(WeaponId weapon) => UpgradeCosts[GetWeaponLevel(weapon) - 1];

        /// <summary>
        /// Buys the next level: fails for an invalid or locked weapon, at max level, or with too little CPU.
        /// Otherwise spends the CPU, saves the new level, raises <see cref="WeaponLevelChanged"/> and returns true.
        /// </summary>
        public static bool TryUpgradeWeapon(WeaponId weapon)
        {
            if (!Enum.IsDefined(typeof(WeaponId), weapon) || !IsWeaponUnlocked(weapon)) return false;
            int level = GetWeaponLevel(weapon);
            if (level >= MaxWeaponLevel) return false;
            if (!TrySpendCpu(GetWeaponUpgradeCost(weapon))) return false;
            SaveWeaponLevel(weapon, level + 1);
            return true;
        }

        /// <summary>Damage multiplier for the weapon's level: Lv1 0.52, Lv2 0.64, Lv3 0.76, Lv4 0.88, Lv5 1.00.</summary>
        public static float GetWeaponPowerMultiplier(WeaponId weapon) => PowerMultipliers[GetWeaponLevel(weapon) - 1];

        /// <summary>Tests: sets a weapon's level (clamped 1..5), saves it and raises <see cref="WeaponLevelChanged"/>.</summary>
        public static void SetWeaponLevelForTests(WeaponId weapon, int level)
        {
            if (!Enum.IsDefined(typeof(WeaponId), weapon)) return;
            SaveWeaponLevel(weapon, Mathf.Clamp(level, 1, MaxWeaponLevel));
        }

        private static void SaveWeaponLevel(WeaponId weapon, int level)
        {
            PlayerPrefs.SetInt(LevelKeyPrefix + weapon, level);
            PlayerPrefs.Save();
            WeaponLevelChanged?.Invoke(weapon, level);
        }

        /// <summary>Tests: clears RAM, saved CPU, unlocks, weapon levels (back to 1) and the loadout (Handgun equipped). Raises no events.</summary>
        public static void ResetMetaForTests()
        {
            runRam = 0;
            PlayerPrefs.DeleteKey(CpuKey);
            PlayerPrefs.DeleteKey(EquippedKey);
            foreach (WeaponId w in Enum.GetValues(typeof(WeaponId)))
            {
                PlayerPrefs.DeleteKey(UnlockKeyPrefix + w);
                PlayerPrefs.DeleteKey(LevelKeyPrefix + w);
            }
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayModeStart()
        {
            runRam = 0;
            RamChanged = null;
            CpuChanged = null;
            WeaponChanged = null;
            WeaponLevelChanged = null;
        }
    }
}
