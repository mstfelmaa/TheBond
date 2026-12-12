#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>AC_Operative controller, PlayerAnimatorDriver transitions and the hand weapon mount.</summary>
    public class PlayerAnimatorPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private const string ControllerPath = "Assets/Prefabs/Player/AC_Operative.controller";
        private const string LibraryPath = "Assets/Models/Characters/Animated/AnimationLibrary_Unity_Standard.fbx";
        private const int Base = 0, Upper = 1;
        private readonly List<GameObject> spawned = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            yield return CoreTestScene.LoadIsolated();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) Object.Destroy(go);
            spawned.Clear();
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
        }

        private GameObject SpawnPlayer(Vector3 position)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = position + new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(20f, 0.2f, 20f);
            spawned.Add(floor);
            CoreTestScene.SyncPhysics();
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), position, Quaternion.identity);
            spawned.Add(go);
            return go;
        }

        private static bool InState(Animator a, int layer, string state) =>
            a.GetCurrentAnimatorStateInfo(layer).IsName(state) || (a.IsInTransition(layer) && a.GetNextAnimatorStateInfo(layer).IsName(state));

        private static IEnumerator WaitForState(Animator a, int layer, string state, float timeout, System.Action<bool> done)
        {
            for (float t = 0f; t < timeout; t += Time.deltaTime)
            {
                if (InState(a, layer, state)) { done(true); yield break; }
                yield return null;
            }
            done(InState(a, layer, state));
        }

        [Test]
        public void Controller_HasParametersLayersAndLibraryClips()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.IsNotNull(ctrl, "AC_Operative.controller missing");
            var p = ctrl.parameters.ToDictionary(x => x.name, x => x.type);
            Assert.AreEqual(AnimatorControllerParameterType.Float, p["Speed"]);
            Assert.AreEqual(AnimatorControllerParameterType.Trigger, p["Shoot"]);
            Assert.AreEqual(AnimatorControllerParameterType.Trigger, p["Hit"]);
            Assert.AreEqual(AnimatorControllerParameterType.Bool, p["IsDead"]);

            Assert.AreEqual(2, ctrl.layers.Length);
            Assert.AreEqual("Base", ctrl.layers[Base].name);
            Assert.AreEqual("UpperBody", ctrl.layers[Upper].name);
            Assert.IsNotNull(ctrl.layers[Upper].avatarMask, "upper body layer is masked so legs keep running");
            Assert.AreEqual(1f, ctrl.layers[Upper].defaultWeight);

            string lib = LibraryPath;
            var baseStates = ctrl.layers[Base].stateMachine.states.ToDictionary(s => s.state.name, s => s.state);
            var upperStates = ctrl.layers[Upper].stateMachine.states.ToDictionary(s => s.state.name, s => s.state);
            Assert.AreEqual("Idle", ctrl.layers[Base].stateMachine.defaultState.name);
            Assert.AreEqual("Aim", ctrl.layers[Upper].stateMachine.defaultState.name);
            void ClipIs(AnimatorState s, string clip)
            {
                var m = s.motion as AnimationClip;
                Assert.IsNotNull(m, s.name + " has no clip");
                Assert.AreEqual(clip, m.name, s.name);
                Assert.AreEqual(lib, AssetDatabase.GetAssetPath(m), s.name + " uses the shared library clip");
            }
            ClipIs(baseStates["Idle"], "Pistol_Idle");
            ClipIs(baseStates["Run"], "Run");
            ClipIs(baseStates["Death"], "Death");
            ClipIs(upperStates["Aim"], "Pistol_Idle");
            ClipIs(upperStates["Shoot"], "Shoot");
            ClipIs(upperStates["Hit"], "Hit");
            ClipIs(upperStates["Death"], "Death");
        }

        [UnityTest]
        public IEnumerator Driver_IdleRunShootHitDeath()
        {
            var player = SpawnPlayer(new Vector3(600f, 0f, 0f));
            var driver = player.GetComponent<PlayerAnimatorDriver>();
            Assert.IsNotNull(driver);
            Animator a = driver.Animator;
            Assert.IsNotNull(a);
            Assert.IsFalse(a.applyRootMotion);
            bool ok = false;

            yield return WaitForState(a, Base, "Idle", 1f, r => ok = r);
            Assert.IsTrue(ok, "starts in Idle");
            Assert.IsTrue(InState(a, Upper, "Aim"), "upper body starts in Aim");

            // Idle -> Run (dash gives the motor a real velocity) -> Idle
            Assert.IsTrue(player.GetComponent<PlayerMotor>().TryDash(Vector3.right));
            yield return WaitForState(a, Base, "Run", 0.3f, r => ok = r);
            Assert.IsTrue(ok, "Speed from PlayerMotor.Velocity drives Idle -> Run");
            Assert.Greater(a.GetFloat(PlayerAnimatorDriver.SpeedId), 0.2f);
            yield return WaitForState(a, Base, "Idle", 1.5f, r => ok = r);
            Assert.IsTrue(ok, "Run -> Idle once the player stops");

            // Shoot (upper body)
            player.GetComponent<PlayerAim>().SetAimPoint(player.transform.position + new Vector3(0f, 1f, 10f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            yield return WaitForState(a, Upper, "Shoot", 0.3f, r => ok = r);
            Assert.IsTrue(ok, "PlayerShooter.Fired -> Shoot");
            Assert.IsTrue(InState(a, Base, "Idle"), "legs keep their base state while shooting");
            yield return WaitForState(a, Upper, "Aim", 1.5f, r => ok = r);
            Assert.IsTrue(ok, "Shoot returns to Aim");

            // Hit (upper body), only for accepted damage
            var health = player.GetComponent<Health>();
            while (health.IsInvulnerable) yield return null; // the earlier dash's i-frames
            Assert.IsTrue(health.TryDamage(10f, DamageDomain.Physical));
            yield return WaitForState(a, Upper, "Hit", 0.3f, r => ok = r);
            Assert.IsTrue(ok, "PlayerHitFlash.Damaged -> Hit");
            yield return WaitForState(a, Upper, "Aim", 1.5f, r => ok = r);
            Assert.IsTrue(ok, "Hit returns to Aim");

            // Death (both layers). Last Stand would cancel the first fatal hit; this test covers the death path.
            var lastStand = health.GetComponent<PlayerLastStand>();
            if (lastStand != null) lastStand.enabled = false;
            Assert.IsTrue(health.TryDamage(1000f, DamageDomain.Physical));
            yield return WaitForState(a, Base, "Death", 0.3f, r => ok = r);
            Assert.IsTrue(ok, "Health.Died -> Death");
            Assert.IsTrue(a.GetBool(PlayerAnimatorDriver.IsDeadId));
            Assert.IsTrue(driver.IsDead);
            yield return WaitForState(a, Upper, "Death", 0.3f, r => ok = r);
            Assert.IsTrue(ok, "upper body also plays Death");
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(InState(a, Base, "Death"), "stays dead");
        }

        [UnityTest]
        public IEnumerator WeaponMount_KeepsGunOnRightHand_FacingForward()
        {
            var player = SpawnPlayer(new Vector3(640f, 0f, 0f));
            Animator a = player.GetComponent<PlayerAnimatorDriver>().Animator;
            var mount = player.GetComponent<PlayerWeaponMount>();
            Transform socket = player.transform.Find("Visual/WeaponSocket_R");
            Transform muzzle = socket.Find("Muzzle");
            Transform hand = a.GetBoneTransform(HumanBodyBones.RightHand);
            Assert.IsNotNull(hand);
            Assert.AreSame(hand, mount.Hand);

            for (int i = 0; i < 10; i++) yield return null;
            yield return new WaitForEndOfFrame();

            Vector3 local = player.transform.InverseTransformPoint(socket.position);
            Assert.That(Vector3.Distance(socket.position, hand.position), Is.LessThan(0.12f), "gun sits in the right hand");
            // PR #40's 1.87 m Corpo Operative holds the pistol at chest height (measured ~1.51 m).
            Assert.That(local.y, Is.InRange(1.3f, 1.7f), "gun at hand height in the pistol pose");
            Assert.Greater(local.z, 0.25f, "gun held in front of the body");
            Assert.That(Vector3.Angle(socket.forward, player.transform.forward), Is.LessThan(0.5f), "socket faces +Z");
            Assert.That(Vector3.Angle(muzzle.forward, player.transform.forward), Is.LessThan(0.5f), "muzzle faces +Z");
            Assert.Greater(player.transform.InverseTransformPoint(muzzle.position).z, local.z, "muzzle ahead of the grip");

            // Aim sideways: the whole player turns, the gun and muzzle follow
            player.GetComponent<PlayerAim>().SetAimPoint(player.transform.position + new Vector3(10f, 1f, 0f));
            for (int i = 0; i < 3; i++) yield return null;
            yield return new WaitForEndOfFrame();
            Assert.That(Vector3.Angle(muzzle.forward, Vector3.right), Is.LessThan(0.5f), "muzzle turns with the aim");
            Assert.That(Vector3.Distance(socket.position, hand.position), Is.LessThan(0.12f));

            // The laser starts at the muzzle and a shot leaves from it
            var laserLine = player.GetComponentInChildren<PlayerAimLaser>().GetComponent<LineRenderer>();
            Assert.That(Vector3.Distance(laserLine.GetPosition(0), muzzle.position), Is.LessThan(0.001f));
            PlayerProjectile shot = player.GetComponent<PlayerShooter>().TryFire();
            Assert.IsNotNull(shot);
            Assert.That(Vector3.Distance(shot.transform.position, muzzle.position), Is.LessThan(0.1f), "shot spawns at the muzzle (recoil may have moved it ~6 cm)");
        }
    }
}
#endif
