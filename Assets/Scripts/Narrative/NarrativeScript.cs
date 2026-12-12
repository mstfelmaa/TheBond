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
        private static readonly IReadOnlyList<NarrativeLine> Entry = Lines(
            Digital("Same as last time? I go first."),
            Her("Last time you said that, you kissed me."));

        private static readonly IReadOnlyList<NarrativeLine> ServerCorridor = Lines(
            Digital("They copied me here. I remember hoping you wouldn’t come where they could get you, too."));

        private static readonly IReadOnlyList<NarrativeLine> Containment = Lines(
            Digital("That’s my hand on the glass. Why is it bleeding?"),
            Her("Look at me, love. I’m getting you out."));

        private static readonly NarrativeChoice AfterEntry = new NarrativeChoice(
            "Was I wrong to ask you to stay away?",
            new NarrativeOption("It hurt. I thought you’d given up on us.", 10,
                "I hadn’t. I was scared you’d get hurt coming after me."),
            new NarrativeOption("You don’t get to ask me that now.", -10, "Okay. I’m still with you."));

        private static readonly NarrativeChoice AfterServerCorridor = new NarrativeChoice(
            "When you get him out… is there still room for me?",
            new NarrativeOption("Yes. And you get to decide if you want to stay.", 10,
                "Then I’m staying. Come on."),
            new NarrativeOption("I need to get him out. Ask me again when he’s safe.", -10,
                "I can wait. I’ll get you to him."));

        private static readonly IReadOnlyList<NarrativeLine> HighEnding = Lines(
            Physical("I never got to ask you to stay."),
            Her("Then ask me. I’m staying anyway."));

        private static readonly IReadOnlyList<NarrativeLine> MidEnding = Lines(
            Physical("Can we start over?"),
            Her("Finish that date with me first. We’ll see."));

        private static readonly IReadOnlyList<NarrativeLine> LowEnding = Lines(
            Physical("Will you stay?"), Her("Until you’re safe."));

        public static IReadOnlyList<NarrativeLine> GoodMemory { get; } = Lines(
            Physical("You could just ask me to kiss you."), Her("And make it easy for you?"));

        public static IReadOnlyList<NarrativeLine> SeparationMemory { get; } = Lines(
            Physical("They’re at the door. Please, love. Stay away."), Her("You said you’d come back."));

        public static NarrativeLine RetryEntry { get; } = Her("I’m bringing you home. Stay close.");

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
