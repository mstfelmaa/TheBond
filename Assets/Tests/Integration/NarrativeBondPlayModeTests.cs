using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>Docs/NARRATIVE.md wiring: one Bond per run, clear-card choices, endings, arrival and defeat lines.</summary>
    public class NarrativeBondPlayModeTests
    {
        // Managers, Bond and Narrative compile into Assembly-CSharp, so the tests reach them by reflection.
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            yield return null;
        }

        static IEnumerator Load(string arena)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{arena}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();   // before the HUD's first frame
            yield return null;
        }

        // Waits for a scene load started by the game itself (LoadNextSector, Restart, RetryRun).
        static IEnumerator WaitForNewFlow(Component previous, string expectedScene)
        {
            for (int i = 0; i < 30 && (previous != null || Flow() == null); i++)
                yield return null;
            yield return null;
            Assert.AreEqual(expectedScene, SceneManager.GetActiveScene().name);
        }

        static Component Flow()
        {
            GameObject go = GameObject.Find("Arena Flow");
            return go != null ? go.GetComponent("ArenaFlow") : null;
        }
        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");
        static object Get(Component c, string property) => c.GetType().GetProperty(property).GetValue(c);
        static void Call(Component c, string method, params object[] args) => c.GetType().GetMethod(method).Invoke(c, args);
        static int Bond() => (int)Run.GetProperty("Bond").GetValue(null).GetType().GetProperty("Value").GetValue(Run.GetProperty("Bond").GetValue(null));
        static string Tier() => Run.GetProperty("Bond").GetValue(null).GetType().GetProperty("Tier").GetValue(Run.GetProperty("Bond").GetValue(null)).ToString();
        static string[] Lines(string text) => text.Split('\n');

        // Sectors 03 / 04 carry placeholder arrivals from CampaignScript (the single swap-in point for Narrative).
        static string[] CampaignEntry(int sector)
        {
            var script = Type.GetType("TheBond.Managers.CampaignScript, Assembly-CSharp", true);
            var lines = (System.Collections.IEnumerable)script.GetMethod("GetEntry").Invoke(null, new object[] { sector });
            return lines.Cast<object>().Select(l => (string)l.GetType().GetProperty("Text").GetValue(l)).ToArray();
        }

        static Health[] Enemies() => GameObject.Find("Enemies").GetComponentsInChildren<Health>();

        static IEnumerator ClearSector()
        {
            ReplicaRebirth.Skip();
            foreach (Health enemy in Enemies())
                Assert.IsTrue(enemy.TryDamage(10000f, enemy.Domain));
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(Flow(), "IsClear"));
            Assert.IsTrue((bool)Get(Hud(), "OverlayVisible"));
        }

        static void AssertBond(int expected)
        {
            Assert.AreEqual(expected, Bond(), "run Bond");
            Assert.AreEqual(expected.ToString(), Get(Hud(), "BondReadout"), "BOND readout");
        }

        // Reply index after Sector 01, after Sector 02, Bond before the ending, ending tier, one ending line.
        public static readonly string[] Paths =
        {
            "0|0|70|High|I never got to ask you to stay.",
            "0|1|50|Mid|Can we start over?",
            "1|1|30|Low|Will you stay?",
        };

        [UnityTest]
        public IEnumerator Run_ChoicesCarryBondAcrossSectorsAndPickEnding([ValueSource(nameof(Paths))] string path)
        {
            string[] p = path.Split('|');
            int first = int.Parse(p[0]), second = int.Parse(p[1]), expectedBond = int.Parse(p[2]);

            yield return Load("FirstArena");
            AssertBond(50);
            yield return ClearSector();
            Component hud = Hud();
            StringAssert.Contains("Was I wrong to ask you to stay away?", (string)Get(hud, "ChoicePrompt"));
            Assert.IsFalse((bool)Get(hud, "PrimaryButtonEnabled"), "NEXT SECTOR waits for a reply");
            Assert.IsNull(Get(hud, "ReactionText"));
            Call(hud, "ChooseReply", first);
            int afterFirst = 50 + (first == 0 ? 10 : -10);
            AssertBond(afterFirst);
            Assert.IsFalse(string.IsNullOrEmpty((string)Get(hud, "ReactionText")), "partner reacts");
            Assert.IsTrue((bool)Get(hud, "PrimaryButtonEnabled"), "NEXT SECTOR unlocks after the reply");
            Call(hud, "ChooseReply", 1 - first);
            AssertBond(afterFirst);   // the delta applies once

            Component flow = Flow();
            Call(flow, "LoadNextSector");
            yield return WaitForNewFlow(flow, "SecondArena");
            AssertBond(afterFirst);   // same BondState across the sector load
            yield return ClearSector();
            StringAssert.Contains("is there still room for me?", (string)Get(Hud(), "ChoicePrompt"));
            Call(Hud(), "ChooseReply", second);
            AssertBond(expectedBond);

            // Sectors 03 and 04: placeholder choices (+10 / -10); a warm then a distant reply keeps the Bond.
            int[] middle = { 0, 1 };
            string[] middleScenes = { "ThirdArena", "FourthArena" };
            for (int i = 0; i < 2; i++)
            {
                flow = Flow();
                Call(flow, "LoadNextSector");
                yield return WaitForNewFlow(flow, middleScenes[i]);
                yield return ClearSector();
                Assert.IsNotNull(Get(Hud(), "ChoicePrompt"), $"Sector 0{i + 3} ends on a reply choice");
                Assert.IsFalse((bool)Get(Hud(), "PrimaryButtonEnabled"));
                Call(Hud(), "ChooseReply", middle[i]);
            }
            AssertBond(expectedBond);

            flow = Flow();
            Call(flow, "LoadNextSector");
            yield return WaitForNewFlow(flow, "FifthArena");
            AssertBond(expectedBond);
            yield return ClearSector();
            hud = Hud();
            Assert.AreEqual("BODY SECURED", Get(hud, "OverlayTitle"));
            Assert.AreEqual("PLAY AGAIN", Get(hud, "PrimaryButtonLabel"));
            Assert.IsNull(Get(hud, "ChoicePrompt"), "no choice after the final sector");
            Assert.AreEqual(p[3], Tier());
            string[] ending = Lines((string)Get(hud, "OverlayNarrative"));
            Assert.AreEqual(2, ending.Length);
            Assert.AreEqual(p[4], ending[0]);

            flow = Flow();
            Call(flow, "LoadNextSector");   // PLAY AGAIN
            yield return WaitForNewFlow(flow, "FirstArena");
            AssertBond(50);
        }

        public static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };

        [UnityTest]
        public IEnumerator Arrival_ShowsEntryLinesInOrder([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            foreach (Health enemy in Enemies()) enemy.gameObject.SetActive(false);   // nothing interrupts the strip
            Component hud = Hud();
            string[] expected = arena == "FirstArena"
                ? new[] { "Same as last time? I go first.", "Last time you said that, you kissed me." }
                : arena == "SecondArena"
                    ? new[] { "They copied me here. I remember hoping you wouldn’t come where they could get you, too." }
                    : arena == "FifthArena"
                        ? new[] { "That’s my hand on the glass. Why is it bleeding?", "Look at me, love. I’m getting you out." }
                        : CampaignEntry(arena == "ThirdArena" ? 3 : 4);
            CollectionAssert.AreEqual(expected, (string[])Get(hud, "ArrivalLineTexts"));
            Assert.AreEqual(expected[0], Get(hud, "SubtitleText"));
            for (int i = 1; i < expected.Length; i++)
            {
                yield return new WaitForSecondsRealtime(3.6f);
                Assert.AreEqual(expected[i], Get(hud, "SubtitleText"));
            }
            yield return new WaitForSecondsRealtime(3.6f);
            Assert.IsNull(Get(hud, "SubtitleText"), "strip hides after the last line");
            Assert.IsFalse((bool)Get(hud, "OverlayVisible"), "the strip never blocks play");
        }

        [UnityTest]
        public IEnumerator Defeat_ShowsGoodMemoryThenSeparationMemory([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            GameObject.Find("Player").GetComponent<PlayerLastStand>().enabled = false;   // single-hit defeat: no Last Stand save
            Assert.IsTrue(GameObject.Find("Player").GetComponent<Health>().TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            yield return null;
            Component hud = Hud();
            Assert.AreEqual("SIGNAL LOST", Get(hud, "OverlayTitle"));
            Assert.AreEqual("RESTART", Get(hud, "PrimaryButtonLabel"));
            string[] lines = Lines((string)Get(hud, "OverlayNarrative"));
            Assert.AreEqual(4, lines.Length);
            Assert.AreEqual("You could just ask me to kiss you.", lines[0]);
            Assert.AreEqual("And make it easy for you?", lines[1]);
            Assert.AreEqual("They’re at the door. Please, love. Stay away.", lines[2]);
            Assert.AreEqual("You said you’d come back.", lines[3]);
            Assert.IsNull(Get(hud, "SubtitleText"), "arrival strip gives way to the overlay");
            Assert.AreEqual(arena == "FirstArena" ? null : "RETRY RUN", Get(hud, "SecondaryButtonLabel"));
        }

        [UnityTest]
        public IEnumerator FullRunRetry_ResetsBondAndAddsRetryLine()
        {
            yield return Load("FirstArena");
            yield return ClearSector();
            Call(Hud(), "ChooseReply", 0);
            AssertBond(60);
            Component flow = Flow();
            Call(flow, "LoadNextSector");
            yield return WaitForNewFlow(flow, "SecondArena");
            GameObject.Find("Player").GetComponent<PlayerLastStand>().enabled = false;   // single-hit defeat: no Last Stand save
            Assert.IsTrue(GameObject.Find("Player").GetComponent<Health>().TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            yield return null;
            flow = Flow();
            Call(flow, "RetryRun");
            yield return WaitForNewFlow(flow, "FirstArena");
            AssertBond(50);
            string[] arrival = (string[])Get(Hud(), "ArrivalLineTexts");
            Assert.AreEqual(3, arrival.Length);
            Assert.AreEqual("I’m bringing you home. Stay close.", arrival[2]);

            yield return Load("FirstArena");   // the retry line is used once
            Assert.AreEqual(2, ((string[])Get(Hud(), "ArrivalLineTexts")).Length);
        }

        [UnityTest]
        public IEnumerator SectorOneDefeatRestart_IsFullRunRetry()
        {
            yield return Load("FirstArena");
            Assert.AreEqual(2, ((string[])Get(Hud(), "ArrivalLineTexts")).Length);
            GameObject.Find("Player").GetComponent<PlayerLastStand>().enabled = false;   // single-hit defeat: no Last Stand save
            Assert.IsTrue(GameObject.Find("Player").GetComponent<Health>().TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            yield return null;
            Component flow = Flow();
            Call(flow, "Restart");
            yield return WaitForNewFlow(flow, "FirstArena");
            string[] arrival = (string[])Get(Hud(), "ArrivalLineTexts");
            Assert.AreEqual(3, arrival.Length);
            Assert.AreEqual("I’m bringing you home. Stay close.", arrival[2]);
            AssertBond(50);
        }

        [UnityTest]
        public IEnumerator RestartAfterClear_ReplacesEarlierReplyInsteadOfStacking()
        {
            yield return Load("FirstArena");
            yield return ClearSector();
            Call(Hud(), "ChooseReply", 0);
            AssertBond(60);
            Component flow = Flow();
            Call(flow, "Restart");
            yield return WaitForNewFlow(flow, "FirstArena");
            AssertBond(60);   // a cleared-sector restart keeps the run
            yield return ClearSector();
            Call(Hud(), "ChooseReply", 1);
            AssertBond(40);
        }
    }
}
