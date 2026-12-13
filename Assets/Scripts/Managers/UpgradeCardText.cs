using System.Collections.Generic;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>One-line card copy and category for CORE's catalog upgrades (PlayerStatusPresets.Catalog): the original
    /// ten plus CORE's five tiered cards (string ids, so this compiles before CORE's constants merge).</summary>
    public static class UpgradeCardText
    {
        public enum Category { Offense, Mobility, Partner }

        static readonly Dictionary<string, (string effect, Category category)> Cards = new Dictionary<string, (string, Category)>
        {
            { PlayerUpgradeRun.RicochetRounds, ("Bolts bounce once off cover", Category.Offense) },
            { PlayerUpgradeRun.PiercingRail, ("Bolts pierce 1 extra target", Category.Offense) },
            { PlayerUpgradeRun.OverclockedCadence, ("+30% fire rate", Category.Offense) },
            { PlayerUpgradeRun.VolatileImpact, ("Kills trigger a kinetic blast", Category.Offense) },
            { PlayerUpgradeRun.PhaseDash, ("-35% dash cooldown + wake", Category.Mobility) },
            { PlayerUpgradeRun.KineticPlating, ("+35 max health", Category.Mobility) },
            { PlayerUpgradeRun.AdrenalineLoop, ("Kills grant 2 s speed surge", Category.Mobility) },
            { PlayerUpgradeRun.TwinBeam, ("Beam also hits a 2nd target", Category.Partner) },
            { PlayerUpgradeRun.ResonanceCapacitor, ("Wider Q, faster Bond Sync", Category.Partner) },
            { PlayerUpgradeRun.TetherSiphon, ("Partner kills heal you 8", Category.Partner) },
            { FrostRounds, ("Shots chill & slow enemies", Category.Offense) },
            { VampiricEdge, ("Melee hits & kills restore HP", Category.Offense) },
            { OverloadShield, ("Regenerating kinetic shield", Category.Mobility) },
            { SoulMagnet, ("Faster energy regen & wider loot pull", Category.Partner) },
            { HeavyCaliber, ("Heavy rounds: higher damage & impact", Category.Offense) },
        };

        public const string FrostRounds = "FrostRounds", VampiricEdge = "VampiricEdge", OverloadShield = "OverloadShield",
            SoulMagnet = "SoulMagnet", HeavyCaliber = "HeavyCaliber";

        /// <summary>Every card id with copy (15).</summary>
        public static IEnumerable<string> Ids => Cards.Keys;
        public static int CardCount => Cards.Count;
        public static bool Has(string id) => id != null && Cards.ContainsKey(id);

        /// <summary>Card copy at tier <paramref name="level"/>: the base line at Lv.1, flagged stronger at Lv.2 and max at Lv.3.</summary>
        public static string Effect(string id, int level)
        {
            string line = Effect(id);
            if (level <= 1 || line.Length == 0) return line;
            return level >= UpgradeLevels.MaxLevel ? line + "  (MAX POWER)" : line + "  (STRONGER)";
        }

        /// <summary>The tier pill a picker card shows for a pick that installs <paramref name="level"/>.</summary>
        public static string TierPill(int level) =>
            level <= 1 ? "NEW · LV.1" : level >= UpgradeLevels.MaxLevel ? $"MAX · LV.{level}" : $"UPGRADE · LV.{level}";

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
