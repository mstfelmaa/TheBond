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
    /// <summary>PlayerStats multipliers, statuses, run persistence, ring tint, and the closer camera.</summary>
    public class PlayerStatsPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private readonly List<GameObject> spawned = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            PlayerUpgradeRun.Reset();
            yield return CoreTestScene.LoadIsolated();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) Object.Destroy(go);
            spawned.Clear();
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
            PlayerUpgradeRun.Reset();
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
            return go;
        }

        private Health Target(Vector3 position)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = position;
            go.transform.localScale = new Vector3(1.5f, 2.6f, 1f);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":100,\"domain\":0}", h);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        [UnityTest]
        public IEnumerator Defaults_AreNeutral()
        {
            var player = SpawnPlayer(new Vector3(700f, 0f, 0f));
            yield return null;
            var stats = player.GetComponent<PlayerStats>();
            Assert.IsNotNull(stats, "PlayerStats on Player.prefab");
            Assert.AreEqual(1f, stats.DamageMultiplier);
            Assert.AreEqual(1f, stats.FireRateMultiplier);
            Assert.AreEqual(1f, stats.MoveSpeedMultiplier);
            Assert.AreEqual(1f, stats.DashCooldownMultiplier);
            Assert.AreEqual(0, stats.ActiveStatuses.Count);
            var shooter = player.GetComponent<PlayerShooter>();
            var motor = player.GetComponent<PlayerMotor>();
            Assert.AreEqual(shooter.Damage, shooter.EffectiveDamage);
            Assert.AreEqual(shooter.FireInterval, shooter.EffectiveFireInterval);
            Assert.AreEqual(motor.DashCooldown, motor.EffectiveDashCooldown);
            Assert.AreEqual(PlayerStatusRing.RingMode.Neutral, player.GetComponent<PlayerStatusRing>().Mode);
        }

        [UnityTest]
        public IEnumerator DamageMultiplier_IncreasesShotDamage()
        {
            var player = SpawnPlayer(new Vector3(740f, 0f, 0f));
            var target = Target(new Vector3(740.1f, 1.1f, 6f));
            yield return null;
            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.DamageUp25);
            Assert.AreEqual(31.25f, player.GetComponent<PlayerShooter>().EffectiveDamage, 1e-4f);
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(740.1f, 1.1f, 6f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(100f - 31.25f, target.CurrentHealth, 1e-3f, "+25% DMG applied to the shot");
        }

        [UnityTest]
        public IEnumerator FireRateMultiplier_ShortensInterval()
        {
            var player = SpawnPlayer(new Vector3(780f, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(780f, 1f, 10f));
            yield return null;

            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.12f);
            Assert.IsNull(shooter.TryFire(), "base 0.2 s interval blocks a second shot after 0.12 s");

            yield return new WaitForSeconds(0.25f);
            player.GetComponent<PlayerStats>().AddStatus(new StatusEffect("rate_x2", "RATE x2", false, Color.cyan, fireRate: 2f));
            Assert.AreEqual(0.1f, shooter.EffectiveFireInterval, 1e-4f);
            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.12f);
            Assert.IsNotNull(shooter.TryFire(), "doubled fire rate allows a shot after 0.12 s");
        }

        [UnityTest]
        public IEnumerator MoveSpeedMultiplier_ScalesRealMovement()
        {
            var player = SpawnPlayer(new Vector3(820f, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            var stats = player.GetComponent<PlayerStats>();
            yield return null;
            motor.MoveInputOverride = new Vector2(0f, 1f);
            yield return null;
            yield return null;
            float baseSpeed = motor.Velocity.magnitude;
            Assert.AreEqual(4.5f, baseSpeed, 0.01f, "director balance pass: base move speed 4.5 m/s");

            stats.AddStatus(new StatusEffect("haste", "HASTE", false, Color.cyan, moveSpeed: 1.5f));
            yield return null;
            Assert.AreEqual(6.75f, motor.Velocity.magnitude, 0.01f, "Velocity uses MoveSpeedMultiplier");
            Vector3 a = player.transform.position;
            yield return new WaitForSeconds(0.3f);
            Vector3 d = player.transform.position - a; d.y = 0f;
            Assert.Greater(d.magnitude / 0.3f, 5.6f, "actually moves faster");

            stats.AddStatus(PlayerStatusPresets.StaticDrift);
            yield return null;
            Assert.AreEqual(4.5f * 1.5f * 0.8f, motor.Velocity.magnitude, 0.01f, "statuses stack multiplicatively");
            motor.MoveInputOverride = null;
        }

        [UnityTest]
        public IEnumerator DashCooldownMultiplier_ShortensCooldown()
        {
            var player = SpawnPlayer(new Vector3(860f, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            yield return null;
            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.RapidDash);
            Assert.AreEqual(0.8f * 0.6f, motor.EffectiveDashCooldown, 1e-4f);
            Assert.IsTrue(motor.TryDash(Vector3.right));
            Assert.AreEqual(0.48f, motor.DashCooldownRemaining, 1e-4f);
            yield return new WaitForSeconds(0.55f);
            Assert.IsTrue(motor.CanDash, "rapid dash is ready before the base 0.8 s");
        }

        [UnityTest]
        public IEnumerator StatusesChanged_FiresOnAddRefreshRemoveAndExpiry()
        {
            var player = SpawnPlayer(new Vector3(900f, 0f, 0f));
            var stats = player.GetComponent<PlayerStats>();
            yield return null;
            int changes = 0;
            stats.StatusesChanged += () => changes++;

            stats.AddStatus(PlayerStatusPresets.SyncBoost);
            Assert.AreEqual(1, changes);
            stats.AddStatus(PlayerStatusPresets.StaticDrift.WithDuration(0.3f));
            Assert.AreEqual(2, changes);
            Assert.AreEqual(2, stats.ActiveStatuses.Count);
            Assert.AreEqual("SYNC BOOST", stats.ActiveStatuses[0].Label);
            Assert.IsFalse(stats.ActiveStatuses[0].IsDebuff);
            Assert.AreEqual("STATIC DRIFT", stats.ActiveStatuses[1].Label, "debuffs listed after buffs");
            Assert.IsTrue(stats.ActiveStatuses[1].IsDebuff);
            Assert.AreEqual(PlayerStatusPresets.Magenta, stats.ActiveStatuses[1].AccentColor);
            Assert.IsTrue(stats.HasBuff && stats.HasDebuff);

            stats.AddStatus(PlayerStatusPresets.SyncBoost); // refresh, same id
            Assert.AreEqual(3, changes);
            Assert.AreEqual(2, stats.ActiveStatuses.Count, "same id refreshes instead of stacking");

            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(4, changes, "timed debuff expiry raises StatusesChanged once");
            Assert.AreEqual(1, stats.ActiveStatuses.Count);
            Assert.IsFalse(stats.HasDebuff);
            Assert.AreEqual(1f, stats.MoveSpeedMultiplier * (1f / 1.1f), 1e-4f, "drift's slow removed on expiry");

            Assert.IsTrue(stats.RemoveStatus("sync_boost"));
            Assert.AreEqual(5, changes);
            Assert.AreEqual(0, stats.ActiveStatuses.Count);
            Assert.IsFalse(stats.RemoveStatus("sync_boost"));
            Assert.AreEqual(5, changes, "removing a missing status does not fire");
        }

        [UnityTest]
        public IEnumerator RunUpgrades_CarryToNextSectorPlayer_AndResetForNewRun()
        {
            var first = SpawnPlayer(new Vector3(940f, 0f, 0f));
            yield return null;
            var stats = first.GetComponent<PlayerStats>();
            stats.AddStatus(PlayerStatusPresets.DamageUp25, runUpgrade: true);
            stats.AddStatus(PlayerStatusPresets.StaticDrift.WithDuration(5f)); // temporary: must not carry over
            Assert.AreEqual(1, PlayerUpgradeRun.Count);
            Object.Destroy(first); // sector ends; new scene spawns a new player
            yield return null;

            var second = SpawnPlayer(new Vector3(980f, 0f, 0f));
            yield return null;
            var stats2 = second.GetComponent<PlayerStats>();
            Assert.IsTrue(stats2.HasStatus("dmg_up_25"), "run upgrade carries across sectors");
            Assert.IsFalse(stats2.HasStatus("static_drift"), "timed debuff does not carry");
            Assert.AreEqual(1.25f, stats2.DamageMultiplier, 1e-4f);
            Assert.IsTrue(stats2.ActiveStatuses[0].IsRunUpgrade);
            Object.Destroy(second);
            yield return null;

            PlayerUpgradeRun.Reset();
            var third = SpawnPlayer(new Vector3(1020f, 0f, 0f));
            yield return null;
            Assert.AreEqual(0, third.GetComponent<PlayerStats>().ActiveStatuses.Count, "new run starts clean");
            Assert.AreEqual(1f, third.GetComponent<PlayerStats>().DamageMultiplier);
        }

        [UnityTest]
        public IEnumerator LocatorRing_TintsForBuffAndDebuff()
        {
            var player = SpawnPlayer(new Vector3(1060f, 0f, 0f));
            var stats = player.GetComponent<PlayerStats>();
            var ring = player.GetComponent<PlayerStatusRing>();
            var ringRenderer = player.transform.Find("LocatorRing").GetComponent<LineRenderer>();
            float baseWidth = ringRenderer.widthMultiplier;
            yield return null;
            Assert.AreEqual(PlayerStatusRing.RingMode.Neutral, ring.Mode);
            Assert.IsFalse(ringRenderer.HasPropertyBlock(), "neutral ring keeps its own material");

            stats.AddStatus(PlayerStatusPresets.SyncBoost);
            yield return null;
            Assert.AreEqual(PlayerStatusRing.RingMode.Buffed, ring.Mode);
            Assert.IsTrue(ringRenderer.HasPropertyBlock());
            Color buff = ring.CurrentTint;
            Assert.Greater(buff.maxColorComponent, 1.5f, "brighter HDR glow when buffed");
            Assert.Greater(buff.g, buff.b * 0.2f, "golden/cyan, not magenta");
            Assert.Greater(ringRenderer.widthMultiplier, baseWidth);

            stats.AddStatus(PlayerStatusPresets.StaticDrift);
            yield return null;
            Assert.AreEqual(PlayerStatusRing.RingMode.Debuffed, ring.Mode, "debuff wins over buff");
            Color debuff = ring.CurrentTint;
            Assert.Greater(debuff.r, debuff.g * 2f, "magenta/red");

            stats.RemoveStatus("static_drift");
            stats.RemoveStatus("sync_boost");
            yield return null;
            Assert.AreEqual(PlayerStatusRing.RingMode.Neutral, ring.Mode);
            Assert.IsFalse(ringRenderer.HasPropertyBlock(), "tint cleared");
            Assert.AreEqual(baseWidth, ringRenderer.widthMultiplier, 1e-5f);
        }

        [UnityTest]
        public IEnumerator CloserCamera_DefaultSize_LookAhead_KeepsOrthoLockAndShake()
        {
            var player = SpawnPlayer(new Vector3(1100f, 0f, 0f));
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            spawned.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            var rig = camGo.AddComponent<TopDownCameraRig>();
            rig.Target = player.transform;
            rig.SnapToTarget();
            yield return null;

            Assert.AreEqual(6.4f, rig.OrthographicSize, 1e-4f, "closer default");
            Assert.IsTrue(cam.orthographic);
            Assert.AreEqual(6.4f, cam.orthographicSize, 1e-4f);
            Assert.AreEqual(0.6f, rig.AimLookAhead, 1e-4f);

            Quaternion locked = Quaternion.Euler(45f, 45f, 0f);
            Vector3 baseOffset = locked * new Vector3(0f, 0f, -20f);
            player.GetComponent<PlayerAim>().SetAimPoint(player.transform.position + new Vector3(15f, 1f, 0f));
            for (int i = 0; i < 60; i++) yield return null;
            Vector3 look = rig.LookAheadOffset;
            Assert.That(look.magnitude, Is.InRange(0.3f, 0.6f + 1e-4f), "gentle, clamped look-ahead");
            Assert.Greater(Vector3.Dot(look.normalized, Vector3.right), 0.95f, "toward the aim point");
            Assert.AreEqual(0f, look.y, 1e-5f);
            Vector3 camOffset = camGo.transform.position - (player.transform.position + baseOffset);
            camOffset.y = 0f;
            Assert.Greater(Vector3.Dot(camOffset, Vector3.right), 0.2f, "camera actually leans toward the aim");
            Assert.That(Quaternion.Angle(camGo.transform.rotation, locked), Is.LessThan(0.01f), "rotation locked");

            rig.AddShake(0.2f, 0.2f);
            float maxShake = 0f;
            for (float t = 0f; t < 0.15f; t += Time.deltaTime)
            {
                yield return null;
                maxShake = Mathf.Max(maxShake, rig.ShakeOffset.magnitude);
                Assert.AreEqual(6.4f, cam.orthographicSize, 1e-4f);
                Assert.That(Quaternion.Angle(camGo.transform.rotation, locked), Is.LessThan(0.01f));
            }
            Assert.Greater(maxShake, 0.01f, "shake still works with the closer camera");
        }
    }
}
#endif
