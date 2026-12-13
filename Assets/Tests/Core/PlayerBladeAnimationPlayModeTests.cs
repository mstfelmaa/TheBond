#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>
    /// Katana grip and swing animation: the Melee Blade sits in a raised diagonal guard (not a flat forward dagger)
    /// while the guns stay locked along +Z; LMB slashes alternate a right-to-left cut and a left-to-right
    /// counter-cut and ease back to the guard; RMB Whirlwind spins the blade (and body) a full 360 degrees.
    /// </summary>
    public class PlayerBladeAnimationPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private readonly List<GameObject> spawned = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            Time.timeScale = 1f;
            PlayerUpgradeRun.Reset();
            yield return CoreTestScene.LoadIsolated();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) Object.Destroy(go);
            spawned.Clear();
            foreach (var f in Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None)) if (f != null) Object.Destroy(f.gameObject);
            PlayerUpgradeRun.Reset();
            RunEconomy.ResetMetaForTests();
            Time.timeScale = 1f;
        }

        private GameObject SpawnPlayer(Vector3 position)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = position + new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(40f, 0.2f, 40f);
            spawned.Add(floor);
            CoreTestScene.SyncPhysics();
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), position, Quaternion.identity);
            spawned.Add(go);
            go.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            return go;
        }

        private static void UnlockAll()
        {
            RunEconomy.AddCpu(RunEconomy.ShotgunCost + RunEconomy.MeleeBladeCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
        }

        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        /// <summary>Blade tip direction in the body-facing (Visual) frame.</summary>
        private static Vector3 LocalTip(Transform socket) => socket.parent.InverseTransformDirection(socket.forward);

        [Test]
        public void Prefab_HasBladeAnimator_WiredToMount_AndHiltSeatedInSocket()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var blade = prefab.GetComponent<PlayerBladeAnimator>();
            Assert.IsNotNull(blade, "Player.prefab carries PlayerBladeAnimator");
            var mount = prefab.GetComponent<PlayerWeaponMount>();
            Assert.AreSame(blade, new SerializedObject(mount).FindProperty("bladeAnimator").objectReferenceValue);
            var order = typeof(PlayerBladeAnimator).GetCustomAttributes(typeof(DefaultExecutionOrder), false);
            Assert.AreEqual(60, ((DefaultExecutionOrder)order[0]).order, "runs right after PlayerWeaponMount (50)");
            Transform model = prefab.transform.Find("Visual/WeaponSocket_R/WPN_MeleeBlade");
            Assert.AreEqual(Quaternion.identity, model.localRotation, "no baked dagger rotation on the model");
            Assert.That(model.localPosition.z, Is.InRange(0.02f, 0.08f), "hilt middle, not the blade, sits on the grip");
            foreach (var gun in new[] { "WPN_Handgun", "WPN_Shotgun" })
            {
                Transform g = prefab.transform.Find("Visual/WeaponSocket_R/" + gun);
                Assert.AreEqual(Vector3.zero, g.localPosition, gun + " untouched");
                Assert.AreEqual(Quaternion.identity, g.localRotation, gun + " untouched");
            }
        }

        [UnityTest]
        public IEnumerator EquippedBlade_UsesSamuraiGuard_GunsStayStraightAlongZ()
        {
            UnlockAll();
            var player = SpawnPlayer(new Vector3(2100f, 0f, 0f));
            var blade = player.GetComponent<PlayerBladeAnimator>();
            var mount = player.GetComponent<PlayerWeaponMount>();
            Transform socket = player.transform.Find("Visual/WeaponSocket_R");
            Transform visual = socket.parent;
            yield return Frames(3);

            Assert.IsFalse(blade.DrivesSocket, "handgun: no katana pose");
            Assert.IsFalse(mount.YieldingToBlade);
            Assert.That(Vector3.Angle(socket.forward, visual.forward), Is.LessThan(0.5f), "handgun along +Z");

            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return Frames(2);
            Assert.That(Vector3.Angle(socket.forward, visual.forward), Is.LessThan(0.5f), "shotgun along +Z");

            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return Frames(3);
            Assert.IsTrue(blade.DrivesSocket);
            Assert.IsTrue(mount.YieldingToBlade, "mount composes the blade pose");
            Vector3 tip = LocalTip(socket);
            Assert.Greater(Vector3.Angle(tip, Vector3.forward), 35f, "not a flat forward dagger");
            Assert.Greater(Vector3.Angle(tip, Vector3.up), 20f, "not pointing straight up either");
            Assert.Greater(tip.y, 0.5f, "blade raised diagonally upward");
            Assert.Greater(tip.z, 0.3f, "tip still forward toward the threat (chudan)");
            Assert.Less(tip.x, -0.1f, "angled across the body");
            Quaternion dagger = Quaternion.Euler(90f, 0f, 0f);
            Assert.Greater(Quaternion.Angle(blade.CurrentBladeLocalRotation, dagger), 45f, "not the old +90 X rotation");
            Assert.Less(Quaternion.Angle(socket.localRotation, blade.GuardRotation), 6f, "socket holds the guard (plus breathing sway)");
            var hand = mount.Hand;
            if (hand != null) Assert.Less(Vector3.Distance(socket.position, hand.position), 0.2f, "hilt stays in the right fist");

            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Handgun));
            yield return Frames(2);
            Assert.IsFalse(mount.YieldingToBlade);
            Assert.That(Vector3.Angle(socket.forward, visual.forward), Is.LessThan(0.5f), "back to straight +Z for the gun");
        }

        [UnityTest]
        public IEnumerator Slashes_AlternateRightToLeftAndLeftToRight_ThenReturnToGuard()
        {
            UnlockAll();
            var player = SpawnPlayer(new Vector3(2200f, 0f, 0f));
            var blade = player.GetComponent<PlayerBladeAnimator>();
            var shooter = player.GetComponent<PlayerShooter>();
            var driver = player.GetComponent<PlayerAnimatorDriver>();
            Transform socket = player.transform.Find("Visual/WeaponSocket_R");
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return Frames(3);

            // Cut 0: yaw sweeps from the right (+) to the left (-).
            Assert.IsTrue(shooter.TrySlash());
            Assert.IsTrue(blade.IsSwinging);
            Assert.AreEqual(0, blade.LastSwingComboIndex);
            float minYaw = float.MaxValue, maxYaw = float.MinValue, maxYawTime = 0f, minYawTime = 0f, maxTwist = 0f;
            float t0 = Time.time;
            while (blade.IsSwinging && Time.time - t0 < 1f)
            {
                yield return null;
                float yaw = blade.CurrentPoseEuler.y;
                if (yaw > maxYaw) { maxYaw = yaw; maxYawTime = Time.time; }
                if (yaw < minYaw) { minYaw = yaw; minYawTime = Time.time; }
                maxTwist = Mathf.Max(maxTwist, Mathf.Abs(driver.BladeTorsoTwist));
            }
            Assert.IsFalse(blade.IsSwinging, "cut ends");
            Assert.LessOrEqual(Time.time - t0, blade.SlashDuration + 0.15f, "~0.26 s cut");
            Assert.Greater(maxYaw - minYaw, 100f, "wide sweeping arc (~140 deg)");
            Assert.Less(maxYawTime, minYawTime, "right side first, then left: right-to-left");
            Assert.Greater(maxTwist, 10f, "torso twists into the cut");

            // Cut 1 within the combo window: left (-) first, then right (+).
            yield return new WaitForSeconds(Mathf.Max(0f, shooter.EffectiveFireInterval - (Time.time - t0)) + 0.02f);
            Assert.Less(Time.time - t0, blade.ComboWindow);
            Assert.IsTrue(shooter.TrySlash());
            Assert.AreEqual(1, blade.LastSwingComboIndex, "second slash is the counter-cut");
            minYaw = float.MaxValue; maxYaw = float.MinValue;
            float minPitch = float.MaxValue, startPitch = blade.CurrentPoseEuler.x, peakPitchTime = 0f;
            float t1 = Time.time;
            while (blade.IsSwinging && Time.time - t1 < 1f)
            {
                yield return null;
                Vector3 e = blade.CurrentPoseEuler;
                if (e.y > maxYaw) { maxYaw = e.y; maxYawTime = Time.time; }
                if (e.y < minYaw) { minYaw = e.y; minYawTime = Time.time; }
                if (e.x < minPitch) { minPitch = e.x; peakPitchTime = Time.time; }
            }
            Assert.Greater(maxYaw - minYaw, 100f);
            Assert.Less(minYawTime, maxYawTime, "left side first, then right: left-to-right");
            Assert.Less(minPitch, startPitch - 5f, "rising (tip lifts) backhand");

            // Third slash after the window restarts the combo at cut 0.
            yield return new WaitForSeconds(blade.ComboWindow + 0.05f);
            Assert.IsTrue(shooter.TrySlash());
            Assert.AreEqual(0, blade.LastSwingComboIndex, "combo resets after 0.85 s");
            yield return new WaitForSeconds(blade.SlashDuration + 0.05f);

            Assert.IsFalse(blade.IsSwinging);
            Assert.AreEqual(0f, driver.BladeTorsoTwist, 0.01f, "torso back to neutral");
            yield return null;
            Assert.Less(Quaternion.Angle(socket.localRotation, blade.GuardRotation), 6f, "eased back to the ready guard");
            Assert.AreEqual(3, blade.SwingCount);
        }

        [UnityTest]
        public IEnumerator Whirlwind_SpinsBladeAndBodyAFull360_InALoweredStance()
        {
            UnlockAll();
            var player = SpawnPlayer(new Vector3(2300f, 0f, 0f));
            var blade = player.GetComponent<PlayerBladeAnimator>();
            var alt = player.GetComponent<PlayerAltFire>();
            var driver = player.GetComponent<PlayerAnimatorDriver>();
            Transform socket = player.transform.Find("Visual/WeaponSocket_R");
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return Frames(3);
            Transform hips = driver.Animator != null && driver.Animator.isHuman ? driver.Animator.GetBoneTransform(HumanBodyBones.Hips) : null;

            Assert.IsTrue(alt.TryFire(), "Whirlwind Plasma Slash");
            Assert.IsTrue(blade.IsWhirlwinding);
            Assert.AreEqual(1, blade.WhirlwindCount);
            float maxDrop = 0f, maxBodySpin = 0f, minLevel = 90f;
            float t0 = Time.time;
            while (blade.IsWhirlwinding && Time.time - t0 < 1f)
            {
                yield return null;
                maxDrop = Mathf.Max(maxDrop, blade.StanceDrop);
                maxBodySpin = Mathf.Max(maxBodySpin, driver.BladeBodySpin);
                if (Time.time - t0 > 0.08f && Time.time - t0 < blade.WhirlwindDuration)
                    minLevel = Mathf.Min(minLevel, Mathf.Abs(Vector3.Angle(LocalTip(socket), Vector3.up) - 90f));
            }
            Assert.IsFalse(blade.IsWhirlwinding, "spin finishes");
            Assert.LessOrEqual(Time.time - t0, blade.WhirlwindDuration + 0.25f, "~0.34 s spin plus a short recover");
            Assert.Greater(maxBodySpin, 300f, "the whole body spins round");
            Assert.Greater(maxDrop, 0.08f, "lowered spin stance");
            Assert.Less(minLevel, 10f, "blade held level / extended outward during the spin");
            yield return null;
            Assert.Less(Quaternion.Angle(socket.localRotation, blade.GuardRotation), 6f, "back to the guard");
            Assert.AreEqual(0f, driver.BladeBodySpin, 0.01f);
        }

        [UnityTest]
        public IEnumerator Whirlwind_PeakSpinReachesFullTurn()
        {
            UnlockAll();
            var player = SpawnPlayer(new Vector3(2400f, 0f, 0f));
            var blade = player.GetComponent<PlayerBladeAnimator>();
            var alt = player.GetComponent<PlayerAltFire>();
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return Frames(3);
            Assert.IsTrue(alt.TryFire());
            float peak = 0f;
            float t0 = Time.time;
            while (blade.IsWhirlwinding && Time.time - t0 < 1f)
            {
                peak = Mathf.Max(peak, blade.BodySpinDegrees);
                yield return null;
            }
            Assert.Greater(peak, 340f, "full 360 degree spin (ease-out)");
            Assert.LessOrEqual(peak, 360.01f);
        }
    }
}
#endif
