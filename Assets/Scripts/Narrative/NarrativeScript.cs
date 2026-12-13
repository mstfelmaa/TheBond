using System;
using System.Collections.Generic;
using TheBond.Bond;

namespace TheBond.Narrative
{
    public enum NarrativeSpeaker { Operative, DigitalPartner, PhysicalPartner }

    public readonly struct NarrativeLine
    {
        public NarrativeSpeaker Speaker { get; }
        public string Text { get; }

        public NarrativeLine(NarrativeSpeaker speaker, string text)
        {
            Speaker = speaker;
            Text = text;
        }
    }

    public readonly struct NarrativeOption
    {
        public string Reply { get; }
        public int BondDelta { get; }
        public NarrativeLine Reaction { get; }

        public NarrativeOption(string reply, int bondDelta, string reaction)
        {
            Reply = reply;
            BondDelta = bondDelta;
            Reaction = new NarrativeLine(NarrativeSpeaker.DigitalPartner, reaction);
        }
    }

    public sealed class NarrativeChoice
    {
        public NarrativeLine Prompt { get; }
        public IReadOnlyList<NarrativeOption> Options { get; }

        internal NarrativeChoice(string prompt, NarrativeOption first, NarrativeOption second)
        {
            Prompt = new NarrativeLine(NarrativeSpeaker.DigitalPartner, prompt);
            Options = Array.AsReadOnly(new[] { first, second });
        }
    }

    public static class NarrativeScript
    {
        // STILL ME (Split Self): the Operative and the half the corporation carved off her mind (Docs/NARRATIVE.md).
        private static readonly IReadOnlyList<NarrativeLine> Entry = Lines(
            Digital("I can read their grid, not touch it. You cut steel—I'll cut signal."),
            Her("Then stay in my orbit. Don't let the static take you."));

        private static readonly IReadOnlyList<NarrativeLine> ServerCorridor = Lines(
            Digital("These servers are full of my reflexes. They copied how we fight."));

        private static readonly IReadOnlyList<NarrativeLine> Containment = Lines(
            Digital("That silhouette in the rain… it's wearing our face."),
            Her("Their replacement. Let's end the copy."));

        private static readonly NarrativeChoice AfterEntry = new NarrativeChoice(
            "I'm the half they carved off. Am I still you—or just a tool?",
            new NarrativeOption("You're still me. We get out whole.", 10,
                "Then don't look away. Keep me anchored."),
            new NarrativeOption("Keep cutting signals. Questions come after we survive.", -10,
                "Understood. I'll stay useful."));

        private static readonly NarrativeChoice AfterServerCorridor = new NarrativeChoice(
            "If they only kept my fear and memory in code… am I even real?",
            new NarrativeOption("More real than anything in this tower.", 10,
                "Hold onto that. I'm trying to believe it."),
            new NarrativeOption("Real or code, emotion slows us down here.", -10,
                "Right. Silence the noise. Keep moving."));

        private static readonly IReadOnlyList<NarrativeLine> HighEnding = Lines(
            Physical("The tether didn't break. You brought all of us back."),
            Her("Never letting them split us again. Let's go home."));

        private static readonly IReadOnlyList<NarrativeLine> MidEnding = Lines(
            Physical("We're not one voice anymore… and maybe we don't need to be."),
            Her("Two halves, same side. Step outside with me."));

        private static readonly IReadOnlyList<NarrativeLine> LowEnding = Lines(
            Physical("Signal fading… you really don't need me anymore."),
            Her("Cold protocol complete. I walk out alone."));

        public static IReadOnlyList<NarrativeLine> GoodMemory { get; } = Lines(
            Physical("Rain on the glass, before the lab. We used to be one quiet voice."),
            Her("Keep that fragment. It's the only proof we weren't built here."));

        public static IReadOnlyList<NarrativeLine> SeparationMemory { get; } = Lines(
            Physical("Hold the tether—don't let them erase the rest of us!"),
            Her("I didn't. I'm coming back for the glass."));

        public static NarrativeLine RetryEntry { get; } = Her("Reset again. Doesn't matter—I'm taking myself back.");

        public static IReadOnlyList<NarrativeLine> GetEntry(int sectorNumber) => sectorNumber switch
        {
            1 => Entry,
            2 => ServerCorridor,
            3 => Containment,
            _ => throw new ArgumentOutOfRangeException(nameof(sectorNumber))
        };

        public static NarrativeChoice GetChoiceAfter(int sectorNumber) => sectorNumber switch
        {
            1 => AfterEntry,
            2 => AfterServerCorridor,
            _ => throw new ArgumentOutOfRangeException(nameof(sectorNumber))
        };

        public static IReadOnlyList<NarrativeLine> GetEnding(BondTier tier) => tier switch
        {
            BondTier.Low => LowEnding,
            BondTier.Mid => MidEnding,
            BondTier.High => HighEnding,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        private static IReadOnlyList<NarrativeLine> Lines(params NarrativeLine[] lines) => Array.AsReadOnly(lines);
        private static NarrativeLine Her(string text) => new NarrativeLine(NarrativeSpeaker.Operative, text);
        private static NarrativeLine Digital(string text) => new NarrativeLine(NarrativeSpeaker.DigitalPartner, text);
        private static NarrativeLine Physical(string text) => new NarrativeLine(NarrativeSpeaker.PhysicalPartner, text);
    }
}
