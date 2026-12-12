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
    /// <summary>Camera shake on TopDownCameraRig, its wiring to player events, and visual gun recoil.</summary>
    public class PlayerFeelPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private static readonly Quaternion RigRotation = Quaternion.Euler(45f, 45f, 0f);
        private static readonly Vector3 RigOffset = Quaternion.Euler(45f, 45f, 0f) * new Vector3(0f, 0f, -20f);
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

        private TopDownCameraRig MakeRig(Transform target, bool mainCamera)
        {
            var go = new GameObject(mainCamera ? "Main Camera" : "Rig");
            if (mainCamera) go.tag = "MainCamera";
            go.AddComponent<Camera>();
            var rig = go.AddComponent<TopDownCameraRig>();
            rig.Target = target;
            rig.SnapToTarget();
            spawned.Add(go);
            return rig;
        }

        private Transform MakeTarget(Vector3 position)
        {
            var go = new GameObject("RigTarget");
            go.transform.position = position;
            spawned.Add(go);
            return go.transform;
        }

        [UnityTest]
        public IEnumerator Shake_StaysInScreenPlane_KeepsOrthoLock_AndSettles()
        {
            var target = MakeTarget(new Vector3(400f, 0f, 0f));
            var rig = MakeRig(target, false);
            var cam = rig.Camera;
            yield return null;
            Assert.AreEqual(Vector3.zero, rig.ShakeOffset);

            rig.AddShake(0.2f, 0.3f);
            Assert.IsTrue(rig.IsShaking);
            float maxOffset = 0f;
            for (float t = 0f; t < 0.25f; t += Time.deltaTime)
            {
                yield return null;
                Vector3 o = rig.ShakeOffset;
                maxOffset = Mathf.Max(maxOffset, o.magnitude);
                Assert.That(Mathf.Abs(Vector3.Dot(o, rig.transform.forward)), Is.LessThan(1e-4f), "shake must not move along the view axis");
                Assert.That(Quaternion.Angle(rig.transform.rotation, RigRotation), Is.LessThan(0.01f), "rotation locked");
                Assert.IsTrue(cam.orthographic);
                Assert.AreEqual(rig.OrthographicSize, cam.orthographicSize, 1e-4f, "shake never changes the ortho size");
                Assert.That(o.magnitude, Is.LessThanOrEqualTo(0.2f * 1.42f + 1e-4f), "bounded by intensity");
            }
            Assert.Greater(maxOffset, 0.01f, "shake should be visible");

            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(rig.IsShaking);
            Assert.AreEqual(Vector3.zero, rig.ShakeOffset);
            Assert.That(Vector3.Distance(rig.transform.position, target.position + RigOffset), Is.LessThan(1e-3f), "camera returns exactly to the follow position");
        }

        [UnityTest]
        public IEnumerator Shake_DoesNotDisturbSmoothFollow()
        {
            var target = MakeTarget(new Vector3(450f, 0f, 0f));
            var shaken = MakeRig(target, false);
            var reference = MakeRig(target, false);
            yield return null;
            shaken.AddShake(0.25f, 0.3f);
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                target.position += Vector3.forward * (5f * Time.deltaTime);
                yield return null;
            }
            Assert.IsFalse(shaken.IsShaking);
            Assert.That(Vector3.Distance(shaken.transform.position, reference.transform.position), Is.LessThan(1e-3f),
                "after the shake the camera matches an un-shaken rig following the same target");
        }

        [Test]
        public void AddShake_WeakerShakeDoesNotOverrideStronger()
        {
            var rig = MakeRig(MakeTarget(new Vector3(480f, 0f, 0f)), false);
            rig.AddShake(0.18f, 0.16f);
            rig.AddShake(0.04f, 0.05f);
            Assert.AreEqual(0.18f, rig.ShakeIntensity, 1e-4f);
            rig.AddShake(0f, 1f);
            rig.AddShake(1f, 0f);
            Assert.AreEqual(0.18f, rig.ShakeIntensity, 1e-4f, "zero intensity/duration are ignored");
        }

        [UnityTest]
        public IEnumerator TriggerGlobalShake_ForwardsToActivePlayerRig_OrMainCamera()
        {
            // No player and no rig: nothing to shake.
            Assert.IsNull(PlayerCameraShake.Active);
            Assert.IsFalse(PlayerCameraShake.TriggerGlobalShake(0.2f, 0.1f));

            var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), new Vector3(580f, 0f, 0f), Quaternion.identity);
            spawned.Add(player);
            var rig = MakeRig(player.transform, true);
            yield return null;
            Assert.AreSame(player.GetComponent<PlayerCameraShake>(), PlayerCameraShake.Active);

            Assert.IsFalse(PlayerCameraShake.TriggerGlobalShake(0f, 0.1f), "zero amplitude ignored");
            Assert.IsFalse(PlayerCameraShake.TriggerGlobalShake(0.2f, -1f), "negative duration ignored");
            Assert.IsFalse(rig.IsShaking);

            Assert.IsTrue(PlayerCameraShake.TriggerGlobalShake(0.3f, 0.12f));
            Assert.IsTrue(rig.IsShaking);
            Assert.AreEqual(0.3f, rig.ShakeIntensity, 1e-4f, "blast shake forwarded to the player's rig");
            yield return new WaitForSeconds(0.25f);
            Assert.IsFalse(rig.IsShaking, "shake lasts the given duration");

            // Player gone: falls back to the TopDownCameraRig on Camera.main.
            Object.Destroy(player);
            yield return null;
            Assert.IsNull(PlayerCameraShake.Active);
            Assert.IsTrue(PlayerCameraShake.TriggerGlobalShake(0.15f, 0.1f));
            Assert.AreEqual(0.15f, rig.ShakeIntensity, 1e-4f);
        }

        [UnityTest]
        public IEnumerator PlayerEvents_DriveCameraShake()
        {
            var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), new Vector3(500f, 0f, 0f), Quaternion.identity);
            spawned.Add(player);
            var rig = MakeRig(player.transform, true);
            yield return null;
            Assert.AreSame(rig, player.GetComponent<PlayerCameraShake>().Rig, "rig found on Camera.main");

            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(500f, 1f, 10f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            Assert.AreEqual(0.04f, rig.ShakeIntensity, 1e-4f, "fire micro-shake");
            yield return new WaitForSeconds(0.1f);
            Assert.IsFalse(rig.IsShaking, "fire shake lasts ~0.05 s");

            Assert.IsTrue(player.GetComponent<PlayerMotor>().TryDash(Vector3.right));
            Assert.AreEqual(0.07f, rig.ShakeIntensity, 1e-4f, "dash pulse");
            yield return new WaitForSeconds(0.3f); // also past the dash i-frames
            Assert.IsFalse(rig.IsShaking, "dash pulse lasts ~0.08 s");

            Assert.IsFalse(player.GetComponent<Health>().TryDamage(10f, DamageDomain.Digital));
            yield return null;
            Assert.IsFalse(rig.IsShaking, "rejected damage does not shake");
            Assert.IsTrue(player.GetComponent<Health>().TryDamage(10f, DamageDomain.Physical));
            yield return null; // PlayerHitFlash reports the drop on its next Update
            Assert.IsTrue(rig.IsShaking);
            // one LateUpdate of decay has already run; anything above the dash pulse proves the stronger shake
            Assert.That(rig.ShakeIntensity, Is.InRange(0.07f, 0.18f + 1e-4f), "punchier damage shake");
            yield return new WaitForSeconds(0.25f);
            Assert.IsFalse(rig.IsShaking, "damage shake lasts ~0.16 s");
        }

        [UnityTest]
        public IEnumerator Recoil_KicksSocketBack_AndSpringsToRest()
        {
            var player = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), new Vector3(540f, 0f, 0f), Quaternion.identity);
            spawned.Add(player);
            Transform socket = player.transform.Find("Visual/WeaponSocket_R");
            var recoil = player.GetComponent<PlayerGunRecoil>();
            yield return null;
            yield return new WaitForEndOfFrame();
            // The socket rests wherever PlayerWeaponMount put it on the animated hand this frame.
            Vector3 rest = recoil.RestLocalPosition;
            Assert.That(Vector3.Distance(socket.localPosition, rest), Is.LessThan(1e-4f), "socket at the mount position before firing");

            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(540f, 1f, 10f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            Vector3 kicked = socket.localPosition - recoil.RestLocalPosition;
            Assert.AreEqual(-0.06f, kicked.z, 1e-4f, "kicks back 0.06 m along -Z");
            Assert.AreEqual(0f, kicked.x, 1e-4f);
            Assert.AreEqual(0f, kicked.y, 1e-4f);

            yield return null;
            yield return null;
            yield return new WaitForEndOfFrame();
            Assert.That(recoil.CurrentKick, Is.GreaterThan(0f).And.LessThan(0.06f), "springs back smoothly, not instantly");
            Assert.AreEqual(-recoil.CurrentKick, (socket.localPosition - recoil.RestLocalPosition).z, 1e-4f, "kick is applied on top of the mount");

            yield return new WaitForSeconds(0.5f);
            yield return new WaitForEndOfFrame();
            Assert.AreEqual(0f, recoil.CurrentKick);
            Assert.That(Vector3.Distance(socket.localPosition, recoil.RestLocalPosition), Is.LessThan(1e-4f), "back at rest on the hand");
        }
    }
}
#endif
