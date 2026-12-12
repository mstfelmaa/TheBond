#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Shotgun / pistol distance falloff, 4-way strafe locomotion and the slim pistol aim guide.</summary>
    public class PlayerFalloffStrafeAimPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private const string ControllerPath = "Assets/Prefabs/Player/AC_Operative.controller";
        private const float ShotRadius = 0.15f;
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
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
            foreach (var f in Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None)) if (f != null) Object.Destroy(f.gameObject);
            PlayerUpgradeRun.Reset();
            RunEconomy.ResetMetaForTests();
            Time.timeScale = 1f;
        }

        private GameObject SpawnPlayer(Vector3 position)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = position + new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(80f, 0.2f, 80f);
            spawned.Add(floor);
            CoreTestScene.SyncPhysics();
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), position, Quaternion.identity);
            spawned.Add(go);
            return go;
        }

        // A thin post so only the centre pellet of a shotgun volley can reach it.
        private Health Post(Vector3 position, float maxHealth = 500f, float width = 0.3f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "FalloffPost";
            go.transform.position = position;
            go.transform.localScale = new Vector3(width, 2.6f, 0.3f);
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(CultureInfo.InvariantCulture) + ",\"domain\":0}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        private static IEnumerator WaitForDamage(Health h, float timeout)
        {
            for (float t = 0f; t < timeout && h.CurrentHealth >= h.MaxHealth; t += Time.deltaTime) yield return null;
            yield return null;
        }

        // Energy-independent shot: these tests are about damage, not ammo.
        private static PlayerProjectile Fire(PlayerShooter shooter)
        {
            if (shooter.Energy != null) shooter.Energy.Refill();
            return shooter.TryFire();
        }

        private static void UnlockShotgun()
        {
            RunEconomy.AddCpu(RunEconomy.ShotgunCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
        }

        // Damage a shot deals to a post whose near face is at nearZ, for a muzzle at muzzleZ (bounds for the sphere cast).
        private static void ExpectFalloffHit(PlayerProjectile probe, float muzzleZ, float nearZ, float dealt, string label)
        {
            float far = nearZ - muzzleZ;                // path length if the cast touched at the very face
            float near = far - ShotRadius - 0.35f;      // sphere radius + one frame of slack at 30 m/s
            float lo = Mathf.Min(probe.DamageAt(near), probe.DamageAt(far));
            float hi = Mathf.Max(probe.DamageAt(near), probe.DamageAt(far));
            Assert.That(dealt, Is.InRange(lo - 0.01f, hi + 0.01f), label);
        }

        // ---------- 1. distance falloff ----------

        [UnityTest]
        public IEnumerator Falloff_PistolAndShotgun_ByTravelDistance_RailUnaffected()
        {
            UnlockShotgun();
            const float x = 3000f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var aim = player.GetComponent<PlayerAim>();
            aim.SetAimPoint(new Vector3(x, 1.2f, 60f));
            yield return Frames(3);

            // Tuning
            Assert.AreEqual(10f, shooter.HandgunFullDamageRange, 1e-4f);
            Assert.AreEqual(22f, shooter.HandgunMinDamageRange, 1e-4f);
            Assert.AreEqual(0.6f, shooter.HandgunMinDamageMultiplier, 1e-4f);
            Assert.AreEqual(4f, shooter.ShotgunFullDamageRange, 1e-4f);
            Assert.AreEqual(8f, shooter.ShotgunRange, 1e-4f);
            Assert.AreEqual(0.4f, shooter.ShotgunMinDamageMultiplier, 1e-4f);

            // Pistol curve: 100% to 10 m, linear to 60% at 22 m, clamped beyond.
            PlayerProjectile bolt = Fire(shooter);
            Assert.IsNotNull(bolt);
            Assert.IsTrue(bolt.HasFalloff);
            Assert.AreEqual(1f, bolt.FalloffMultiplierAt(0f), 1e-5f);
            Assert.AreEqual(1f, bolt.FalloffMultiplierAt(10f), 1e-5f);
            Assert.AreEqual(0.8f, bolt.FalloffMultiplierAt(16f), 1e-4f, "half way 10 -> 22 m");
            Assert.AreEqual(0.6f, bolt.FalloffMultiplierAt(22f), 1e-4f);
            Assert.AreEqual(0.6f, bolt.FalloffMultiplierAt(35f), 1e-4f, "clamped at 60% beyond 22 m");
            Assert.AreEqual(shooter.EffectiveDamage * 0.8f, bolt.DamageAt(16f), 1e-3f);
            Object.Destroy(bolt.gameObject);
            yield return new WaitForSeconds(shooter.EffectiveFireInterval + 0.05f);

            float muzzleZ = shooter.Muzzle.position.z;

            // Pistol, close (5 m): full damage.
            var close = Post(new Vector3(x + (shooter.Muzzle.position.x - x), 1.3f, 5f));
            aim.SetAimPoint(new Vector3(close.transform.position.x, 1.2f, 60f));
            yield return Frames(2);
            bolt = Fire(shooter);
            Assert.IsNotNull(bolt);
            yield return WaitForDamage(close, 1f);
            Assert.AreEqual(shooter.EffectiveDamage, close.MaxHealth - close.CurrentHealth, 1e-3f, "pistol: 100% inside 10 m");
            Object.Destroy(close.gameObject);
            yield return new WaitForSeconds(shooter.EffectiveFireInterval + 0.05f);

            // Pistol, mid (~17 m): on the falloff slope.
            muzzleZ = shooter.Muzzle.position.z;
            float postX = shooter.Muzzle.position.x;
            var mid = Post(new Vector3(postX, 1.3f, 17.5f));
            aim.SetAimPoint(new Vector3(postX, 1.2f, 60f));
            yield return Frames(2);
            bolt = Fire(shooter);
            Assert.IsNotNull(bolt);
            float boltDamage = bolt.Damage;
            var probeCopy = new GameObject("FalloffProbe").AddComponent<PlayerProjectile>(); // keeps the curve after the bolt dies
            spawned.Add(probeCopy.gameObject);
            probeCopy.Launch(null, Vector3.forward, DamageDomain.Physical, boltDamage);
            probeCopy.SetFalloff(shooter.HandgunFullDamageRange, shooter.HandgunMinDamageRange, shooter.HandgunMinDamageMultiplier);
            probeCopy.SetMaxRange(0.0001f);
            probeCopy.enabled = false;
            yield return WaitForDamage(mid, 1.5f);
            float midDealt = mid.MaxHealth - mid.CurrentHealth;
            Assert.Less(midDealt, boltDamage - 0.5f, "pistol loses damage past 10 m");
            Assert.Greater(midDealt, boltDamage * 0.6f + 0.5f, "but not yet at the 60% floor");
            ExpectFalloffHit(probeCopy, muzzleZ, mid.transform.position.z - 0.15f, midDealt, "pistol hit at ~17 m follows the linear slope");
            Object.Destroy(mid.gameObject);
            yield return new WaitForSeconds(shooter.EffectiveFireInterval + 0.05f);

            // Pistol, far (30 m): clamped at 60%.
            var far = Post(new Vector3(shooter.Muzzle.position.x, 1.3f, 30f));
            aim.SetAimPoint(new Vector3(far.transform.position.x, 1.2f, 60f));
            yield return Frames(2);
            Assert.IsNotNull(Fire(shooter));
            yield return WaitForDamage(far, 2f);
            Assert.AreEqual(shooter.EffectiveDamage * 0.6f, far.MaxHealth - far.CurrentHealth, 1e-3f, "pistol: 60% beyond 22 m");
            Object.Destroy(far.gameObject);

            // Shotgun curve: 100% to 4 m, linear to 40% at the 8 m range.
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return Frames(2);
            yield return new WaitForSeconds(shooter.EffectiveFireInterval + 0.05f);
            aim.SetAimPoint(new Vector3(x, 1.2f, 60f));
            yield return Frames(2);
            PlayerProjectile pellet = Fire(shooter);
            Assert.IsNotNull(pellet);
            Assert.IsTrue(pellet.HasFalloff);
            Assert.AreEqual(1f, pellet.FalloffMultiplierAt(4f), 1e-5f);
            Assert.AreEqual(0.7f, pellet.FalloffMultiplierAt(6f), 1e-4f, "half way 4 -> 8 m");
            Assert.AreEqual(0.4f, pellet.FalloffMultiplierAt(8f), 1e-4f);
            float pelletDamage = pellet.Damage;
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None))
                if (p != probeCopy) Object.Destroy(p.gameObject);
            yield return new WaitForSeconds(shooter.EffectiveFireInterval + 0.05f);

            // Shotgun, close (3 m): the centre pellet deals full damage.
            postX = shooter.Muzzle.position.x;
            var sgClose = Post(new Vector3(postX, 1.3f, 3f));
            aim.SetAimPoint(new Vector3(postX, 1.2f, 60f));
            yield return Frames(2);
            Assert.IsNotNull(Fire(shooter));
            yield return WaitForDamage(sgClose, 1f);
            yield return Frames(3);
            Assert.AreEqual(pelletDamage, sgClose.MaxHealth - sgClose.CurrentHealth, 1e-3f, "shotgun: 100% inside 4 m (centre pellet)");
            Object.Destroy(sgClose.gameObject);
            yield return new WaitForSeconds(shooter.EffectiveFireInterval + 0.05f);

            // Shotgun, ~6.3 m: on the slope.
            muzzleZ = shooter.Muzzle.position.z;
            postX = shooter.Muzzle.position.x;
            var sgMid = Post(new Vector3(postX, 1.3f, 6.8f));
            aim.SetAimPoint(new Vector3(postX, 1.2f, 60f));
            yield return Frames(2);
            Assert.IsNotNull(Fire(shooter));
            yield return WaitForDamage(sgMid, 1f);
            yield return Frames(3);
            float sgDealt = sgMid.MaxHealth - sgMid.CurrentHealth;
            probeCopy.Launch(null, Vector3.forward, DamageDomain.Physical, pelletDamage);
            probeCopy.SetFalloff(shooter.ShotgunFullDamageRange, shooter.ShotgunRange, shooter.ShotgunMinDamageMultiplier);
            Assert.Less(sgDealt, pelletDamage - 0.5f, "shotgun pellets lose damage past 4 m");
            ExpectFalloffHit(probeCopy, muzzleZ, sgMid.transform.position.z - 0.15f, sgDealt, "shotgun hit at ~6.3 m follows the linear slope");
            Object.Destroy(sgMid.gameObject);

            // Rail (Handgun RMB) is an instant line: no falloff at 20 m.
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Handgun));
            yield return Frames(2);
            var alt = player.GetComponent<PlayerAltFire>();
            postX = shooter.Muzzle.position.x;
            var railPost = Post(new Vector3(postX, 1.3f, 20f), width: 1.2f);
            aim.SetAimPoint(new Vector3(postX, 1.2f, 60f));
            yield return Frames(2);
            if (shooter.Energy != null) shooter.Energy.Refill();
            Assert.IsTrue(alt.TryFire(), "rail fires");
            yield return Frames(2);
            Assert.AreEqual(alt.EffectiveDamage, railPost.MaxHealth - railPost.CurrentHealth, 1e-3f, "rail keeps full damage at 20 m");
        }

        // ---------- 2. 4-way locomotion ----------

        private static float PelvisYaw(Animator a, Transform player)
        {
            Vector3 axis = a.GetBoneTransform(HumanBodyBones.RightUpperLeg).position - a.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
            axis.y = 0f;
            return Vector3.SignedAngle(player.right, axis, Vector3.up);
        }

        [Test]
        public void Controller_HasLocalMoveParameters_AndReversibleRun()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var p = new Dictionary<string, AnimatorControllerParameter>();
            foreach (var x in ctrl.parameters) p[x.name] = x;
            Assert.AreEqual(AnimatorControllerParameterType.Float, p["MoveX"].type);
            Assert.AreEqual(AnimatorControllerParameterType.Float, p["MoveZ"].type);
            Assert.AreEqual(AnimatorControllerParameterType.Float, p["LocoSpeed"].type);
            Assert.AreEqual(1f, p["LocoSpeed"].defaultFloat, "plays forward until the driver says otherwise");
            AnimatorState run = null;
            foreach (var s in ctrl.layers[0].stateMachine.states) if (s.state.name == "Run") run = s.state;
            Assert.IsNotNull(run);
            Assert.IsTrue(run.speedParameterActive);
            Assert.AreEqual("LocoSpeed", run.speedParameter, "Run speed is multiplied by LocoSpeed (-1 = backpedal)");
        }

        [UnityTest]
        public IEnumerator Locomotion_FourWay_LocalMoveXZ_Backpedal_AndHipYaw()
        {
            const float x = 3100f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var driver = player.GetComponent<PlayerAnimatorDriver>();
            var motor = player.GetComponent<PlayerMotor>();
            var aim = player.GetComponent<PlayerAim>();
            Animator a = driver.Animator;
            Assert.IsTrue(a.isHuman);
            Transform muzzle = player.GetComponent<PlayerShooter>().Muzzle;
            yield return Frames(3);

            // Face the screen-forward direction the motor maps W to, so W/A/S/D are forward/left/back/right of the aim.
            Vector3 fwd = motor.ToWorldDirection(new Vector2(0f, 1f));
            Vector3 right = motor.ToWorldDirection(new Vector2(1f, 0f));
            Assert.Greater(fwd.sqrMagnitude, 0.5f);

            IEnumerator Move(Vector2 input, float seconds)
            {
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    aim.SetAimPoint(player.transform.position + fwd * 12f + Vector3.up);
                    motor.MoveInputOverride = input;
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
            }

            float pelvisRest;
            yield return Move(Vector2.zero, 0.3f);
            pelvisRest = PelvisYaw(a, player.transform);
            Assert.AreEqual(0f, driver.HipYaw, 0.01f);

            // W: forward.
            yield return Move(new Vector2(0f, 1f), 0.5f);
            Assert.AreEqual(1f, a.GetFloat(PlayerAnimatorDriver.MoveZId), 0.1f, "W = MoveZ +1");
            Assert.AreEqual(0f, a.GetFloat(PlayerAnimatorDriver.MoveXId), 0.1f);
            Assert.IsFalse(driver.IsBackpedaling);
            Assert.AreEqual(1f, a.GetFloat(PlayerAnimatorDriver.LocoSpeedId), 1e-4f);
            Assert.IsTrue(a.GetCurrentAnimatorStateInfo(0).IsName("Run"));
            Assert.Greater(a.GetCurrentAnimatorStateInfo(0).speed * a.GetCurrentAnimatorStateInfo(0).speedMultiplier, 0f, "run plays forward");
            Assert.AreEqual(0f, driver.HipYaw, 1f, "legs face the aim when running at it");

            // S: backpedal -> the run clip plays in reverse.
            yield return Move(new Vector2(0f, -1f), 0.5f);
            Assert.AreEqual(-1f, a.GetFloat(PlayerAnimatorDriver.MoveZId), 0.1f, "S = MoveZ -1");
            Assert.IsTrue(driver.IsBackpedaling);
            Assert.AreEqual(-1f, a.GetFloat(PlayerAnimatorDriver.LocoSpeedId), 1e-4f, "backpedal speed -1");
            AnimatorStateInfo back = a.GetCurrentAnimatorStateInfo(0);
            Assert.IsTrue(back.IsName("Run"));
            Assert.Less(back.speed * back.speedMultiplier, 0f, "run clip plays in reverse");
            Assert.Greater(Vector3.Dot(player.transform.forward, fwd), 0.99f, "still facing the cursor while backing off");

            // D: strafe right -> MoveX +1, hips yaw toward the movement, torso and gun keep aiming.
            yield return Move(new Vector2(1f, 0f), 0.6f);
            Assert.AreEqual(1f, a.GetFloat(PlayerAnimatorDriver.MoveXId), 0.1f, "D = MoveX +1");
            Assert.AreEqual(0f, a.GetFloat(PlayerAnimatorDriver.MoveZId), 0.1f);
            Assert.IsFalse(driver.IsBackpedaling);
            Assert.Greater(driver.HipYaw, 40f, "hips turn right toward the strafe");
            float pelvisRight = Mathf.DeltaAngle(pelvisRest, PelvisYaw(a, player.transform));
            Assert.Greater(pelvisRight, 12f, "the legs visibly turn into the strafe");
            Assert.Greater(Vector3.Dot(player.transform.forward, fwd), 0.99f, "body root still faces the cursor");
            Vector3 muzzleFlat = muzzle.forward; muzzleFlat.y = 0f;
            Assert.Less(Vector3.Angle(muzzleFlat, fwd), 3f, "the gun stays locked to the cursor while strafing");

            // A: strafe left.
            yield return Move(new Vector2(-1f, 0f), 0.6f);
            Assert.AreEqual(-1f, a.GetFloat(PlayerAnimatorDriver.MoveXId), 0.1f, "A = MoveX -1");
            Assert.Less(driver.HipYaw, -40f, "hips turn left toward the strafe");
            Assert.Less(Mathf.DeltaAngle(pelvisRest, PelvisYaw(a, player.transform)), -12f, "legs turn left (the jog clip sways less to this side)");

            // Aim sideways while pressing W: the local frame follows the aim, not the screen.
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                aim.SetAimPoint(player.transform.position + right * 12f + Vector3.up);
                motor.MoveInputOverride = new Vector2(0f, 1f);
                yield return null;
            }
            Assert.AreEqual(-1f, a.GetFloat(PlayerAnimatorDriver.MoveXId), 0.1f, "screen-up while aiming right = strafe left");
            Assert.AreEqual(0f, a.GetFloat(PlayerAnimatorDriver.MoveZId), 0.1f);

            // Stop: legs straighten.
            yield return Move(Vector2.zero, 0.5f);
            motor.MoveInputOverride = null;
            Assert.AreEqual(0f, driver.HipYaw, 0.5f);
            Assert.AreEqual(1f, a.GetFloat(PlayerAnimatorDriver.LocoSpeedId), 1e-4f);
        }

        // ---------- 3. pistol reticle hidden + slim aim laser ----------

        [UnityTest]
        public IEnumerator Pistol_NoGroundReticle_AndSlimTranslucentAimLaser()
        {
            UnlockShotgun();
            const float x = 3200f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.2f, 8f));
            var reticle = player.GetComponent<PlayerAimReticle>();
            yield return Frames(2);
            yield return new WaitForEndOfFrame();

            Assert.AreEqual(WeaponId.Handgun, reticle.Mode);
            Assert.IsFalse(reticle.IsVisible, "no ground crosshair with the pistol");
            Assert.IsFalse(reticle.PrecisionRing.gameObject.activeInHierarchy);

            var laser = player.GetComponentInChildren<PlayerAimLaser>();
            var line = laser.GetComponent<LineRenderer>();
            Assert.IsTrue(line.enabled, "the laser is the pistol's aiming guide");
            Assert.AreEqual(0.016f, laser.BeamWidth, 1e-4f);
            Assert.AreEqual(0.016f, line.widthMultiplier * line.widthCurve.Evaluate(0f), 1e-4f, "slim ~1.6 cm beam");
            Assert.That(line.startColor.a, Is.InRange(0.2f, 0.3f), "softly translucent");
            Assert.LessOrEqual(line.endColor.a, line.startColor.a, "fades toward the far end");
            Material m = laser.BeamMaterial;
            Assert.IsNotNull(m);
            Assert.AreSame(m, line.sharedMaterial);
            Assert.GreaterOrEqual(m.renderQueue, 3000, "alpha-blended (transparent queue)");
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            Assert.LessOrEqual(Mathf.Max(c.r, c.g, c.b), 1f, "no HDR intensity: nothing for bloom to blow out");
            Assert.That(c.a, Is.InRange(0.2f, 0.3f), "alpha ~0.28");

            // Shotgun / Blade keep their subtle ground hints.
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return Frames(2);
            Assert.IsTrue(reticle.IsVisible, "shotgun cone hint stays");
            Assert.IsTrue(reticle.ShotgunCone.gameObject.activeInHierarchy);
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Handgun));
            yield return Frames(2);
            Assert.IsFalse(reticle.IsVisible);
        }
    }
}
#endif
