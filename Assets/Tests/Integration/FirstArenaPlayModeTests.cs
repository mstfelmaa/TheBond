using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheBond.Integration.Tests
{
    public class FirstArenaPlayModeTests
    {
        const string ScenePath = "Assets/Scenes/Game/FirstArena.unity";

        [UnitySetUp]
        public IEnumerator LoadArena()
        {
            RunEconomy.ResetMetaForTests();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        }

        static object Field(Component component, string name) =>
            new SerializedObject(component).FindProperty(name).objectReferenceValue;

        static Component FindComponent(GameObject go, string name)
        {
            Component component = go.GetComponent(name);
            Assert.IsNotNull(component, $"{go.name} lacks {name}");
            return component;
        }

        static bool FlowValue(string property)
        {
            Component flow = FindComponent(GameObject.Find("Arena Flow"), "ArenaFlow");
            return (bool)flow.GetType().GetProperty(property).GetValue(flow);
        }

        [UnityTest]
        public IEnumerator SceneWiresDistinctCombatTargets()
        {
            GameObject player = GameObject.Find("Player");
            GameObject partner = GameObject.Find("DigitalPartner");
            Assert.IsNotNull(player);
            Assert.IsNotNull(partner);
            Assert.AreSame(player.transform, Field(FindComponent(partner, "PartnerFollower"), "followTarget"));
            var enemies = GameObject.Find("Enemies").GetComponentsInChildren<Health>();
            Assert.AreEqual(17, enemies.Length, "3 zones: 9 physical (incl. heavy + boss), 7 digital (incl. disruptor), plus the treasure room's elite guard");
            foreach (Health enemy in enemies)
            {
                Transform expected = enemy.Domain == DamageDomain.Physical ? player.transform : partner.transform;
                Assert.AreSame(expected, Field(FindComponent(enemy.gameObject, "EnemyPursuer"), "target"));
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllEnemiesDead_ClearsArena()
        {
            Assert.IsFalse(FlowValue("IsClear"));
            Assert.IsFalse(FlowValue("IsGameOver"));
            foreach (Health enemy in GameObject.Find("Enemies").GetComponentsInChildren<Health>())
                Assert.IsTrue(enemy.TryDamage(1000f, enemy.Domain));
            yield return null;
            Assert.IsTrue(FlowValue("IsClear"));
            Assert.IsFalse(FlowValue("IsGameOver"));
        }

        [UnityTest]
        public IEnumerator PlayerDead_EndsGameWithoutClear()
        {
            Health player = GameObject.Find("Player").GetComponent<Health>();
            player.GetComponent<PlayerLastStand>().enabled = false;   // single-hit defeat: no Last Stand save
            Assert.IsTrue(player.TryDamage(1000f, DamageDomain.Physical));
            yield return null;
            Assert.IsTrue(FlowValue("IsGameOver"));
            Assert.IsFalse(FlowValue("IsClear"));
        }
    }
}
