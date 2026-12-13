using System;
using System.Collections.Generic;
using TheBond.Bond;
using TheBond.Narrative;

namespace TheBond.Managers
{
    /// <summary>
    /// STILL ME: the five-sector campaign's lines in one place (Docs/NARRATIVE.md). Sectors 01, 02 and 05 come from
    /// NarrativeScript; Sector 03 / 04 arrivals and choices, the radio comms (with per-sector boss reactions) and the
    /// eight memory fragments live here. No UI code needs to change when the copy does.
    /// </summary>
    public static class CampaignScript
    {
        public const int SectorCount = 5;

        /// <summary>Radio comms moments raised during play (non-pausing banner).</summary>
        public enum CommsCue { BreachGateOpen, EscalationGateOpen, BossEngaged }

        // ---------------------------------------------------------------- Sectors 03 and 04
        static readonly IReadOnlyList<NarrativeLine> ReactorEntry = Lines(
            Digital("Reactor heat's spiking. Wait—two linked signatures ahead."),
            Her("Another split subject."));

        static readonly IReadOnlyList<NarrativeLine> VaultEntry = Lines(
            Digital("The memory vault. Every name, every morning they stripped from us."));

        static readonly NarrativeChoice AfterReactor = new NarrativeChoice(
            "That's what they wanted us to be. Chained together, taking orders.",
            new NarrativeOption("Nobody chains us. We break this bond on our terms.", 10, "With you. All the way to the core."),
            new NarrativeOption("I don't wear anyone's chain—not theirs, not yours.", -10, "Loud and clear. I'll keep my distance."));

        static readonly NarrativeChoice AfterVault = new NarrativeChoice(
            "At the glass ahead… will you merge me back, or shut me down?",
            new NarrativeOption("We merge. I'm not leaving half my soul behind.", 10, "Then take me home. One last door."),
            new NarrativeOption("Only one of us walks out clean. Brace yourself.", -10, "I knew you'd say that. I'll still get you there."));

        // ---------------------------------------------------------------- Radio comms
        static readonly Dictionary<CommsCue, NarrativeLine> Comms = new Dictionary<CommsCue, NarrativeLine>
        {
            { CommsCue.BreachGateOpen, Digital("First lock severed. Upgrade terminal's live—take what you need.") },
            { CommsCue.EscalationGateOpen, Digital("Outer seal down. Heavy signature waiting past the gate.") },
            // Fallback when the sector is unknown; GetComms(cue, sector) gives each boss its own reaction.
            { CommsCue.BossEngaged, Digital("Tremors under the slab—something buried is surfacing!") },
        };

        /// <summary>BossEngaged reaction per sector (index = sector number).</summary>
        static readonly NarrativeLine[] BossEngagedBySector =
        {
            default,
            Digital("Tremors under the slab—something buried is surfacing!"),          // S1 Sand Worm
            Digital("Network sentinel inbound—watch the webbing on the floor!"),       // S2 Cyber Spider
            Digital("Twin Vanguard—they're split just like us, only obedient!"),       // S3 Twin Vanguard
            Her("Heavy warden locking the vault. Break its shield and push through."), // S4 Iron Warden Mecha
            Her("Same stance, zero pulse. It's my own replica."),                      // S5 Replica
        };

        // ---------------------------------------------------------------- Memory fragments (per sector, 2 / 2 / 1 / 2 / 1)
        static readonly NarrativeLine[][] Memories =
        {
            new NarrativeLine[0],
            new[] { Physical("Subject Zero refused compliance. Authorize cognitive split."), Physical("I remember the cold table, and my thoughts tearing in two.") },
            new[] { Physical("Neural extraction complete. Empathy isolated to digital core."), Physical("Without hesitation, the physical shell clears targets 40% faster.") },
            new[] { Physical("Twin Vanguard synced. Obedience locked. Subject Zero marked obsolete.") },
            new[] { Physical("Original neural archive sealed in Vault 04. Replacement ready in S05."), Physical("If Subject Zero reaches Containment, activate the Replica.") },
            new[] { Physical("I hid the tether key in my own code. Wake up—don't forget who we are.") },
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

        /// <summary>Like <see cref="GetComms(CommsCue)"/>, but BossEngaged gets the sector's own boss reaction.</summary>
        public static NarrativeLine GetComms(CommsCue cue, int sectorNumber) =>
            cue == CommsCue.BossEngaged && sectorNumber >= 1 && sectorNumber <= SectorCount
                ? BossEngagedBySector[sectorNumber]
                : Comms[cue];

        public static int MemoryCount(int sectorNumber) =>
            sectorNumber >= 1 && sectorNumber <= SectorCount ? Memories[sectorNumber].Length : 0;

        public static NarrativeLine GetMemory(int sectorNumber, int index) => Memories[sectorNumber][index];

        static IReadOnlyList<NarrativeLine> Lines(params NarrativeLine[] lines) => Array.AsReadOnly(lines);
        static NarrativeLine Her(string text) => new NarrativeLine(NarrativeSpeaker.Operative, text);
        static NarrativeLine Digital(string text) => new NarrativeLine(NarrativeSpeaker.DigitalPartner, text);
        static NarrativeLine Physical(string text) => new NarrativeLine(NarrativeSpeaker.PhysicalPartner, text);
    }
}
