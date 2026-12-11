using System;
using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Allocation-free nearest-target query. Uses colliders plus component checks
    /// (no tags, layers or global registries), so callers decide what a valid target is.
    /// </summary>
    public static class CombatTargeting
    {
        /// <summary>
        /// Returns the nearest component of type <typeparamref name="T"/> (found on a hit collider or its parents)
        /// within <paramref name="radius"/> of <paramref name="origin"/> on the XZ plane that passes <paramref name="isValid"/>.
        /// </summary>
        public static T FindNearest<T>(
            Vector3 origin,
            float radius,
            Collider[] buffer,
            Func<T, bool> isValid,
            int layerMask = Physics.DefaultRaycastLayers,
            QueryTriggerInteraction triggers = QueryTriggerInteraction.Collide) where T : Component
        {
            if (buffer == null || buffer.Length == 0 || radius <= 0f)
                return null;

            int count = Physics.OverlapSphereNonAlloc(origin, radius, buffer, layerMask, triggers);
            T best = null;
            float bestSqr = radius * radius;

            for (int i = 0; i < count; i++)
            {
                Collider hit = buffer[i];
                buffer[i] = null;
                if (hit == null)
                    continue;

                T candidate = hit.GetComponentInParent<T>();
                if (candidate == null || !IsUsable(candidate) || (isValid != null && !isValid(candidate)))
                    continue;

                float sqr = FlatMotion.FlatSqrDistance(origin, candidate.transform.position);
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = candidate;
                }
            }

            return best;
        }

        static bool IsUsable(Component component)
        {
            if (component is Behaviour behaviour)
                return behaviour.isActiveAndEnabled;
            return component.gameObject.activeInHierarchy;
        }
    }
}
