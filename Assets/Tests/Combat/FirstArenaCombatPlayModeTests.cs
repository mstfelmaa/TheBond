using System.Collections;
using System.Linq;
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
    /// Read-only COMBAT checks on the integrated FirstArena scene (the scene is loaded, never saved).
    /// </summary>
    public class FirstArenaCombatPlayModeTests
    {
        const string ScenePath = "Assets/Scenes/Game/FirstArena.unity";
        // FirstArena corridor: inner X -10..46, Z -6..6 (56 x 12 m).
        const float ArenaMinX = -10f, ArenaMaxX = 46f, ArenaHalfWidthZ = 6f;

        [UnitySetUp]
        public IEnumerator LoadArena()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
#else
            Assert.Ignore("FirstArena tests run in the editor only.");
            yield break;
#endif
        }

        static Health[] Enemies(DamageDomain domain) => Object.FindObjectsByType<Health>(FindObjectsSortMode.None)
            .Where(h => (h.name == "PhysicalEnemy" || h.name == "DigitalEnemy") && h.Domain == domain).ToArray();

        static void Teleport(Transform t, Vector3 position)
        {
            var controller = t.GetComponent<CharacterController>();
            if (controller) controller.enabled = false;
            t.position = position;
            if (controller) controller.enabled = true;
        }

        [UnityTest]
        public IEnumerator Partner_StaysInsideArena_WhenPlayerHugsWalls()
        {
            Transform player = GameObject.Find("Player").transform;
            Transform partner = GameObject.Find("DigitalPartner").transform;
            // Disable enemies so they cannot push the scenario around.
            foreach (Health enemy in Enemies(DamageDomain.Physical).Concat(Enemies(DamageDomain.Digital)))
                enemy.gameObject.SetActive(false);

            // FirstArena is a 56 x 12 m corridor (inner X -10..46, Z -6..6): hug both side walls and both ends.
            Vector3[] spots = { new Vector3(-9.3f, 0f, -5.2f), new Vector3(-9.3f, 0f, 0f), new Vector3(18f, 0f, -5.2f), new Vector3(18f, 0f, 5.2f), new Vector3(45.3f, 0f, 5.2f) };
            foreach (Vector3 spot in spots)
            {
                Teleport(player, spot);
                for (float t = 0f; t < 2.5f; t += Time.deltaTime)
                    yield return null;
                Vector3 p = partner.position;
                Assert.That(p.x > ArenaMinX && p.x < ArenaMaxX && Mathf.Abs(p.z) < ArenaHalfWidthZ,
                    $"Partner left the arena at {p} while the player stood at {player.position}");
                Assert.Less(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(player.position.x, player.position.z)), 3f,
                    "Partner should still stay close to the player");
            }
        }

        [UnityTest]
        public IEnumerator IdleArena_PartnerClearsDigital_DomainsStayIsolated()
        {
            Health partner = GameObject.Find("DigitalPartner").GetComponent<Health>();
            Health[] physical = Enemies(DamageDomain.Physical);
            Assert.AreEqual(3, physical.Length);
            Assert.AreEqual(3, Enemies(DamageDomain.Digital).Length);

            for (float t = 0f; t < 8f && Enemies(DamageDomain.Digital).Length > 0; t += Time.deltaTime)
                yield return null;

            Assert.AreEqual(0, Enemies(DamageDomain.Digital).Length, "Partner should kill and remove every digital enemy");
            foreach (Health enemy in physical)
                Assert.AreEqual(enemy.MaxHealth, enemy.CurrentHealth, "Partner must never damage physical enemies");
            Assert.AreEqual(partner.MaxHealth, partner.CurrentHealth, "Digital enemies do not damage the partner in this slice");
        }

        [UnityTest]
        public IEnumerator Partner_DoesNotBlockPlayerMovement()
        {
            Transform player = GameObject.Find("Player").transform;
            Transform partner = GameObject.Find("DigitalPartner").transform;
            foreach (Health enemy in Enemies(DamageDomain.Physical).Concat(Enemies(DamageDomain.Digital)))
                enemy.gameObject.SetActive(false);
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                yield return null; // partner settles at its follow offset

            // Walk the player straight through the partner's spot, the way PlayerMotor moves it.
            var controller = player.GetComponent<CharacterController>();
            Vector3 start = player.position;
            Vector3 direction = Vector3.ProjectOnPlane(partner.position - start, Vector3.up).normalized;
            float travelled = 0f;
            for (int i = 0; i < 40; i++)
            {
                Vector3 before = player.position;
                controller.Move(direction * 0.1f);
                travelled += Vector3.Dot(player.position - before, direction);
                yield return null;
            }
            Assert.Greater(travelled, 3.5f, $"Player was blocked by the digital partner (moved {travelled:F2} m of 4 m)");
        }
    }
}
