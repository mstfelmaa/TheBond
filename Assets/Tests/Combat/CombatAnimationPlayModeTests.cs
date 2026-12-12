using System.Collections;
using NUnit.Framework;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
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

        // ------------------------------------------------------------------ non-sliding locomotion

        static GameObject SpawnPrefab(string name, Vector3 at)
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/" + name + ".prefab");
            Assert.IsNotNull(prefab, name);
            return Object.Instantiate(prefab, at, Quaternion.identity);
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        static object Prop(object o, string name) => o.GetType().GetProperty(name).GetValue(o);
        static float PropF(object o, string name) => System.Convert.ToSingle(Prop(o, name));

        /// <summary>Moves <paramref name="go"/> along <paramref name="dir"/> at <paramref name="speed"/> m/s for <paramref name="seconds"/>.</summary>
        static IEnumerator Drive(GameObject go, Vector3 dir, float speed, float seconds, System.Action each = null)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                go.transform.position += dir.normalized * speed * Time.deltaTime;
                each?.Invoke();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Robot_AnimatorSpeed_FollowsRealGroundSpeed_AndPlaybackMatchesFeet()
        {
            FreezePlayer();
            GameObject robot = SpawnPrefab("PhysicalEnemy", new Vector3(300f, 0f, 300f));
            ((Behaviour)robot.GetComponent("EnemyPursuer")).enabled = false;
            var driver = robot.GetComponent("EnemyAnimatorDriver");
            Animator a = robot.GetComponentInChildren<Animator>();
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(0f, PropF(driver, "Speed"), 0.0001f, "standing = exactly zero speed");
            Assert.AreEqual(1f, a.speed, 0.0001f, "idle plays at normal rate");
            Assert.AreEqual(0f, a.GetFloat("Speed"), 0.0001f);

            foreach (float v in new[] { 1.8f, 2.8f, 4.5f })
            {
                yield return Drive(robot, Vector3.forward, v, 0.9f);
                float speed = PropF(driver, "Speed");
                Assert.AreEqual(v, speed, v * 0.12f, $"animator speed follows real travel at {v} m/s");
                float clip = v >= PropF(driver, "RunThreshold") ? PropF(driver, "RunGroundSpeed") : PropF(driver, "WalkGroundSpeed");
                Assert.AreEqual(v / clip, a.speed, 0.15f, $"playback rate scales so feet match {v} m/s");
                Assert.AreEqual(v, a.speed * clip, v * 0.15f, "feet speed = ground speed");
            }
            Assert.IsTrue(InState(a, "Run"), "runs at 4.5 m/s");

            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0f, PropF(driver, "Speed"), 0.0001f, "stops dead: no sliding feet");
            Assert.AreEqual(1f, a.speed, 0.0001f);
            yield return WaitFor(a, "Idle", 2f);
            Assert.IsTrue(InState(a, "Idle"));
            Object.Destroy(robot);
        }

        [UnityTest]
        public IEnumerator Robot_HoldingInRange_DoesNotDriftOrSlideInIdle()
        {
            FreezePlayer();
            GameObject player = Find("PlayerFixture");
            GameObject robot = SpawnPrefab("PhysicalEnemy", new Vector3(320f, 0f, 300f));
            GameObject buddy = SpawnPrefab("PhysicalEnemy", new Vector3(320.9f, 0f, 300f)); // crowd pressure
            var pursuer = robot.GetComponent("EnemyPursuer");
            pursuer.GetType().GetMethod("SetTarget").Invoke(pursuer, new object[] { player.transform });
            buddy.GetComponent("EnemyPursuer").GetType().GetMethod("SetTarget").Invoke(buddy.GetComponent("EnemyPursuer"), new object[] { player.transform });
            player.transform.position = new Vector3(320.4f, 0f, 301.1f);
            yield return new WaitForSeconds(1.2f);
            Vector3 p0 = robot.transform.position;
            var driver = robot.GetComponent("EnemyAnimatorDriver");
            float maxSpeed = 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime) { maxSpeed = Mathf.Max(maxSpeed, PropF(driver, "Speed")); yield return null; }
            Vector3 d = robot.transform.position - p0; d.y = 0f;
            Assert.Less(d.magnitude, 0.1f, "a holding enemy stands still");
            Assert.AreEqual(0f, PropF(driver, "Speed"), 0.0001f);
            Assert.Less(PropF(pursuer, "ActualSpeed"), 0.15f);
            Object.Destroy(robot); Object.Destroy(buddy);
        }

        [UnityTest]
        public IEnumerator HeavyMech_StompsInStepWithRealTravel_TiltsChassis_NoStepsStanding()
        {
            FreezePlayer();
            GameObject mech = SpawnPrefab("HeavyEnforcerEnemy", new Vector3(340f, 0f, 300f));
            ((Behaviour)mech.GetComponent("EnemyPursuer")).enabled = false;
            var motion = mech.transform.Find("Model").GetComponent("ProceduralModelMotion");
            Assert.AreEqual("MechStomp", Prop(motion, "CurrentMode").ToString());
            Transform model = mech.transform.Find("Model");
            yield return new WaitForSeconds(0.3f);
            int steps0 = (int)Prop(motion, "Footfalls");
            float maxPitch = 0f, minY = float.MaxValue, maxY = float.MinValue;
            yield return Drive(mech, Vector3.forward, 1.95f, 2f, () =>
            {
                maxPitch = Mathf.Max(maxPitch, PropF(motion, "PitchDegrees"));
                minY = Mathf.Min(minY, model.localPosition.y); maxY = Mathf.Max(maxY, model.localPosition.y);
            });
            float travelled = 1.95f * 2f;
            float stride = (float)motion.GetType().GetField("strideLength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(motion);
            int steps = (int)Prop(motion, "Footfalls") - steps0;
            Assert.AreEqual(travelled / (stride * 0.5f), steps, 1.5f, "one footfall per half stride of real travel");
            Assert.Greater(maxPitch, 2f, "chassis tilts into travel");
            Assert.Greater(maxY - minY, 0.04f, "weighty bob/stomp");

            yield return new WaitForSeconds(0.6f);
            int still = (int)Prop(motion, "Footfalls");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(still, (int)Prop(motion, "Footfalls"), "no steps while standing");
            Assert.Less(PropF(motion, "Strength"), 0.1f);
            Object.Destroy(mech);
        }

        [UnityTest]
        public IEnumerator DigitalEnemy_BanksAndPulsesWhileMoving()
        {
            FreezePlayer();
            GameObject orb = SpawnPrefab("DigitalEnemy", new Vector3(360f, 0f, 300f));
            ((Behaviour)orb.GetComponent("EnemyPursuer")).enabled = false;
            var motion = orb.transform.Find("Model").GetComponent("ProceduralModelMotion");
            Assert.AreEqual("DigitalOrbit", Prop(motion, "CurrentMode").ToString());
            yield return new WaitForSeconds(0.4f);
            Assert.Less(Mathf.Abs(PropF(motion, "RollDegrees")), 2f, "level while hovering in place");
            float maxRoll = 0f, maxPulse = 1f;
            yield return Drive(orb, orb.transform.right, 2.25f, 1.2f, () =>
            {
                maxRoll = Mathf.Max(maxRoll, Mathf.Abs(PropF(motion, "RollDegrees")));
                maxPulse = Mathf.Max(maxPulse, PropF(motion, "PulseScale"));
            });
            Assert.Greater(maxRoll, 6f, "banks into sideways travel");
            Assert.Greater(maxPulse, 1.02f, "pulses while moving");
            Assert.Greater(PropF(motion, "Strength"), 0.5f);
            Object.Destroy(orb);
        }
    }
}
