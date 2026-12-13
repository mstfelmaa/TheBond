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

        // Copy per tier (Lv.1 / Lv.2 / Lv.3), matching CORE's PlayerUpgradeLevels numbers.
        static readonly Dictionary<string, (string[] tiers, Category category)> Cards = new Dictionary<string, (string[], Category)>
        {
            { PlayerUpgradeRun.RicochetRounds, (new[] { "Bolts bounce once off cover", "Bolts bounce twice off cover", "Bolts bounce 3x off cover" }, Category.Offense) },
            { PlayerUpgradeRun.PiercingRail, (new[] { "Bolts pierce 1 extra target", "Bolts pierce 2 extra targets", "Bolts pierce 3 extra targets" }, Category.Offense) },
            { PlayerUpgradeRun.OverclockedCadence, (new[] { "+25% fire rate", "+45% fire rate", "+65% fire rate" }, Category.Offense) },
            { PlayerUpgradeRun.VolatileImpact, (new[] { "Kills trigger a kinetic blast", "Kill blasts +40% size & dmg", "Kill blasts +85% size & dmg" }, Category.Offense) },
            { PlayerUpgradeRun.PhaseDash, (new[] { "-30% dash cooldown + wake", "-45% dash CD + stronger wake", "-55% dash CD + max wake" }, Category.Mobility) },
            { PlayerUpgradeRun.KineticPlating, (new[] { "+30 max health", "+65 max health", "+105 max health" }, Category.Mobility) },
            { PlayerUpgradeRun.AdrenalineLoop, (new[] { "Kills grant 2 s speed surge", "Kills: 3 s +45% speed surge", "Kills: 4 s +55% speed surge" }, Category.Mobility) },
            { PlayerUpgradeRun.TwinBeam, (new[] { "Beam also hits a 2nd target", "2nd target, +35% beam power", "2nd target, +70% beam power" }, Category.Partner) },
            { PlayerUpgradeRun.ResonanceCapacitor, (new[] { "Wider Q, faster Bond Sync", "Q radius +20%, Sync +25%", "Q radius +40%, Sync +50%" }, Category.Partner) },
            { PlayerUpgradeRun.TetherSiphon, (new[] { "Partner kills heal you 8", "Partner kills heal you 13", "Partner kills heal you 19" }, Category.Partner) },
            { FrostRounds, (new[] { "Chill: -20% speed for 2 s", "Chill: -32% speed for 2.5 s", "Chill -45% for 3 s, +10% dmg" }, Category.Offense) },
            { VampiricEdge, (new[] { "Melee hit +3 HP, kill +4 HP", "Melee hit +5 HP, kill +7 HP", "Melee hit +8 HP, kill +11 HP" }, Category.Offense) },
            { OverloadShield, (new[] { "Regenerating 20 HP shield", "Regenerating 35 HP shield", "Regenerating 50 HP shield" }, Category.Mobility) },
            { SoulMagnet, (new[] { "+25% regen, 1.35x loot pull", "+45% regen, 1.7x loot pull", "+70% regen, 2.1x loot pull" }, Category.Partner) },
            { HeavyCaliber, (new[] { "+18% damage, +20% impact", "+34% damage, +40% impact", "+52% damage, +60% impact" }, Category.Offense) },
        };

        public const string FrostRounds = "FrostRounds", VampiricEdge = "VampiricEdge", OverloadShield = "OverloadShield",
            SoulMagnet = "SoulMagnet", HeavyCaliber = "HeavyCaliber";

        /// <summary>Every card id with copy (15).</summary>
        public static IEnumerable<string> Ids => Cards.Keys;
        public static int CardCount => Cards.Count;
        public static bool Has(string id) => id != null && Cards.ContainsKey(id);

        /// <summary>Card copy at tier <paramref name="level"/> (clamped to Lv.1..Lv.3), with that tier's exact numbers.</summary>
        public static string Effect(string id, int level)
        {
            if (id == null || !Cards.TryGetValue(id, out var c)) return "";
            return c.tiers[Mathf.Clamp(level, 1, c.tiers.Length) - 1];
        }

        /// <summary>The tier pill a picker card shows for a pick that installs <paramref name="level"/>.</summary>
        public static string TierPill(int level) =>
            level <= 1 ? "NEW · LV.1" : level >= UpgradeLevels.MaxLevel ? $"MAX · LV.{level}" : $"UPGRADE · LV.{level}";

        public static string Effect(string id) => Effect(id, 1);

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
