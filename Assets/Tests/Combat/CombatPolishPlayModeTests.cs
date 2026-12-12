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
    /// Combat feel checks on CombatTest.unity: partner beam, enemy hit flash, enemy spacing and cover avoidance.
    /// Gameplay scripts live in Assembly-CSharp, so these tests observe GameObjects and engine components only.
    /// </summary>
    public class CombatPolishPlayModeTests
    {
        const string ScenePath = "Assets/Scenes/Development/CombatTest.unity";

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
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

        static void Disable(GameObject go, string behaviourType)
        {
            var b = go.GetComponent(behaviourType) as Behaviour;
            Assert.IsNotNull(b, $"{go.name} has no {behaviourType}");
            b.enabled = false;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static bool AnyFlashing(GameObject enemy) =>
            enemy.transform.Find("Model").GetComponentsInChildren<Renderer>()
                .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer) // rigged models are skinned
                .Any(r => r.HasPropertyBlock()); // health bar uses its own block (outside Model)

        static void FreezePlayerFixture(GameObject player)
        {
            Disable(player, "FixtureMover");
            Disable(player, "PhysicalDamageFixture");
        }

        [UnityTest]
        public IEnumerator PartnerAttack_ShowsCyanBeamFromPartnerToDigitalTarget()
        {
            GameObject partner = Find("DigitalPartner");
            var beam = partner.GetComponent<LineRenderer>();
            Assert.IsNotNull(beam);
            var digital = new[] { "DigitalEnemy_1", "DigitalEnemy_2", "DigitalEnemy_3" }.Select(Find).ToArray();

            bool seen = false;
            for (float t = 0f; t < 10f && !seen; t += Time.deltaTime)
            {
                yield return null;
                if (!beam.enabled) continue;
                Vector3 start = beam.GetPosition(0), end = beam.GetPosition(1);
                Assert.Less(Flat(start, partner.transform.position), 0.5f, "beam should start at the partner");
                Assert.Greater(beam.widthMultiplier, 0f);
                Assert.IsTrue(digital.Any(d => d != null && Flat(end, d.transform.position) < 0.5f), "beam should end on a digital enemy");
                seen = true;
            }
            Assert.IsTrue(seen, "partner never showed its attack beam");

            Color c = beam.sharedMaterial.GetColor("_BaseColor");
            Assert.Greater(c.b, c.r, "beam should read cyan");
            Assert.Greater(c.g, c.r, "beam should read cyan");

            // The beam is brief.
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
                yield return null;
            Assert.IsFalse(beam.enabled && beam.widthMultiplier > 0.9f, "beam should fade out quickly");
        }

        [UnityTest]
        public IEnumerator ValidDamage_FlashesEnemyBriefly_WrongDomainDoesNot()
        {
            FreezePlayerFixture(Find("PlayerFixture"));
            Disable(Find("DigitalPartner"), "PartnerAutoAttack");
            GameObject physical = Find("PhysicalEnemy_1");
            GameObject digital = Find("DigitalEnemy_1");
            yield return null;
            Assert.IsFalse(AnyFlashing(physical));

            Assert.IsFalse(physical.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            yield return null;
            Assert.IsFalse(AnyFlashing(physical), "rejected cross-domain damage must not flash");

            Assert.IsTrue(physical.GetComponent<Health>().TryDamage(5f, DamageDomain.Physical));
            Assert.IsTrue(digital.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            yield return null;
            Assert.IsTrue(AnyFlashing(physical), "physical enemy should flash on a valid hit");
            Assert.IsTrue(AnyFlashing(digital), "digital enemy should flash on a valid hit");

            yield return new WaitForSeconds(0.25f);
            Assert.IsFalse(AnyFlashing(physical), "flash should end after ~0.1 s");
            Assert.IsFalse(AnyFlashing(digital), "flash should end after ~0.1 s");
        }

        [UnityTest]
        public IEnumerator StackedEnemies_SpreadApart()
        {
            GameObject player = Find("PlayerFixture");
            FreezePlayerFixture(player);
            Disable(Find("DigitalPartner"), "PartnerAutoAttack");
            var physical = new[] { "PhysicalEnemy_1", "PhysicalEnemy_2", "PhysicalEnemy_3" }.Select(n => Find(n).transform).ToArray();
            Vector3 stack = player.transform.position + new Vector3(0f, 0f, 6f);
            foreach (Transform e in physical)
                e.position = stack;

            yield return new WaitForSeconds(3f);

            for (int i = 0; i < physical.Length; i++)
                for (int j = i + 1; j < physical.Length; j++)
                    Assert.Greater(Flat(physical[i].position, physical[j].position), 0.8f,
                        $"{physical[i].name} and {physical[j].name} are still stacked");
            foreach (Transform e in physical)
                Assert.Less(Flat(e.position, player.transform.position), 2.4f, $"{e.name} should still close in on the player");
        }

        [UnityTest]
        public IEnumerator Pursuer_SteersAroundCover_InsteadOfPassingThroughOrSticking()
        {
            GameObject player = Find("PlayerFixture");
            FreezePlayerFixture(player);
            foreach (string n in new[] { "PhysicalEnemy_2", "PhysicalEnemy_3", "DigitalEnemy_1", "DigitalEnemy_2", "DigitalEnemy_3" })
                Find(n).SetActive(false);
            Transform enemy = Find("PhysicalEnemy_1").transform;

            Vector3 p = player.transform.position;
            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube); // stands in for a crate / server rack
            cover.name = "TestCover";
            cover.transform.position = p + new Vector3(0f, 1f, 3f);
            cover.transform.localScale = new Vector3(3f, 2f, 0.8f);
            Bounds coverBounds = cover.GetComponent<BoxCollider>().bounds;
            enemy.position = p + new Vector3(0f, 0f, 6f); // directly behind the cover, head-on

            // Typical time round the crate is ~2 s; 6 s is a wide deterministic margin. Reaching is
            // judged at the enemy's stopping distance (1.3 m) plus a small tolerance, not near the timeout.
            const float ReachDistance = 1.45f;
            float reachedAt = -1f;
            bool touchedCoverSide = false;
            for (float t = 0f; t < 6f && reachedAt < 0f; t += Time.deltaTime)
            {
                yield return null;
                Vector3 probe = enemy.position + Vector3.up * 0.8f;
                Assert.IsFalse(coverBounds.Contains(probe), $"enemy passed through the cover at {enemy.position}");
                touchedCoverSide |= Mathf.Abs(enemy.position.x - p.x) > 1.2f; // had to go round an end of the 3 m crate
                if (Flat(enemy.position, p) < ReachDistance)
                    reachedAt = t;
            }
            Assert.GreaterOrEqual(reachedAt, 0f, $"enemy got stuck behind cover at {enemy.position}");
            Assert.IsTrue(touchedCoverSide, "enemy should have gone around the end of the cover");
            Object.Destroy(cover);
        }
    }
}
