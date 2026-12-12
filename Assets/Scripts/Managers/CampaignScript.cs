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
            Digital("Watch the floor. Those charges are live."),
            Her("Stay close. I know you can keep up."));

        static readonly IReadOnlyList<NarrativeLine> VaultEntry = Lines(
            Digital("They kept everything. Even the mornings I'd forgotten."));

        static readonly NarrativeChoice AfterReactor = new NarrativeChoice(
            "You went quiet. Did I scare you?",
            new NarrativeOption("I thought I'd lost you again.", 10, "You didn't. I'm right here."),
            new NarrativeOption("Let's save our breath for the next door.", -10, "All right. I'll watch your back."));

        static readonly NarrativeChoice AfterVault = new NarrativeChoice(
            "When he opens his eyes, will you still look for me?",
            new NarrativeOption("Yes. I know who got me this far.", 10, "Then I'll stay where you can see me."),
            new NarrativeOption("Right now, I just need him to wake up.", -10, "I know. I'll get you to the glass."));

        // ---------------------------------------------------------------- PLACEHOLDER: radio comms
        static readonly Dictionary<CommsCue, NarrativeLine> Comms = new Dictionary<CommsCue, NarrativeLine>
        {
            { CommsCue.BreachGateOpen, Digital("First gate's open. Terminal's live. Grab an upgrade.") },
            { CommsCue.EscalationGateOpen, Digital("Second gate's open. Something big is waiting.") },
            { CommsCue.BreachStarted, Digital("I'm hacking the node. Stand in the ring to speed it up.") },
            { CommsCue.BreachComplete, Digital("I'm through. Gate two is opening.") },
            { CommsCue.BossEngaged, Her("Big one. I've got eyes on it.") },
        };

        // ---------------------------------------------------------------- PLACEHOLDER: memory nodes (per sector)
        static readonly NarrativeLine[][] Memories =
        {
            new NarrativeLine[0],
            new[] { Physical("You stole my coffee, then complained it was cold."), Physical("I took the long way home to keep holding your hand.") },
            new[] { Physical("You left your coat. I hoped it meant you'd come back."), Physical("I saw the same corporate car twice on our street.") },
            new[] { Physical("I packed your coat first. We were supposed to leave at dawn.") },
            new[] { Physical("Their radio crackled. They knew which door you'd use."), Physical("I'd left your name on the buzzer. I scraped it off.") },
            new[] { Physical("I heard their boots. I called before you could knock.") },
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
