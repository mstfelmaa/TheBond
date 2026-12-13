using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// PLAY enters the quiet StartCorridor (Awakening Chamber + entry corridor) before Sector 01, and the stage-only buff
    /// rollback: dying or restarting a sector strips only the buffs and level-ups picked in that sector.
    /// </summary>
    public class StartCorridorAndStageBuffRollbackTests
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

        static IEnumerator WaitForScene(string scene)
        {
            for (int i = 0; i < 90 && SceneManager.GetActiveScene().name != scene; i++)
                yield return null;
            ReplicaRebirth.Skip();
            yield return null;
            yield return null;
            Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
        }

        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static Component Flow() => GameObject.Find("Arena Flow").GetComponent("ArenaFlow");
        static GameObject Player() => GameObject.Find("Player");
        static bool HasCheckpoint() => (bool)Run.GetProperty("HasSectorBuffCheckpoint").GetValue(null);

        static StatusEffect Card(string id)
        {
            Assert.IsTrue(PlayerStatusPresets.TryGet(id, out StatusEffect card), id);
            return card;
        }

        static void Teleport(Vector3 position)
        {
            var controller = Player().GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            Player().transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator Die()
        {
            Player().GetComponent<PlayerLastStand>().enabled = false;
            Assert.IsTrue(Player().GetComponent<Health>().TryDamage(100000f, DamageDomain.Physical));
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(Flow(), "IsGameOver"));
        }

        // ---------------------------------------------------------------- Start corridor
        [UnityTest]
        public IEnumerator Play_EntersTheQuietStartCorridorThenWalkingEastLoadsSectorOne()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Assert.AreEqual("StartCorridor", Get(menu, "FirstScene"));
            Call(menu, "Play");
            yield return WaitForScene("StartCorridor");

            GameObject player = Player();
            GameObject partner = GameObject.Find("DigitalPartner");
            Assert.IsNotNull(player);
            Assert.IsTrue(player.activeInHierarchy);
            Assert.IsNotNull(partner);
            Assert.IsTrue(partner.activeInHierarchy);
            Assert.AreEqual(-4f, player.transform.position.x, 0.6f, "spawns in the chamber");
            Assert.IsNull(GameObject.Find("Enemies"), "no enemy root");
            var enemies = UnityEngine.Object.FindObjectsByType<Health>(FindObjectsSortMode.None)
                .Where(h => !h.transform.IsChildOf(player.transform) && !h.transform.IsChildOf(partner.transform)).ToArray();
            Assert.AreEqual(0, enemies.Length, "zero enemies: only the Operative and her partner carry Health");
            Assert.IsNull(GameObject.Find("Arena Flow"), "no combat flow here");
            Assert.IsNotNull(Camera.main);

            // NavMesh across the whole chamber (x -10..6, z -6..6) and the corridor lane (x 6..28, z -3..3).
            for (float x = -9f; x <= 5f; x += 1f)
                for (float z = -5f; z <= 5f; z += 1f)
                    Assert.IsTrue(NavMesh.SamplePosition(new Vector3(x, 0f, z), out _, 0.8f, NavMesh.AllAreas), $"chamber NavMesh at ({x}, {z})");
            for (float x = 6.5f; x <= 27f; x += 1f)
                for (float z = -2f; z <= 2f; z += 1f)
                    Assert.IsTrue(NavMesh.SamplePosition(new Vector3(x, 0f, z), out _, 0.8f, NavMesh.AllAreas), $"corridor NavMesh at ({x}, {z})");

            Component controller = GameObject.Find("Start Corridor").GetComponent("StartCorridorController");
            Assert.AreEqual(25f, (float)Get(controller, "EntryTriggerX"), 0.001f);
            Assert.AreEqual("FirstArena", Get(controller, "TargetScene"));
            StringAssert.Contains("AWAKENING CHAMBER", (string)Get(controller, "HeaderText"));
            StringAssert.Contains("SECTOR 01", (string)Get(controller, "HeaderText"));
            Assert.IsNotNull(GameObject.Find("Sector 01 Entry Portal"));

            // Safety net: a fall below y = -1.5 snaps her back onto the NavMesh.
            Teleport(new Vector3(0f, -3f, 0f));
            yield return null;
            Assert.Greater(player.transform.position.y, -0.5f);
            Assert.AreEqual(1, (int)Get(controller, "SafetySnaps"));

            // Short of the trigger nothing happens; past it the transition fires and Sector 01 loads.
            Teleport(new Vector3(20f, 0f, 0f));
            yield return null;
            Assert.IsFalse((bool)Get(controller, "TransitionTriggered"));
            Teleport(new Vector3(25.5f, 0f, 0f));
            yield return null;
            Assert.IsTrue((bool)Get(controller, "TransitionTriggered"));
            Assert.IsTrue(HasCheckpoint(), "the run's buffs are banked on the way in");
            yield return WaitForScene("FirstArena");
            Assert.AreEqual(1, (int)Get(Flow(), "SectorNumber"));
        }

        // ---------------------------------------------------------------- Stage-only buff rollback
        [UnityTest]
        public IEnumerator Rollback_DeathAndRestartStripOnlyThisSectorsBuffs()
        {
            const string ricochet = PlayerUpgradeRun.RicochetRounds, frost = PlayerUpgradeRun.FrostRounds;

            // Sector 1: pick Ricochet Rounds, clear, move on (the clear banks it).
            yield return Load("FirstArena");
            Assert.IsTrue(HasCheckpoint(), "entering a sector saves a checkpoint");
            PlayerUpgradeRun.Add(Card(ricochet));
            Call(Flow(), "LoadNextSector");
            yield return WaitForScene("SecondArena");
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(ricochet));

            // Sector 2: pick Frost Rounds and level Ricochet to Lv.2, then die.
            PlayerUpgradeRun.Add(Card(frost));
            PlayerUpgradeRun.Add(Card(ricochet));
            Assert.AreEqual(2, PlayerUpgradeRun.GetLevel(ricochet));
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(frost));
            yield return Die();
            Assert.IsFalse(PlayerUpgradeRun.Contains(frost), "death strips this sector's pick");
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(ricochet), "and this sector's level-up");
            Assert.AreEqual(1, PlayerUpgradeRun.Count, "Sector 1's buff stays");

            // Restart Sector 2: same checkpoint.
            Call(Flow(), "Restart");
            yield return WaitForScene("SecondArena");
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(ricochet));
            Assert.IsFalse(PlayerUpgradeRun.Contains(frost));

            // Again: pick, die, restart. Sector 1's buff survives every death.
            PlayerUpgradeRun.Add(Card(frost));
            PlayerUpgradeRun.Add(Card(ricochet));
            yield return Die();
            Call(Flow(), "Restart");
            yield return WaitForScene("SecondArena");
            Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(ricochet));
            Assert.IsFalse(PlayerUpgradeRun.Contains(frost));
            Assert.AreEqual(1, PlayerUpgradeRun.Count);
            Assert.IsTrue(Player().GetComponent<PlayerStats>().HasStatus(ricochet), "the banked buff is live on the Operative");
            Assert.IsFalse(Player().GetComponent<PlayerStats>().HasStatus(frost));
        }

        [UnityTest]
        public IEnumerator Rollback_ManualRestartWithoutDyingAlsoRollsBack()
        {
            const string ricochet = PlayerUpgradeRun.RicochetRounds, frost = PlayerUpgradeRun.FrostRounds;
            PlayerUpgradeRun.Add(Card(ricochet));   // carried in
            yield return Load("ThirdArena");
            PlayerUpgradeRun.Add(Card(frost));
            Call(Flow(), "Restart");   // Esc -> Restart Sector
            yield return WaitForScene("ThirdArena");
            Assert.IsTrue(PlayerUpgradeRun.Contains(ricochet));
            Assert.IsFalse(PlayerUpgradeRun.Contains(frost));
        }

        [UnityTest]
        public IEnumerator Rollback_SectorOneDeathStillRetriesTheWholeRun()
        {
            yield return Load("FirstArena");
            PlayerUpgradeRun.Add(Card(PlayerUpgradeRun.RicochetRounds));
            yield return Die();
            Call(Flow(), "Restart");
            yield return WaitForScene("FirstArena");
            Assert.AreEqual(0, PlayerUpgradeRun.Count, "Sector 1 retry is a fresh run");
            Assert.IsTrue(HasCheckpoint(), "the fresh Sector 1 saves a new checkpoint");
        }

        [Test]
        public void ResetRun_ClearsTheCheckpoint()
        {
            Run.GetMethod("SaveSectorBuffCheckpoint").Invoke(null, null);
            Assert.IsTrue(HasCheckpoint());
            Run.GetMethod("ResetRun").Invoke(null, null);
            Assert.IsFalse(HasCheckpoint());
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
        }
    }
}
