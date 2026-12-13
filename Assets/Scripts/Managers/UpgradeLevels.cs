using System;
using System.Reflection;
using TheBond.Player;

namespace TheBond.Managers
{
    /// <summary>
    /// Buff tiers (Lv.1 – Lv.3) read from CORE's PlayerUpgradeRun.GetLevel(string) / MaxLevel through a cached
    /// reflection lookup, so this compiles before CORE's tier change merges. Until then a run upgrade is Lv.1 when owned
    /// (PlayerUpgradeRun.Contains) and Lv.0 otherwise, and the cap is <see cref="FallbackMaxLevel"/>.
    /// </summary>
    public static class UpgradeLevels
    {
        public const int FallbackMaxLevel = 3;

        static bool resolved;
        static Func<string, int> getLevel;
        static int maxLevel = FallbackMaxLevel;

        /// <summary>True once CORE's GetLevel was found (tiers come from CORE, not the Contains fallback).</summary>
        public static bool UsingCoreLevels { get { Resolve(); return getLevel != null; } }

        public static int MaxLevel { get { Resolve(); return maxLevel; } }

        /// <summary>Current tier of run upgrade <paramref name="id"/>: 0 (not owned) to <see cref="MaxLevel"/>.</summary>
        public static int LevelOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            Resolve();
            if (getLevel != null)
            {
                try { return Math.Max(0, Math.Min(maxLevel, getLevel(id))); }
                catch (Exception) { getLevel = null; }   // a broken signature falls back for the rest of the session
            }
            return PlayerUpgradeRun.Contains(id) ? 1 : 0;
        }

        public static bool IsMaxed(string id) => LevelOf(id) >= MaxLevel;

        /// <summary>The tier a pick would install: Lv.1 for a new card, else the next tier (capped).</summary>
        public static int NextLevel(string id) => Math.Min(MaxLevel, LevelOf(id) + 1);

        static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            Type run = typeof(PlayerUpgradeRun);
            MethodInfo method = run.GetMethod("GetLevel", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (method != null && method.ReturnType == typeof(int))
                getLevel = (Func<string, int>)Delegate.CreateDelegate(typeof(Func<string, int>), method);

            object max = null;
            FieldInfo field = run.GetField("MaxLevel", BindingFlags.Public | BindingFlags.Static);
            if (field != null) max = field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null);
            else
            {
                PropertyInfo property = run.GetProperty("MaxLevel", BindingFlags.Public | BindingFlags.Static);
                if (property != null) max = property.GetValue(null);
            }
            if (max is int value && value > 0) maxLevel = value;
        }
    }
}
