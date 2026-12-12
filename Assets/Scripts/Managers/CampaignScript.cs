using System;
using System.Collections.Generic;
using TheBond.Bond;
using TheBond.Narrative;

namespace TheBond.Managers
{
    /// <summary>
    /// The five-sector campaign's lines in one place. Sectors 01, 02 and 05 use the approved NarrativeScript
    /// (Docs/NARRATIVE.md). Everything marked PLACEHOLDER (Sector 03 / 04 arrivals and choices, radio comms and
    /// memory nodes) is temporary integration copy for Narrative to replace here; no UI code needs to change.
    /// </summary>
    public static class CampaignScript
    {
        public const int SectorCount = 5;

        /// <summary>Radio comms moments raised during play (non-pausing banner).</summary>
        public enum CommsCue { BreachGateOpen, EscalationGateOpen, BreachStarted, BreachComplete, BossEngaged }

        // ---------------------------------------------------------------- PLACEHOLDER: Sectors 03 and 04
        static readonly IReadOnlyList<NarrativeLine> ReactorEntry = Lines(
            Digital("[PLACEHOLDER] Reactor deck. The floor is wired to blow. Shoot the nodes, not me."),
            Her("[PLACEHOLDER] Stay close."));

        static readonly IReadOnlyList<NarrativeLine> VaultEntry = Lines(
            Digital("[PLACEHOLDER] The data vault. Everything they took from me is stored in here."));

        static readonly NarrativeChoice AfterReactor = new NarrativeChoice(
            "[PLACEHOLDER] Sector 03 prompt.",
            new NarrativeOption("[PLACEHOLDER] Warm reply.", 10, "[PLACEHOLDER] Warm reaction."),
            new NarrativeOption("[PLACEHOLDER] Distant reply.", -10, "[PLACEHOLDER] Distant reaction."));

        static readonly NarrativeChoice AfterVault = new NarrativeChoice(
            "[PLACEHOLDER] Sector 04 prompt.",
            new NarrativeOption("[PLACEHOLDER] Warm reply.", 10, "[PLACEHOLDER] Warm reaction."),
            new NarrativeOption("[PLACEHOLDER] Distant reply.", -10, "[PLACEHOLDER] Distant reaction."));

        // ---------------------------------------------------------------- PLACEHOLDER: radio comms
        static readonly Dictionary<CommsCue, NarrativeLine> Comms = new Dictionary<CommsCue, NarrativeLine>
        {
            { CommsCue.BreachGateOpen, Digital("[PLACEHOLDER] Gate one is down. Terminal's live, grab an upgrade.") },
            { CommsCue.EscalationGateOpen, Digital("[PLACEHOLDER] Last gate's open. Something big is waiting.") },
            { CommsCue.BreachStarted, Digital("[PLACEHOLDER] I'm in the node. Hold the ring, it goes faster with you in it.") },
            { CommsCue.BreachComplete, Digital("[PLACEHOLDER] Breach complete. Gate two is dropping.") },
            { CommsCue.BossEngaged, Her("[PLACEHOLDER] Contact. Big one.") },
        };

        // ---------------------------------------------------------------- PLACEHOLDER: memory nodes (per sector)
        static readonly NarrativeLine[][] Memories =
        {
            new NarrativeLine[0],
            new[] { Physical("[PLACEHOLDER] Memory 01-A."), Physical("[PLACEHOLDER] Memory 01-B.") },
            new[] { Physical("[PLACEHOLDER] Memory 02-A."), Physical("[PLACEHOLDER] Memory 02-B.") },
            new[] { Physical("[PLACEHOLDER] Memory 03-A.") },
            new[] { Physical("[PLACEHOLDER] Memory 04-A."), Physical("[PLACEHOLDER] Memory 04-B.") },
            new[] { Physical("[PLACEHOLDER] Memory 05-A.") },
        };

        // ---------------------------------------------------------------- Lookups
        public static IReadOnlyList<NarrativeLine> GetEntry(int sectorNumber) => sectorNumber switch
        {
            1 => NarrativeScript.GetEntry(1),
            2 => NarrativeScript.GetEntry(2),
            3 => ReactorEntry,
            4 => VaultEntry,
            5 => NarrativeScript.GetEntry(3),
            _ => throw new ArgumentOutOfRangeException(nameof(sectorNumber)),
        };

        /// <summary>Every sector but the last ends on a reply choice.</summary>
        public static bool HasChoiceAfter(int sectorNumber) => sectorNumber >= 1 && sectorNumber < SectorCount;

        public static NarrativeChoice GetChoiceAfter(int sectorNumber) => sectorNumber switch
        {
            1 => NarrativeScript.GetChoiceAfter(1),
            2 => NarrativeScript.GetChoiceAfter(2),
            3 => AfterReactor,
            4 => AfterVault,
            _ => throw new ArgumentOutOfRangeException(nameof(sectorNumber)),
        };

        public static IReadOnlyList<NarrativeLine> GetEnding(BondTier tier) => NarrativeScript.GetEnding(tier);
        public static IReadOnlyList<NarrativeLine> GoodMemory => NarrativeScript.GoodMemory;
        public static IReadOnlyList<NarrativeLine> SeparationMemory => NarrativeScript.SeparationMemory;
        public static NarrativeLine RetryEntry => NarrativeScript.RetryEntry;

        public static NarrativeLine GetComms(CommsCue cue) => Comms[cue];

        public static int MemoryCount(int sectorNumber) =>
            sectorNumber >= 1 && sectorNumber <= SectorCount ? Memories[sectorNumber].Length : 0;

        public static NarrativeLine GetMemory(int sectorNumber, int index) => Memories[sectorNumber][index];

        static IReadOnlyList<NarrativeLine> Lines(params NarrativeLine[] lines) => Array.AsReadOnly(lines);
        static NarrativeLine Her(string text) => new NarrativeLine(NarrativeSpeaker.Operative, text);
        static NarrativeLine Digital(string text) => new NarrativeLine(NarrativeSpeaker.DigitalPartner, text);
        static NarrativeLine Physical(string text) => new NarrativeLine(NarrativeSpeaker.PhysicalPartner, text);
    }
}
