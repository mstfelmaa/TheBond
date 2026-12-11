using System.Collections;
using NUnit.Framework;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Black-box Play Mode checks on CombatTest.unity. Gameplay scripts live in Assembly-CSharp,
    /// which test assemblies cannot reference, so these tests observe GameObjects by name.
    /// </summary>
    public class CombatTestScenePlayModeTests
    {
        const string ScenePath = "Assets/Scenes/Development/CombatTest.unity";

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("CombatTest scene tests run in the editor only.");
            yield break;
#endif
        }

        static GameObject Find(string name)
        {
            GameObject go = GameObject.Find(name);
            Assert.IsNotNull(go, $"'{name}' missing from CombatTest scene");
            return go;
        }

        static void Disable(Transform t, string behaviourType)
        {
            var b = t.GetComponent(behaviourType) as Behaviour;
            Assert.IsNotNull(b, $"{t.name} has no {behaviourType}");
            b.enabled = false;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        [UnityTest]
        public IEnumerator Partner_StaysNearMovingPlayerFixture()
        {
            Transform player = Find("PlayerFixture").transform;
            Transform partner = Find("DigitalPartner").transform;
            Vector3 playerStart = player.position;
            float worst = 0f;

            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                yield return null;
                if (t > 1f)
                    worst = Mathf.Max(worst, Flat(player.position, partner.position));
            }

            Assert.Greater(Flat(playerStart, player.position), 1f, "player fixture should be moving (orbit)");
            Assert.Less(worst, 3.5f, "partner drifted too far from the player it follows");
        }

        [UnityTest]
        public IEnumerator Partner_SnapsBackWhenPlayerTeleportsFar()
        {
            Transform player = Find("PlayerFixture").transform;
            Transform partner = Find("DigitalPartner").transform;
            Disable(player, "FixtureMover");
            yield return null;

            player.position = new Vector3(9f, player.position.y, 9f);
            partner.position = new Vector3(-9f, partner.position.y, -9f) + Vector3.left * 15f;
            yield return null;
            yield return null;

            Assert.Less(Flat(player.position, partner.position), 3f, "partner should snap back so it is always available");
        }

        [UnityTest]
        public IEnumerator PhysicalEnemies_PursuePlayer_DigitalEnemies_PursuePartner()
        {
            Transform player = Find("PlayerFixture").transform;
            Transform partner = Find("DigitalPartner").transform;
            Disable(player, "FixtureMover");
            Disable(player, "PhysicalDamageFixture"); // let physical enemies live to reach melee range
            Disable(partner, "PartnerAutoAttack"); // let digital enemies live for the pursuit measurement
            yield return null;

            var physical = new[] { Find("PhysicalEnemy_1").transform, Find("PhysicalEnemy_2").transform, Find("PhysicalEnemy_3").transform };
            var digital = new[] { Find("DigitalEnemy_1").transform, Find("DigitalEnemy_2").transform, Find("DigitalEnemy_3").transform };
            var physStart = new float[3];
            var digStart = new float[3];
            for (int i = 0; i < 3; i++)
            {
                physStart[i] = Flat(physical[i].position, player.position);
                digStart[i] = Flat(digital[i].position, partner.position);
            }

            yield return new WaitForSeconds(1.5f);

            for (int i = 0; i < 3; i++)
            {
                Assert.Less(Flat(physical[i].position, player.position), physStart[i] - 2f, $"{physical[i].name} is not closing on the player");
                Assert.Less(Flat(digital[i].position, partner.position), digStart[i] - 1.5f, $"{digital[i].name} is not closing on the partner");
            }

            yield return new WaitForSeconds(5f);
            for (int i = 0; i < 3; i++)
            {
                Assert.Less(Flat(physical[i].position, player.position), 1.6f, $"{physical[i].name} should reach melee range");
                Assert.GreaterOrEqual(Flat(physical[i].position, player.position), 1.2f, $"{physical[i].name} should stop at its stopping distance");
            }
        }

        [UnityTest]
        public IEnumerator Damage_DomainsCannotCrossDamage()
        {
            var physical = Find("PhysicalEnemy_1").GetComponent<Health>();
            var digital = Find("DigitalEnemy_1").GetComponent<Health>();
            var player = Find("PlayerFixture").GetComponent<Health>();
            var partner = Find("DigitalPartner").GetComponent<Health>();
            yield return null;

            Assert.AreEqual(DamageDomain.Physical, physical.Domain);
            Assert.AreEqual(DamageDomain.Digital, digital.Domain);
            Assert.AreEqual(DamageDomain.Physical, player.Domain);
            Assert.AreEqual(DamageDomain.Digital, partner.Domain);
            Assert.IsFalse(physical.TryDamage(5f, DamageDomain.Digital), "digital damage must not hurt a physical enemy");
            Assert.IsFalse(digital.TryDamage(5f, DamageDomain.Physical), "physical damage must not hurt a digital enemy");
        }

        [UnityTest]
        public IEnumerator PhysicalEnemies_DamagePlayer_PartnerNeverHurtsThem()
        {
            Transform playerT = Find("PlayerFixture").transform;
            Disable(playerT, "FixtureMover");
            Disable(playerT, "PhysicalDamageFixture");
            var player = playerT.GetComponent<Health>();
            var physical = new[] { Find("PhysicalEnemy_1").GetComponent<Health>(), Find("PhysicalEnemy_2").GetComponent<Health>(), Find("PhysicalEnemy_3").GetComponent<Health>() };
            var partner = Find("DigitalPartner").GetComponent<Health>();

            yield return new WaitForSeconds(8f);

            Assert.Less(player.CurrentHealth, player.MaxHealth, "physical enemies should have damaged the player");
            foreach (Health h in physical)
                Assert.AreEqual(h.MaxHealth, h.CurrentHealth, $"{h.name} must not take damage from the digital partner");
            Assert.AreEqual(partner.MaxHealth, partner.CurrentHealth, "first slice: nothing damages the partner");
        }

        [UnityTest]
        public IEnumerator Partner_ClearsDigitalEnemies_AndDeadEnemiesAreRemoved()
        {
            Transform playerT = Find("PlayerFixture").transform;
            Disable(playerT, "PhysicalDamageFixture");
            var digital = Find("DigitalEnemy_1").GetComponent<Health>();
            bool died = false;
            digital.Died += _ => died = true;

            for (float t = 0f; t < 20f && GameObject.Find("DigitalEnemy_1") != null | GameObject.Find("DigitalEnemy_2") != null | GameObject.Find("DigitalEnemy_3") != null; t += Time.deltaTime)
                yield return null;

            Assert.IsTrue(died, "DigitalEnemy_1 should have died");
            for (int i = 1; i <= 3; i++)
                Assert.IsNull(GameObject.Find($"DigitalEnemy_{i}"), $"DigitalEnemy_{i} should be killed by the partner and removed");
            for (int i = 1; i <= 3; i++)
                Assert.IsNotNull(GameObject.Find($"PhysicalEnemy_{i}"), "partner must not kill physical enemies");
            Assert.IsNotNull(GameObject.Find("DigitalPartner"), "partner must remain available");
        }

        [UnityTest]
        public IEnumerator Arena_CanBeFullyCleared()
        {
            for (float t = 0f; t < 30f && GameObject.Find("Enemies").transform.childCount > 0; t += Time.deltaTime)
                yield return null;

            Assert.AreEqual(0, GameObject.Find("Enemies").transform.childCount, "all physical and digital enemies should be dead and removed");
            Assert.IsFalse(Find("PlayerFixture").GetComponent<Health>().IsDead);
            Assert.IsNotNull(GameObject.Find("DigitalPartner"));
        }
    }
}
