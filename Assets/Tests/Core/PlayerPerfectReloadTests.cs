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
    /// <summary>Active Perfect Reload: sweet-spot window, +30% damage reward, gold bar marker/flash and golden chime.</summary>
    public class PlayerPerfectReloadTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private readonly List<GameObject> spawned = new List<GameObject>();
        private float savedMaxDelta;

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            Time.timeScale = 1f;
            savedMaxDelta = Time.maximumDeltaTime;
            Time.maximumDeltaTime = 0.05f; // bounded frame steps so the 0.55..0.78 window is never skipped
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
            Time.maximumDeltaTime = savedMaxDelta;
            Time.timeScale = 1f;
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
            if (Camera.main == null)
            {
                var camGo = new GameObject("PerfectReloadTestCamera") { tag = "MainCamera" };
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                camGo.transform.position = position + new Vector3(0f, 14f, -14f);
                camGo.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
                spawned.Add(camGo);
            }
            return go;
        }

        private static IEnumerator WaitForProgress(PlayerEnergyAmmo ammo, float target)
        {
            float timeout = Time.time + 4f;
            while (ammo.IsReloading && ammo.ReloadProgress01 < target && Time.time < timeout) yield return null;
        }

        [Test]
        public void PerfectReloadPreset_IsGoldPlus30PercentFor3Seconds()
        {
            StatusEffect e = PlayerStatusPresets.PerfectReload;
            Assert.AreEqual("perfect_reload", e.Id);
            Assert.AreEqual("PERFECT RELOAD", e.Label);
            Assert.IsFalse(e.IsDebuff);
            Assert.AreEqual(1.30f, e.Damage, 1e-5f);
            Assert.AreEqual(3.0f, e.Duration, 1e-5f);
            Assert.Greater(e.AccentColor.r, e.AccentColor.b + 0.5f, "gold");
            Assert.Greater(e.AccentColor.g, e.AccentColor.b + 0.4f, "gold");
            Assert.AreEqual(0.55f, PlayerEnergyAmmo.PerfectWindowMin, 1e-6f);
            Assert.AreEqual(0.78f, PlayerEnergyAmmo.PerfectWindowMax, 1e-6f);
        }

        [UnityTest]
        public IEnumerator InsideWindow_CompletesInstantly_GrantsDamageBuff_FlashesGold_PlaysChime()
        {
            var player = SpawnPlayer(new Vector3(3700f, 0f, 0f));
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var stats = player.GetComponent<PlayerStats>();
            var cue = player.GetComponent<PlayerEnergyCue>();
            var audio = player.GetComponent<PlayerAudio>();
            Assert.IsNotNull(stats);
            Assert.IsNotNull(cue);
            Assert.IsNotNull(audio);
            yield return null;
            yield return null;

            Assert.IsNotNull(audio.PerfectReloadClip, "synthesized golden chime");
            Assert.Greater(audio.PerfectReloadClip.length, 0.2f);
            Assert.IsFalse(ammo.TryPerfectReload(), "no attempt without a reload");
            float baseDamage = stats.DamageMultiplier;

            int triggered = 0, finished = 0;
            ammo.PerfectReloadTriggered += () => triggered++;
            ammo.ReloadFinished += () => finished++;

            ammo.SetAmmo(3f);
            Assert.IsTrue(ammo.TryStartReload());
            Assert.IsFalse(ammo.IsInPerfectReloadWindow, "progress 0 is before the window");
            yield return null;

            // Gold window marker on the bar, spanning 55%..78% of the fill span.
            Assert.IsTrue(cue.IsReloadBarVisible);
            Assert.IsTrue(cue.IsPerfectZoneVisible, "gold sweet-spot marker shows while reloading");
            Transform zone = cue.PerfectZoneMarker.transform;
            Assert.AreSame(cue.ReloadBar.transform, zone.parent, "marker sits on VFX_WorldReloadBar");
            const float width = 0.95f, thickness = 0.085f;
            float inset = thickness * 0.22f, inner = width - inset * 2f, left = -width * 0.5f + inset;
            Assert.AreEqual(left + inner * (0.55f + 0.78f) * 0.5f, zone.localPosition.x, 1e-4f, "centered on the window");
            Assert.AreEqual(inner * (0.78f - 0.55f), zone.localScale.x, 1e-4f, "spans 55%..78%");
            Assert.Less(zone.localScale.y, thickness * 0.5f, "thin");
            Color zc = cue.PerfectZoneMarker.sharedMaterial.color;
            Assert.Greater(zc.r, 1f, "bright (HDR) gold");
            Assert.Greater(zc.r, zc.g);
            Assert.Greater(zc.g, zc.b);

            yield return WaitForProgress(ammo, 0.62f);
            Assert.IsTrue(ammo.IsReloading);
            Assert.That(ammo.ReloadProgress01, Is.InRange(0.55f, 0.78f));
            Assert.IsTrue(ammo.IsInPerfectReloadWindow);

            int startPlays = audio.ReloadStartPlays;
            Assert.IsTrue(ammo.TryPerfectReload(), "inside the window succeeds");
            Assert.IsFalse(ammo.IsReloading, "completes immediately");
            Assert.AreEqual(0f, ammo.ReloadProgress01);
            Assert.AreEqual(ammo.MaxAmmo, ammo.CurrentAmmo, 1e-4f, "pool full");
            Assert.AreEqual(1, ammo.PerfectReloadCount);
            Assert.AreEqual(1, triggered, "PerfectReloadTriggered raised");
            Assert.AreEqual(1, finished, "ReloadFinished raised once");
            Assert.IsFalse(ammo.IsInPerfectReloadWindow);
            Assert.IsFalse(ammo.TryPerfectReload(), "nothing left to perfect");

            Assert.IsTrue(stats.HasStatus("perfect_reload"));
            Assert.GreaterOrEqual(stats.DamageMultiplier, baseDamage * 1.29f, "+30% damage");
            Assert.GreaterOrEqual(stats.DamageMultiplier, 1.29f);
            Assert.AreEqual(1, audio.PerfectReloadPlays, "golden chime played");
            Assert.AreEqual(startPlays, audio.ReloadStartPlays);
            Assert.AreEqual(1, cue.PerfectFlashCount, "gold flash");
            Assert.IsTrue(cue.IsPerfectFlashing);
            Assert.IsNotNull(GameObject.Find("VFX_PerfectReloadRing"), "golden ring pop");
            Assert.IsNotNull(GameObject.Find("VFX_PerfectReloadSparks"), "golden spark pop");

            yield return null;
            Assert.IsTrue(cue.IsReloadBarVisible, "bar visible during the gold flash");
            Assert.IsFalse(cue.IsPerfectZoneVisible, "marker hidden once the reload is done");
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(cue.IsPerfectFlashing);
            Assert.IsFalse(cue.IsReloadBarVisible, "hidden after the 0.28 s flash");

            // The buff lasts 3 s, then expires.
            yield return new WaitForSeconds(2.2f);
            Assert.IsTrue(stats.HasStatus("perfect_reload"), "still active before 3 s");
            yield return new WaitForSeconds(0.7f);
            Assert.IsFalse(stats.HasStatus("perfect_reload"), "expired after 3 s");
            Assert.AreEqual(baseDamage, stats.DamageMultiplier, 1e-4f);
        }

        [UnityTest]
        public IEnumerator OutsideWindow_NoPenalty_ReloadCompletes_OneAttemptPerReload()
        {
            var player = SpawnPlayer(new Vector3(3760f, 0f, 0f));
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var stats = player.GetComponent<PlayerStats>();
            var cue = player.GetComponent<PlayerEnergyCue>();
            var audio = player.GetComponent<PlayerAudio>();
            yield return null;
            yield return null;
            float baseDamage = stats.DamageMultiplier;
            int triggered = 0, finished = 0;
            ammo.PerfectReloadTriggered += () => triggered++;
            ammo.ReloadFinished += () => finished++;

            ammo.SetAmmo(3f);
            float duration = ammo.ReloadDuration;
            Assert.IsTrue(ammo.TryStartReload());
            float started = Time.time;
            yield return WaitForProgress(ammo, 0.15f);
            Assert.Less(ammo.ReloadProgress01, PlayerEnergyAmmo.PerfectWindowMin, "too early");

            float before = ammo.ReloadProgress01;
            float ammoBefore = ammo.CurrentAmmo;
            Assert.IsFalse(ammo.TryPerfectReload(), "early press misses");
            Assert.IsTrue(ammo.IsReloading, "the reload keeps running");
            Assert.AreEqual(before, ammo.ReloadProgress01, 1e-6f, "not restarted");
            Assert.AreEqual(ammoBefore, ammo.CurrentAmmo, 1e-6f, "no energy lost");
            Assert.IsTrue(ammo.IsPerfectAttemptUsed);

            // Second press inside the window: the single attempt is already spent.
            yield return WaitForProgress(ammo, 0.62f);
            Assert.That(ammo.ReloadProgress01, Is.InRange(0.55f, 0.78f));
            Assert.IsFalse(ammo.IsInPerfectReloadWindow, "window closed after the miss");
            Assert.IsTrue(cue.IsPerfectZoneVisible, "marker stays (dimmed) after a miss");
            Assert.IsFalse(ammo.TryPerfectReload(), "only one attempt per reload");
            Assert.IsTrue(ammo.IsReloading);

            float timeout = Time.time + 4f;
            while (ammo.IsReloading && Time.time < timeout) yield return null;
            float took = Time.time - started;
            Assert.IsFalse(ammo.IsReloading, "normal reload completed");
            Assert.AreEqual(duration, took, 0.2f, "normal speed: not slowed or restarted");
            Assert.AreEqual(ammo.MaxAmmo, ammo.CurrentAmmo, 1e-4f);
            Assert.AreEqual(1, finished);
            Assert.AreEqual(0, triggered);
            Assert.AreEqual(0, ammo.PerfectReloadCount);
            Assert.IsFalse(stats.HasStatus("perfect_reload"));
            Assert.AreEqual(baseDamage, stats.DamageMultiplier, 1e-4f, "no buff, no penalty");
            Assert.AreEqual(0, audio.PerfectReloadPlays);
            Assert.AreEqual(0, cue.PerfectFlashCount);
            Assert.AreEqual(1, cue.ReloadFlashCount, "regular cyan completion flash");

            // A new reload gets a fresh attempt.
            ammo.SetAmmo(3f);
            Assert.IsTrue(ammo.TryStartReload());
            Assert.IsFalse(ammo.IsPerfectAttemptUsed, "attempt resets when a reload starts");
            yield return WaitForProgress(ammo, 0.6f);
            Assert.IsTrue(ammo.TryPerfectReload(), "fresh attempt inside the window works");
            Assert.AreEqual(1, ammo.PerfectReloadCount);
            Assert.AreEqual(1, triggered);
        }
    }
}
#endif
