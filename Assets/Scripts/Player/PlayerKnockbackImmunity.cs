using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Duck-typed knockback immunity: a target is immune when any MonoBehaviour on it or a parent exposes a public
    /// instance <c>bool IsKnockbackImmune { get; }</c> that returns true (e.g. COMBAT's bosses or anchored enemies),
    /// so Player needs no Combat dependency. The getter lookup is cached per Type as a typed delegate and the
    /// component scan reuses one buffer, so a check allocates nothing after a type's first lookup.
    /// </summary>
    public static class PlayerKnockbackImmunity
    {
        public const string PropertyName = "IsKnockbackImmune";

        private static readonly Dictionary<Type, Func<MonoBehaviour, bool>> getters = new Dictionary<Type, Func<MonoBehaviour, bool>>();
        private static readonly List<MonoBehaviour> buffer = new List<MonoBehaviour>(16);
        private static readonly MethodInfo bindMethod =
            typeof(PlayerKnockbackImmunity).GetMethod(nameof(Bind), BindingFlags.NonPublic | BindingFlags.Static);

        /// <summary>True when the target (or a parent) reports IsKnockbackImmune == true.</summary>
        public static bool IsImmune(Component target)
        {
            if (target == null) return false;
            buffer.Clear();
            target.GetComponentsInParent(false, buffer);
            bool immune = false;
            for (int i = 0; i < buffer.Count && !immune; i++)
            {
                MonoBehaviour mb = buffer[i];
                if (mb == null) continue;
                Func<MonoBehaviour, bool> getter = GetterFor(mb.GetType());
                immune = getter != null && getter(mb);
            }
            buffer.Clear();
            return immune;
        }

        private static Func<MonoBehaviour, bool> GetterFor(Type type)
        {
            if (getters.TryGetValue(type, out Func<MonoBehaviour, bool> cached)) return cached;
            Func<MonoBehaviour, bool> getter = null;
            PropertyInfo prop = type.GetProperty(PropertyName, BindingFlags.Public | BindingFlags.Instance);
            MethodInfo get = prop != null && prop.PropertyType == typeof(bool) ? prop.GetGetMethod() : null;
            if (get != null && get.GetParameters().Length == 0)
                getter = (Func<MonoBehaviour, bool>)bindMethod.MakeGenericMethod(type).Invoke(null, new object[] { get });
            getters[type] = getter; // null = "this type never makes a target immune"
            return getter;
        }

        // Open-instance delegate typed to T: calling it neither boxes nor reflects.
        private static Func<MonoBehaviour, bool> Bind<T>(MethodInfo getter) where T : MonoBehaviour
        {
            var typed = (Func<T, bool>)Delegate.CreateDelegate(typeof(Func<T, bool>), getter);
            return mb => typed((T)mb);
        }
    }
}
