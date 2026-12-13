using System;
using System.Collections.Generic;
using System.Reflection;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Cached reflection over CORE's weapon-level, reload and Overload Shield APIs, so Integration compiles and runs
    /// before or after CORE's changes merge. Every member has a safe fallback when CORE's API is absent:
    /// weapon level 1 of 5, upgrade cost 0, no upgrade, power x1, never reloading, no shield.
    /// </summary>
    public static class WeaponAndReloadBridge
    {
        const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;
        const BindingFlags Instance = BindingFlags.Public | BindingFlags.Instance;
        public const int FallbackMaxWeaponLevel = 5;

        // ------------------------------------------------------------------ Test seams
        /// <summary>Tests: forces the reload state (null = read PlayerEnergyAmmo).</summary>
        public static bool? ReloadOverride;
        /// <summary>Tests: reload progress used while <see cref="ReloadOverride"/> is true.</summary>
        public static float ReloadProgressOverride;
        /// <summary>Tests: forces the operative shield (current, max); null = read the player's components.</summary>
        public static Vector2? ShieldOverride;

        public static void ClearOverrides()
        {
            ReloadOverride = null;
            ReloadProgressOverride = 0f;
            ShieldOverride = null;
        }

        // ------------------------------------------------------------------ RunEconomy weapon levels
        static bool economyResolved;
        static Func<int> maxLevelGetter;
        static MethodInfo getLevel, getCost, tryUpgrade, getPower;

        static void ResolveEconomy()
        {
            if (economyResolved) return;
            economyResolved = true;
            Type t = typeof(RunEconomy);
            maxLevelGetter = IntMember(t, "MaxWeaponLevel");
            getLevel = WeaponMethod(t, "GetWeaponLevel", typeof(int));
            getCost = WeaponMethod(t, "GetWeaponUpgradeCost", typeof(int));
            tryUpgrade = WeaponMethod(t, "TryUpgradeWeapon", typeof(bool));
            getPower = WeaponMethod(t, "GetWeaponPowerMultiplier", typeof(float));
        }

        static Func<int> IntMember(Type t, string name)
        {
            FieldInfo f = t.GetField(name, Static);
            if (f != null && f.FieldType == typeof(int))
            {
                if (f.IsLiteral) { int v = (int)f.GetRawConstantValue(); return () => v; }
                return () => (int)f.GetValue(null);
            }
            PropertyInfo p = t.GetProperty(name, Static);
            if (p != null && p.PropertyType == typeof(int) && p.GetGetMethod() != null) return () => (int)p.GetValue(null);
            return null;
        }

        static MethodInfo WeaponMethod(Type t, string name, Type returns)
        {
            MethodInfo m = t.GetMethod(name, Static, null, new[] { typeof(WeaponId) }, null);
            return m != null && m.ReturnType == returns ? m : null;
        }

        /// <summary>True once CORE's GetWeaponLevel and TryUpgradeWeapon exist.</summary>
        public static bool HasWeaponLevels { get { ResolveEconomy(); return getLevel != null && tryUpgrade != null; } }

        public static int MaxWeaponLevel
        {
            get
            {
                ResolveEconomy();
                return maxLevelGetter != null ? Mathf.Max(1, maxLevelGetter()) : FallbackMaxWeaponLevel;
            }
        }

        public static int GetWeaponLevel(WeaponId weapon)
        {
            ResolveEconomy();
            return getLevel != null ? Mathf.Clamp((int)getLevel.Invoke(null, new object[] { weapon }), 1, MaxWeaponLevel) : 1;
        }

        public static int GetWeaponUpgradeCost(WeaponId weapon)
        {
            ResolveEconomy();
            return getCost != null ? Mathf.Max(0, (int)getCost.Invoke(null, new object[] { weapon })) : 0;
        }

        public static bool TryUpgradeWeapon(WeaponId weapon)
        {
            ResolveEconomy();
            return tryUpgrade != null && (bool)tryUpgrade.Invoke(null, new object[] { weapon });
        }

        public static float GetWeaponPowerMultiplier(WeaponId weapon)
        {
            ResolveEconomy();
            return getPower != null ? (float)getPower.Invoke(null, new object[] { weapon }) : 1f;
        }

        public static bool IsWeaponMaxed(WeaponId weapon) => GetWeaponLevel(weapon) >= MaxWeaponLevel;

        /// <summary>Armory power readout: 52% at Lv.1 rising evenly to 100% at the max level.</summary>
        public static int PowerPercent(int level)
        {
            int max = MaxWeaponLevel;
            if (max <= 1) return 100;
            float t = Mathf.Clamp01((level - 1f) / (max - 1f));
            return Mathf.RoundToInt(Mathf.Lerp(52f, 100f, t));
        }

        /// <summary>Display name used by the armory and the HUD level readouts.</summary>
        public static string WeaponName(WeaponId weapon) => weapon switch
        {
            WeaponId.Shotgun => "SHOTGUN",
            WeaponId.MeleeBlade => "MELEE BLADE",
            _ => "PISTOL",
        };

        /// <summary>"PISTOL · LV.1" / "MELEE BLADE · LV.5".</summary>
        public static string LevelLabel(WeaponId weapon) => $"{WeaponName(weapon)} · LV.{GetWeaponLevel(weapon)}";

        // ------------------------------------------------------------------ PlayerEnergyAmmo reload
        static bool reloadResolved;
        static PropertyInfo isReloading, reloadProgress;

        static void ResolveReload()
        {
            if (reloadResolved) return;
            reloadResolved = true;
            Type t = typeof(PlayerEnergyAmmo);
            isReloading = t.GetProperty("IsReloading", Instance);
            if (isReloading != null && isReloading.PropertyType != typeof(bool)) isReloading = null;
            reloadProgress = t.GetProperty("ReloadProgress01", Instance);
            if (reloadProgress != null && reloadProgress.PropertyType != typeof(float)) reloadProgress = null;
        }

        public static bool HasReload { get { ResolveReload(); return isReloading != null; } }

        public static bool IsReloading(PlayerEnergyAmmo ammo)
        {
            if (ReloadOverride.HasValue) return ReloadOverride.Value;
            ResolveReload();
            return ammo != null && isReloading != null && (bool)isReloading.GetValue(ammo);
        }

        public static float ReloadProgress01(PlayerEnergyAmmo ammo)
        {
            if (ReloadOverride.HasValue) return Mathf.Clamp01(ReloadProgressOverride);
            ResolveReload();
            return ammo != null && reloadProgress != null ? Mathf.Clamp01((float)reloadProgress.GetValue(ammo)) : 0f;
        }

        // ------------------------------------------------------------------ Overload Shield
        static readonly Dictionary<Type, (PropertyInfo current, PropertyInfo max)> shieldTypes = new Dictionary<Type, (PropertyInfo, PropertyInfo)>();

        /// <summary>Overload Shield (current, max) from the first player component exposing CurrentShield and MaxShield;
        /// (0, 0) when none does.</summary>
        public static Vector2 Shield(GameObject player)
        {
            if (ShieldOverride.HasValue) return ShieldOverride.Value;
            if (player == null) return Vector2.zero;
            foreach (MonoBehaviour component in player.GetComponents<MonoBehaviour>())
            {
                if (component == null) continue;
                Type t = component.GetType();
                if (!shieldTypes.TryGetValue(t, out var props))
                {
                    PropertyInfo c = t.GetProperty("CurrentShield", Instance), m = t.GetProperty("MaxShield", Instance);
                    props = c != null && m != null && c.PropertyType == typeof(float) && m.PropertyType == typeof(float) ? (c, m) : (null, null);
                    shieldTypes[t] = props;
                }
                if (props.current == null) continue;
                return new Vector2((float)props.current.GetValue(component), (float)props.max.GetValue(component));
            }
            return Vector2.zero;
        }
    }
}
