using System;
using UnityEngine;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// COMBAT's S5 BossReplica cancels its first fatal hit once (Phase-2 rebirth with i-frames and a shield). Flow tests
    /// that clear a sector with one lethal hit per enemy mark the replica as already reborn first, so "kill everything"
    /// still means the sector clears. Tests of the rebirth itself live with COMBAT.
    /// </summary>
    static class ReplicaRebirth
    {
        static readonly Type Replica = Type.GetType("TheBond.Enemies.BossReplica, Assembly-CSharp");

        public static void Skip()
        {
            if (Replica == null) return;
            var setter = Replica.GetProperty("HasRebirthed")?.GetSetMethod(true);
            if (setter == null) return;
            foreach (UnityEngine.Object replica in UnityEngine.Object.FindObjectsByType(Replica, FindObjectsInactive.Include, FindObjectsSortMode.None))
                setter.Invoke(replica, new object[] { true });
        }
    }
}
