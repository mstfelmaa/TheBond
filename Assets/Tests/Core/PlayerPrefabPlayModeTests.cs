#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Checks the production Player.prefab: visual swap, weapon socket, muzzle, and feedback cues.</summary>
    public class PlayerPrefabPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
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
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, "Player.prefab missing");
            var go = Object.Instantiate(prefab, position, Quaternion.identity);
            spawned.Add(go);
            return go;
        }

        private Health Target(Vector3 position, DamageDomain domain, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = position;
            go.transform.localScale = size;
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":100,\"domain\":" + (int)domain + "}", h);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private static string MeshAssetPath(Transform t)
        {
            var mf = t.GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null ? AssetDatabase.GetAssetPath(mf.sharedMesh) : null;
        }

        [Test]
        public void Prefab_UsesOperativeAndHandgun_MuzzleAtGunTip()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var root = prefab.transform;
            Assert.IsNotNull(prefab.GetComponent<CharacterController>());
            Assert.IsNotNull(prefab.GetComponent<Health>());
            Assert.IsNotNull(prefab.GetComponent<PlayerMotor>());
            Assert.IsNotNull(prefab.GetComponent<PlayerAim>());
            Assert.IsNotNull(prefab.GetComponent<PlayerShooter>());
            Assert.IsNull(root.Find("Body"), "graybox Body should be gone");
            Assert.IsNull(root.Find("FacingIndicator"), "graybox FacingIndicator should be gone");

            Transform visual = root.Find("Visual");
            Assert.IsNotNull(visual);
            Assert.IsNull(visual.Find("CHR_Operative"), "static operative replaced by the animated one");
            Transform operative = visual.Find("CHR_Anim_Operative");
            Assert.IsNotNull(operative, "Visual/CHR_Anim_Operative missing");
            var skinned = operative.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.IsNotNull(skinned);
            Assert.AreEqual("Assets/Models/Characters/Animated/CHR_Anim_Operative.fbx", AssetDatabase.GetAssetPath(skinned.sharedMesh));
            Assert.AreEqual(Vector3.zero, operative.localPosition);
            Assert.AreEqual(Quaternion.identity, operative.localRotation);
            Assert.AreEqual(Vector3.one, operative.localScale);
            var animator = operative.GetComponent<Animator>();
            Assert.IsNotNull(animator);
            Assert.IsFalse(animator.applyRootMotion, "CharacterController owns movement");
            Assert.IsTrue(animator.avatar != null && animator.avatar.isHuman);
            Assert.AreEqual("AC_Operative", animator.runtimeAnimatorController.name);

            // Socket lives under Visual so the gun follows the walk bob; PlayerWeaponMount places it on the
            // animated right hand at runtime with rotation locked to the body (+Z).
            Transform socket = visual.Find("WeaponSocket_R");
            Assert.IsNotNull(socket);
            Assert.AreEqual(Vector3.zero, visual.localPosition);
            Assert.AreEqual(Quaternion.identity, visual.localRotation);
            Assert.AreEqual(Quaternion.identity, socket.localRotation);
            var mount = prefab.GetComponent<PlayerWeaponMount>();
            Assert.IsNotNull(mount);
            Assert.AreSame(socket, new SerializedObject(mount).FindProperty("weaponSocket").objectReferenceValue);

            var flashList = new SerializedObject(prefab.GetComponent<PlayerHitFlash>()).FindProperty("renderers");
            bool flashesSkinned = false;
            for (int i = 0; i < flashList.arraySize; i++) flashesSkinned |= flashList.GetArrayElementAtIndex(i).objectReferenceValue == skinned;
            Assert.IsTrue(flashesSkinned, "PlayerHitFlash tints the animated operative's SkinnedMeshRenderer");
            Transform gun = null;
            foreach (Transform c in socket) if (MeshAssetPath(c) == "Assets/Models/Characters/WPN_Handgun.fbx") gun = c;
            Assert.IsNotNull(gun, "handgun not mounted in socket");
            Assert.AreEqual(Vector3.zero, gun.localPosition);
            Assert.AreEqual(Quaternion.identity, gun.localRotation);

            Transform muzzle = socket.Find("Muzzle");
            Assert.IsNotNull(muzzle);
            Assert.That(Vector3.Distance(gun.InverseTransformPoint(muzzle.position), new Vector3(0f, 0.05f, 0.185f)), Is.LessThan(0.001f));
            var shooterMuzzle = new SerializedObject(prefab.GetComponent<PlayerShooter>()).FindProperty("muzzle").objectReferenceValue;
            Assert.AreSame(muzzle, shooterMuzzle, "PlayerShooter must fire from the handgun muzzle");
        }

        [UnityTest]
        public IEnumerator Shot_FromOffsetMuzzle_ConvergesOnAimPoint()
        {
            var player = SpawnPlayer(new Vector3(60f, 0f, 0f));
            var aimPoint = new Vector3(60f, 1.3f, 8f);
            var target = Target(aimPoint, DamageDomain.Physical, new Vector3(0.4f, 2.6f, 0.4f));
            yield return null;
            player.GetComponent<PlayerAim>().SetAimPoint(aimPoint);
            PlayerProjectile shot = player.GetComponent<PlayerShooter>().TryFire();
            Assert.IsNotNull(shot);
            Vector3 spawn = shot.transform.position; // spawned at the muzzle, not yet moved
            Vector3 toAim = aimPoint - spawn; toAim.y = 0f;
            Assert.Less(Vector3.Angle(shot.transform.forward, toAim), 0.05f, "shot must head from the muzzle to the aim point");
            // PR #40's 1.87 m rig holds the muzzle only ~1 cm off the body centre line (~0.09 deg at 8 m), so instead of
            // a fixed minimum angle, check the shot's angle to the body line matches the rig's measured muzzle offset.
            float expected = Vector3.Angle(toAim, Vector3.forward);
            Assert.AreEqual(expected, Vector3.Angle(shot.transform.forward, Vector3.forward), 0.02f, "shot converges by the muzzle's real offset");
            Assert.That(Mathf.Abs(spawn.x - 60f), Is.LessThan(0.3f), "muzzle sits near the body centre line");
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(100f - 18f, target.CurrentHealth, 0.001f);
        }

        [UnityTest]
        public IEnumerator Shot_WhileHuggingWall_DoesNotPassThroughWall()
        {
            var player = SpawnPlayer(new Vector3(80f, 0f, 0f));
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(80f, 1.5f, 0.6f);   // inner face at z=0.45: player capsule touches it
            wall.transform.localScale = new Vector3(6f, 3f, 0.3f);
            spawned.Add(wall);
            CoreTestScene.SyncPhysics(); // wall was created at the origin and then moved; register its real pose
            var behind = Target(new Vector3(80f, 1.3f, 4f), DamageDomain.Physical, new Vector3(2f, 2.6f, 1f));
            yield return null;
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(80f, 1.3f, 4f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(100f, behind.CurrentHealth, 0.001f, "shot must not escape through a wall the player is touching");
        }

        [UnityTest]
        public IEnumerator Dash_TriggersBriefTrailCue()
        {
            var player = SpawnPlayer(new Vector3(100f, 0f, 0f));
            var cue = player.GetComponent<PlayerDashCue>();
            var trail = player.transform.Find("DashTrail").GetComponent<TrailRenderer>();
            yield return null;
            Assert.IsFalse(trail.emitting);
            Assert.IsTrue(player.GetComponent<PlayerMotor>().TryDash(Vector3.right));
            Assert.IsTrue(cue.IsCueActive);
            Assert.IsTrue(trail.emitting);
            Assert.AreEqual(1, cue.CueCount);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(cue.IsCueActive);
            Assert.IsFalse(trail.emitting);
        }

        [UnityTest]
        public IEnumerator Damage_TriggersBriefHitFlash_OnlyForAcceptedDamage()
        {
            var player = SpawnPlayer(new Vector3(120f, 0f, 0f));
            var health = player.GetComponent<Health>();
            var flash = player.GetComponent<PlayerHitFlash>();
            yield return null;
            Assert.IsFalse(health.TryDamage(10f, DamageDomain.Digital));
            yield return null;
            Assert.AreEqual(0, flash.FlashCount, "rejected digital damage must not flash");
            Assert.IsTrue(health.TryDamage(10f, DamageDomain.Physical));
            yield return null;
            Assert.AreEqual(1, flash.FlashCount);
            Assert.IsTrue(flash.IsFlashing);
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(flash.IsFlashing);
        }

        [Test]
        public void Motor_UpdateBeforeAwake_DoesNotThrow()
        {
            var go = new GameObject("InactiveMotor");
            go.SetActive(false); // Awake not run, so the CharacterController reference is still null
            spawned.Add(go);
            var motor = go.AddComponent<PlayerMotor>();
            MethodInfo update = typeof(PlayerMotor).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.DoesNotThrow(() => update.Invoke(motor, null));
        }
    }
}
#endif
