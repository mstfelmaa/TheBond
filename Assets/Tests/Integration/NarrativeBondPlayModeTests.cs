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

        // Sectors 03 / 04 arrivals come from CampaignScript (STILL ME, Docs/NARRATIVE.md).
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
            "0|0|70|High|The tether didn't break. You brought all of us back.",
            "0|1|50|Mid|We're not one voice anymore… and maybe we don't need to be.",
            "1|1|30|Low|Signal fading… you really don't need me anymore.",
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
            StringAssert.Contains("I'm the half they carved off. Am I still you—or just a tool?", (string)Get(hud, "ChoicePrompt"));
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
            StringAssert.Contains("am I even real?", (string)Get(Hud(), "ChoicePrompt"));
            Call(Hud(), "ChooseReply", second);
            AssertBond(expectedBond);

            // Sectors 03 and 04: CampaignScript choices (+10 / -10); a warm then a distant reply keeps the Bond.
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
                ? new[] { "I can read their grid, not touch it. You cut steel—I'll cut signal.", "Then stay in my orbit. Don't let the static take you." }
                : arena == "SecondArena"
                    ? new[] { "These servers are full of my reflexes. They copied how we fight." }
                    : arena == "FifthArena"
                        ? new[] { "That silhouette in the rain… it's wearing our face.", "Their replacement. Let's end the copy." }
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
            Assert.AreEqual("Rain on the glass, before the lab. We used to be one quiet voice.", lines[0]);
            Assert.AreEqual("Keep that fragment. It's the only proof we weren't built here.", lines[1]);
            Assert.AreEqual("Hold the tether—don't let them erase the rest of us!", lines[2]);
            Assert.AreEqual("I didn't. I'm coming back for the glass.", lines[3]);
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
            Assert.AreEqual("Reset again. Doesn't matter—I'm taking myself back.", arrival[2]);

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
            Assert.AreEqual("Reset again. Doesn't matter—I'm taking myself back.", arrival[2]);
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

        // ---------------------------------------------------------------- STILL ME: title, opening, sector boss comms, copy
        static readonly Type Campaign = Type.GetType("TheBond.Managers.CampaignScript, Assembly-CSharp", true);

        static (string speaker, string text) Line(object line) =>
            (line.GetType().GetProperty("Speaker").GetValue(line).ToString(), (string)line.GetType().GetProperty("Text").GetValue(line));

        static object CommsCue(string name) => Enum.Parse(Campaign.GetNestedType("CommsCue"), name);

        [UnityTest]
        public IEnumerator MainMenu_ShowsStillMeTitleAndTagline()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Game/MainMenu.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            var texts = Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None);
            Assert.AreEqual("STILL ME", texts.Single(t => t.name == "Title").text);
            Assert.AreEqual("Two halves of one mind. One way out of the tower that split you.", texts.Single(t => t.name == "Tagline").text);
            Assert.IsFalse(texts.Any(t => t.text.Contains("THE BOND")), "no old title on screen");
        }

        [UnityTest]
        public IEnumerator StartCorridor_PlaysTheTwoLineAwakeningSubtitleThenHides()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Game/StartCorridor.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            Component corridor = GameObject.Find("Start Corridor").GetComponent("StartCorridorController");
            Assert.IsTrue((bool)Get(corridor, "SubtitleVisible"));
            Assert.AreEqual("You're awake. They tore me out of you—but the tether held.", Get(corridor, "SubtitleText"));
            Transform strip = corridor.transform.Find("Corridor HUD/Opening Subtitle");
            Assert.IsNotNull(strip);
            Assert.IsTrue(strip.GetComponentsInChildren<UnityEngine.UI.Graphic>(true).All(g => !g.raycastTarget), "the strip never blocks input");
            yield return new WaitForSecondsRealtime(3.6f);
            Assert.AreEqual("My own voice. Through the corridor—let's see what they built.", Get(corridor, "SubtitleText"));
            yield return new WaitForSecondsRealtime(3.6f);
            Assert.IsFalse((bool)Get(corridor, "SubtitleVisible"), "hides after line 2");
            Assert.IsNull(Get(corridor, "SubtitleText"));
        }

        [Test]
        public void CampaignScript_StillMeCommsAndMemories()
        {
            var get = Campaign.GetMethod("GetComms", new[] { Campaign.GetNestedType("CommsCue") });
            var bySector = Campaign.GetMethod("GetComms", new[] { Campaign.GetNestedType("CommsCue"), typeof(int) });
            Assert.IsNotNull(get, "the one-argument overload stays");
            Assert.IsNotNull(bySector);
            Assert.AreEqual("First lock severed. Upgrade terminal's live—take what you need.", Line(get.Invoke(null, new[] { CommsCue("BreachGateOpen") })).text);
            Assert.AreEqual("Outer seal down. Heavy signature waiting past the gate.", Line(get.Invoke(null, new[] { CommsCue("EscalationGateOpen") })).text);

            var expected = new[]
            {
                ("DigitalPartner", "Tremors under the slab—something buried is surfacing!"),
                ("DigitalPartner", "Network sentinel inbound—watch the webbing on the floor!"),
                ("DigitalPartner", "Twin Vanguard—they're split just like us, only obedient!"),
                ("Operative", "Heavy warden locking the vault. Break its shield and push through."),
                ("Operative", "Same stance, zero pulse. It's my own replica."),
            };
            for (int sector = 1; sector <= 5; sector++)
                Assert.AreEqual(expected[sector - 1], Line(bySector.Invoke(null, new[] { CommsCue("BossEngaged"), (object)sector })), $"S{sector} boss comms");
            Assert.AreEqual("Outer seal down. Heavy signature waiting past the gate.",
                Line(bySector.Invoke(null, new[] { CommsCue("EscalationGateOpen"), (object)3 })).text, "gate comms ignore the sector");

            int[] counts = { 2, 2, 1, 2, 1 };
            for (int sector = 1; sector <= 5; sector++)
                Assert.AreEqual(counts[sector - 1], (int)Campaign.GetMethod("MemoryCount").Invoke(null, new object[] { sector }), $"S{sector} memories");
            Assert.AreEqual("Subject Zero refused compliance. Authorize cognitive split.", Line(Campaign.GetMethod("GetMemory").Invoke(null, new object[] { 1, 0 })).text);
            Assert.AreEqual("I hid the tether key in my own code. Wake up—don't forget who we are.", Line(Campaign.GetMethod("GetMemory").Invoke(null, new object[] { 5, 0 })).text);
            Assert.AreEqual(new[] { "Reactor heat's spiking. Wait—two linked signatures ahead.", "Another split subject." }, CampaignEntry(3));
            Assert.AreEqual(new[] { "The memory vault. Every name, every morning they stripped from us." }, CampaignEntry(4));
        }
    }
}
