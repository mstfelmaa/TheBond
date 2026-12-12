using System.Collections.Generic;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>One-line card copy and category for CORE's ten catalog upgrades (PlayerStatusPresets.Catalog).</summary>
    public static class UpgradeCardText
    {
        public enum Category { Offense, Mobility, Partner }

        static readonly Dictionary<string, (string effect, Category category)> Cards = new Dictionary<string, (string, Category)>
        {
            { PlayerUpgradeRun.RicochetRounds, ("Bolts bounce once off walls and cover", Category.Offense) },
            { PlayerUpgradeRun.PiercingRail, ("Bolts pierce one extra target", Category.Offense) },
            { PlayerUpgradeRun.OverclockedCadence, ("+30% fire rate", Category.Offense) },
            { PlayerUpgradeRun.VolatileImpact, ("Physical kills set off a kinetic blast", Category.Offense) },
            { PlayerUpgradeRun.PhaseDash, ("-35% dash cooldown, dash leaves a damaging wake", Category.Mobility) },
            { PlayerUpgradeRun.KineticPlating, ("+35 max health", Category.Mobility) },
            { PlayerUpgradeRun.AdrenalineLoop, ("Kills grant a 2 s speed surge", Category.Mobility) },
            { PlayerUpgradeRun.TwinBeam, ("Partner beam also strikes a second digital target", Category.Partner) },
            { PlayerUpgradeRun.ResonanceCapacitor, ("Wider Q surge, faster Bond Sync charge", Category.Partner) },
            { PlayerUpgradeRun.TetherSiphon, ("Partner kills heal you for 8", Category.Partner) },
        };

        public static string Effect(string id) => Cards.TryGetValue(id, out var c) ? c.effect : "";

        public static Category CategoryOf(string id) => Cards.TryGetValue(id, out var c) ? c.category : Category.Offense;

        /// <summary>Rim colour per category: gold offense, amber mobility, cyan partner.</summary>
        public static Color Rim(string id) => CategoryOf(id) switch
        {
            Category.Mobility => new Color(1f, 0.62f, 0.25f),
            Category.Partner => new Color(0.35f, 0.95f, 1f),
            _ => new Color(1f, 0.8f, 0.35f),
        };

        public static string CategoryLabel(string id) => CategoryOf(id) switch
        {
            Category.Mobility => "MOBILITY",
            Category.Partner => "PARTNER",
            _ => "OFFENSE",
        };
    }
}
