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
    /// The rigged partner and security robot: controllers, states, and that gameplay drives them
    /// (CombatTest scene, prefab instances). Gameplay types are read by name/reflection.
    /// </summary>
    public class CombatAnimationPlayModeTests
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

        static Behaviour Comp(GameObject go, string type)
        {
            var c = go.GetComponent(type) as Behaviour;
            Assert.IsNotNull(c, $"{go.name} lacks {type}");
            return c;
        }

        static Animator ModelAnimator(GameObject actor, string expectedController)
        {
            Animator a = actor.transform.Find("Model").GetComponentInChildren<Animator>();
            Assert.IsNotNull(a, $"{actor.name} has no Animator under Model");
            Assert.IsNotNull(a.runtimeAnimatorController);
            Assert.AreEqual(expectedController, a.runtimeAnimatorController.name);
            Assert.IsFalse(a.applyRootMotion, "root motion must stay off; gameplay owns movement");
            Assert.IsNotNull(a.GetComponentInChildren<SkinnedMeshRenderer>(), "model should be skinned");
            return a;
        }

        static bool InState(Animator a, string state)
        {
            int h = Animator.StringToHash(state);
            return a.GetCurrentAnimatorStateInfo(0).shortNameHash == h
                || (a.IsInTransition(0) && a.GetNextAnimatorStateInfo(0).shortNameHash == h);
        }

        static IEnumerator WaitFor(Animator a, string state, float timeout)
        {
            for (float t = 0f; t < timeout && !InState(a, state); t += Time.deltaTime)
                yield return null;
        }

        static void FreezePlayer()
        {
            GameObject player = Find("PlayerFixture");
            Comp(player, "FixtureMover").enabled = false;
            Comp(player, "PhysicalDamageFixture").enabled = false;
        }

        [UnityTest]
        public IEnumerator Partner_SurrealCore_RingsCounterRotate_AndFlareOnAttack()
        {
            FreezePlayer();
            GameObject partner = Find("DigitalPartner");
            Transform model = partner.transform.Find("Model");
            Assert.AreEqual(1, model.childCount, "only the SurrealCore should sit under Model");
            Transform core = model.GetChild(0);
            Assert.AreEqual("CHR_Partner_SurrealCore", core.name);
            foreach (string part in new[] { "Core", "Ring_Inner", "Ring_Mid", "Ring_Outer", "Capricorn_Crest", "Orbit_Shards" })
                Assert.IsNotNull(core.Find(part), $"SurrealCore lacks {part}");
            Assert.IsNull(partner.GetComponentInChildren<Animator>(), "the core is procedural, not an Animator rig");
            Component motion = core.GetComponent("PartnerSurrealCoreMotion");
            Assert.IsNotNull(motion);

            Quaternion inner0 = core.Find("Ring_Inner").localRotation, mid0 = core.Find("Ring_Mid").localRotation, outer0 = core.Find("Ring_Outer").localRotation;
            Vector3 shards0 = core.Find("Orbit_Shards").localEulerAngles;
            Behaviour attack = Comp(partner, "PartnerAutoAttack");
            attack.enabled = false;
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(Quaternion.Angle(inner0, core.Find("Ring_Inner").localRotation), 5f, "inner ring rotates");
            Assert.Greater(Quaternion.Angle(mid0, core.Find("Ring_Mid").localRotation), 5f, "mid ring rotates");
            Assert.Greater(Quaternion.Angle(outer0, core.Find("Ring_Outer").localRotation), 5f, "outer ring rotates");
            Assert.AreNotEqual(shards0, core.Find("Orbit_Shards").localEulerAngles, "shards orbit");
            // Counter-rotation: inner and mid spin in opposite directions.
            float innerSpeed = (float)motion.GetType().GetField("innerSpeed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(motion);
            float midSpeed = (float)motion.GetType().GetField("midSpeed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(motion);
            Assert.Less(innerSpeed * midSpeed, 0f, "rings counter-rotate");

            int flares = (int)motion.GetType().GetProperty("FlareCount").GetValue(motion);
            attack.enabled = true;
            var countProp = attack.GetType().GetProperty("SuccessfulAttacks");
            int before = (int)countProp.GetValue(attack);
            bool sawFlare = false;
            Vector3 ringScale = core.Find("Ring_Outer").localScale;
            for (float t = 0f; t < 12f && !sawFlare; t += Time.deltaTime)
            {
                yield return null;
                if ((int)countProp.GetValue(attack) > before)
                    sawFlare = (bool)motion.GetType().GetProperty("IsFlaring").GetValue(motion);
            }
            Assert.IsTrue(sawFlare, "core should flare when an attack lands");
            yield return null; // the flare is applied in LateUpdate
            Assert.Greater((int)motion.GetType().GetProperty("FlareCount").GetValue(motion), flares);
            Assert.Greater(core.Find("Ring_Outer").localScale.x, ringScale.x * 1.02f, "rings expand during the flare");
        }

        [UnityTest]
        public IEnumerator Robot_Animator_Idle_Run_Hit_Death()
        {
            FreezePlayer();
            Comp(Find("DigitalPartner"), "PartnerAutoAttack").enabled = false;
            GameObject robot = Find("PhysicalEnemy_1");
            Animator a = ModelAnimator(robot, "AC_SecurityRobot");
            foreach (string s in new[] { "Idle", "Walk", "Run", "Attack", "Hit", "Death" })
                Assert.IsTrue(a.HasState(0, Animator.StringToHash(s)), $"AC_SecurityRobot lacks state {s}");
            Assert.IsNotNull(robot.GetComponent("EnemyHitFlash"));

            Behaviour pursuer = Comp(robot, "EnemyPursuer");
            pursuer.enabled = false;
            yield return WaitFor(a, "Idle", 3f);
            Assert.IsTrue(InState(a, "Idle"), "robot should idle when standing still");

            // Put the target far away so the robot pursues at full speed.
            Find("PlayerFixture").transform.position = robot.transform.position + new Vector3(0f, 0f, 9f);
            pursuer.enabled = true;
            yield return WaitFor(a, "Run", 3f);
            Assert.IsTrue(InState(a, "Run"), "robot should run while pursuing");

            Health health = robot.GetComponent<Health>();
            Assert.IsTrue(health.TryDamage(5f, DamageDomain.Physical));
            yield return WaitFor(a, "Hit", 0.3f);
            Assert.IsTrue(InState(a, "Hit"), "robot should play Hit on accepted damage");

            Assert.IsTrue(health.TryDamage(1000f, DamageDomain.Physical));
            yield return WaitFor(a, "Death", 0.3f);
            Assert.IsTrue(InState(a, "Death"), "robot should play Death when it dies");
        }
    }
}
