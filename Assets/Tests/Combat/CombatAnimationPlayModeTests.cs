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
        public IEnumerator Partner_Animator_Idle_Run_Attack()
        {
            FreezePlayer();
            GameObject partner = Find("DigitalPartner");
            Animator a = ModelAnimator(partner, "AC_Partner");
            foreach (string s in new[] { "Idle", "Run", "Attack" })
                Assert.IsTrue(a.HasState(0, Animator.StringToHash(s)), $"AC_Partner lacks state {s}");
            Assert.IsTrue(a.isHuman, "partner should use its Humanoid avatar so the library clips retarget");

            Behaviour attack = Comp(partner, "PartnerAutoAttack");
            attack.enabled = false;
            yield return WaitFor(a, "Idle", 6f);
            Assert.IsTrue(InState(a, "Idle"), "partner should idle when not moving");

            // Moving the player makes the partner follow, which should read as running.
            GameObject player = Find("PlayerFixture");
            player.transform.position += new Vector3(6f, 0f, 0f);
            yield return WaitFor(a, "Run", 3f);
            Assert.IsTrue(InState(a, "Run"), "partner should run while following");

            attack.enabled = true;
            var countProp = attack.GetType().GetProperty("SuccessfulAttacks");
            int before = (int)countProp.GetValue(attack);
            bool sawAttack = false;
            for (float t = 0f; t < 12f && !sawAttack; t += Time.deltaTime)
            {
                yield return null;
                if ((int)countProp.GetValue(attack) > before) sawAttack |= InState(a, "Attack");
            }
            Assert.Greater((int)countProp.GetValue(attack), before, "partner never landed an attack");
            Assert.IsTrue(sawAttack, "partner Attack state should play when an attack lands");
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
