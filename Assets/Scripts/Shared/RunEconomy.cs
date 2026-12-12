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
    /// No UI, scene or spawning logic lives here.
    /// </summary>
    public static class RunEconomy
    {
        public const int ShotgunCost = 3;
        public const int MeleeBladeCost = 4;

        private const string CpuKey = "TheBond.Economy.Cpu";
        private const string UnlockKeyPrefix = "TheBond.Economy.Unlocked.";
        private const string EquippedKey = "TheBond.Economy.Equipped";

        private static int runRam;

        /// <summary>Raised with the new RAM total.</summary>
        public static event Action<int> RamChanged;
        /// <summary>Raised with the new CPU total.</summary>
        public static event Action<int> CpuChanged;
        /// <summary>Raised with the newly equipped weapon.</summary>
        public static event Action<WeaponId> WeaponChanged;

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

        /// <summary>Tests: clears RAM, saved CPU, unlocks and the loadout (Handgun equipped). Raises no events.</summary>
        public static void ResetMetaForTests()
        {
            runRam = 0;
            PlayerPrefs.DeleteKey(CpuKey);
            PlayerPrefs.DeleteKey(EquippedKey);
            foreach (WeaponId w in Enum.GetValues(typeof(WeaponId))) PlayerPrefs.DeleteKey(UnlockKeyPrefix + w);
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayModeStart()
        {
            runRam = 0;
            RamChanged = null;
            CpuChanged = null;
            WeaponChanged = null;
        }
    }
}
