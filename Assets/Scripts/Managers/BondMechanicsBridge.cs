using System;
using System.Reflection;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Cached reflection over CORE's Perfect Reload (PlayerEnergyAmmo.PerfectReloadTriggered / IsInPerfectReloadWindow)
    /// and COMBAT's Katana Deflect (TheBond.Combat.KatanaDeflectListener.Deflected), so the HUD compiles and runs before
    /// or after those land and wires itself live once they do. Each source may be a static or an instance event.
    /// Fallbacks: never in the perfect window, no events. The HUD listens to <see cref="PerfectReload"/> and
    /// <see cref="Deflect"/> only.
    /// </summary>
    public static class BondMechanicsBridge
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
        const string DeflectTypeName = "TheBond.Combat.KatanaDeflectListener";

        /// <summary>A perfect reload landed (+30% damage).</summary>
        public static event Action PerfectReload;
        /// <summary>A katana slash deflected enemy shots: where, and how many.</summary>
        public static event Action<Vector3, int> Deflect;

        // ------------------------------------------------------------------ Test seams
        /// <summary>Tests: forces the perfect reload window (null = read PlayerEnergyAmmo).</summary>
        public static bool? PerfectWindowOverride;
        public static void SimulatePerfectReload() => RaisePerfectReload();
        public static void SimulateDeflect(Vector3 position, int count = 1) => RaiseDeflect(position, count);
        public static void ClearOverrides() => PerfectWindowOverride = null;

        // ------------------------------------------------------------------ Resolution
        static bool resolved;
        static EventInfo perfectEvent, deflectEvent;
        static PropertyInfo windowProp;
        static Type deflectType;
        static bool staticBound;

        static readonly Action perfectHandler = RaisePerfectReload;
        static readonly Action<Vector3, int> deflectHandler = RaiseDeflect;

        static void RaisePerfectReload() => PerfectReload?.Invoke();
        static void RaiseDeflect(Vector3 position, int count) => Deflect?.Invoke(position, count);

        static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            Type ammo = typeof(PlayerEnergyAmmo);
            perfectEvent = ammo.GetEvent("PerfectReloadTriggered", Any);
            if (perfectEvent != null && perfectEvent.EventHandlerType != typeof(Action)) perfectEvent = null;
            windowProp = ammo.GetProperty("IsInPerfectReloadWindow", Any);
            if (windowProp != null && windowProp.PropertyType != typeof(bool)) windowProp = null;

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                deflectType = assembly.GetType(DeflectTypeName, false);
                if (deflectType != null) break;
            }
            deflectEvent = deflectType != null ? deflectType.GetEvent("Deflected", Any) : null;
            if (deflectEvent != null && deflectEvent.EventHandlerType != typeof(Action<Vector3, int>)) deflectEvent = null;
        }

        static bool IsStatic(EventInfo e) => e.GetAddMethod().IsStatic;

        /// <summary>True once CORE's Perfect Reload API was found.</summary>
        public static bool PerfectReloadLive { get { Resolve(); return perfectEvent != null; } }
        /// <summary>True once COMBAT's KatanaDeflectListener.Deflected was found.</summary>
        public static bool DeflectLive { get { Resolve(); return deflectEvent != null; } }

        /// <summary>Subscribes to the live sources: static events once, instance events on <paramref name="player"/>'s
        /// PlayerEnergyAmmo and every KatanaDeflectListener under it. Safe to call again for a new player.</summary>
        public static void Bind(GameObject player)
        {
            Resolve();
            if (!staticBound)
            {
                staticBound = true;
                if (perfectEvent != null && IsStatic(perfectEvent)) Swap(perfectEvent, null, perfectHandler);
                if (deflectEvent != null && IsStatic(deflectEvent)) Swap(deflectEvent, null, deflectHandler);
            }
            if (player == null) return;
            if (perfectEvent != null && !IsStatic(perfectEvent))
            {
                var ammo = player.GetComponent<PlayerEnergyAmmo>();
                if (ammo != null) Swap(perfectEvent, ammo, perfectHandler);
            }
            if (deflectEvent != null && !IsStatic(deflectEvent))
                foreach (Component listener in player.GetComponentsInChildren(deflectType, true))
                    Swap(deflectEvent, listener, deflectHandler);
        }

        /// <summary>Drops the instance subscriptions on <paramref name="player"/> (static ones stay for the play session).</summary>
        public static void Unbind(GameObject player)
        {
            if (!resolved || player == null) return;
            if (perfectEvent != null && !IsStatic(perfectEvent))
            {
                var ammo = player.GetComponent<PlayerEnergyAmmo>();
                if (ammo != null) Remove(perfectEvent, ammo, perfectHandler);
            }
            if (deflectEvent != null && !IsStatic(deflectEvent))
                foreach (Component listener in player.GetComponentsInChildren(deflectType, true))
                    Remove(deflectEvent, listener, deflectHandler);
        }

        /// <summary>True while the Soul Energy reload sits in CORE's perfect (gold) window; false when unknown.</summary>
        public static bool IsInPerfectReloadWindow(PlayerEnergyAmmo ammo)
        {
            if (PerfectWindowOverride.HasValue) return PerfectWindowOverride.Value;
            Resolve();
            if (windowProp == null) return false;
            bool isStatic = windowProp.GetGetMethod().IsStatic;
            if (!isStatic && ammo == null) return false;
            try { return (bool)windowProp.GetValue(isStatic ? null : ammo); }
            catch (Exception) { return false; }
        }

        // Remove first so a re-bind never doubles a handler.
        static void Swap(EventInfo e, object target, Delegate handler)
        {
            Remove(e, target, handler);
            try { e.AddEventHandler(target, handler); }
            catch (Exception ex) { Debug.LogWarning($"BondMechanicsBridge: could not subscribe to {e.Name}: {ex.Message}"); }
        }

        static void Remove(EventInfo e, object target, Delegate handler)
        {
            try { e.RemoveEventHandler(target, handler); }
            catch (Exception) { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlayModeStart()
        {
            PerfectReload = null;
            Deflect = null;
            PerfectWindowOverride = null;
            staticBound = false;
            resolved = false;
        }
    }
}
