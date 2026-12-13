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
using UnityEngine.UI;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Compact top-left SECTOR · ZONE and top-centre sector title, and the status badge row under the top-left panel:
    /// acquired run buffs never print there (they live in the Esc briefing), timed statuses and debuffs still do.
    /// </summary>
    public class HudHeaderAndBadgePlayModeTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();
            yield return null;
            yield return null;
        }

        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static string[] Badges() => (string[])Get(Hud(), "BadgeLabels");
        static PlayerStats Stats() => GameObject.Find("Player").GetComponent<PlayerStats>();

        [UnityTest]
        public IEnumerator Headers_ZoneAndSectorTitleUseTheCompactSizes()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Text[] texts = ((Component)hud).GetComponentsInChildren<Text>(true);
            Text zone = texts.First(t => t.name == "Zone");
            Text sector = texts.First(t => t.name == "Sector");
            Assert.AreEqual(Get(hud, "ZoneLabel"), zone.text);
            StringAssert.StartsWith("SECTOR 01", zone.text);
            Assert.IsNotEmpty(sector.text);
            Assert.LessOrEqual(zone.fontSize, 20, "SECTOR · ZONE is compact");
            Assert.LessOrEqual(sector.fontSize, 22, "sector title is compact");
            Assert.LessOrEqual(zone.rectTransform.rect.height, 26f);
            Assert.LessOrEqual(sector.rectTransform.rect.height, 28f);
        }

        [UnityTest]
        public IEnumerator Badges_RunBuffsStayOutOfTheTopLeftRowButListInEsc()
        {
            StatusEffect[] cards = PlayerStatusPresets.Catalog.Take(2).ToArray();
            PlayerUpgradeRun.Add(cards[0]);   // carried in from the start of the sector
            yield return Load("FirstArena");
            yield return null;
            Assert.AreEqual(0, Badges().Length, "no badge for a carried run buff");

            PlayerUpgradeRun.Add(cards[1]);   // installed mid-sector
            yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsTrue(Stats().ActiveStatuses.Any(s => s.IsRunUpgrade), "the buffs are active run upgrades");
            Assert.AreEqual(0, Badges().Length, "installing run buffs adds zero badges under the status panel");

            // The Esc briefing still lists both.
            Component hud = Hud();
            Assert.IsTrue((bool)Call(hud, "OpenPauseMenu"));
            string[] lines = (string[])Get(hud, "PauseBuffLines");
            Assert.AreEqual(2, lines.Length);
            foreach (StatusEffect card in cards) Assert.IsTrue(lines.Any(l => l.Contains(card.Label)), card.Label);
            Call(hud, "ResumeFromPauseMenu");
            yield return null;

            // Timed combat statuses still badge.
            Stats().AddStatus(new StatusEffect("test_slow", "SLOWED", true, Color.red, moveSpeed: 0.8f, duration: 5f));
            yield return new WaitForSecondsRealtime(0.3f);
            string badge = Badges().Single();
            StringAssert.StartsWith("SLOWED", badge);
        }
    }
}
