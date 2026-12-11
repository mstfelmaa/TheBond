using System.Collections;
using NUnit.Framework;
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
            player.GetComponent<MonoBehaviour>().enabled = false; // freeze fixture mover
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
            player.GetComponent<MonoBehaviour>().enabled = false; // hold still for a clean measurement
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
    }
}
