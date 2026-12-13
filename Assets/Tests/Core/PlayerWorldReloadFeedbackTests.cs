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
    /// <summary>World-space reload bar (PlayerEnergyCue) and synthesized reload SFX (PlayerAudio).</summary>
    public class PlayerWorldReloadFeedbackTests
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
            PlayerUpgradeRun.Reset();
            RunEconomy.ResetMetaForTests();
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
            return go;
        }

        private Camera SpawnCamera(Vector3 target)
        {
            var go = new GameObject("ReloadTestCamera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            go.transform.position = target + new Vector3(0f, 14f, -14f);
            go.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            spawned.Add(go);
            return cam;
        }

        [UnityTest]
        public IEnumerator WorldReloadBar_HiddenIdle_FillsDuringReload_FlashesAndHides()
        {
            const float x = 3600f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            if (Camera.main == null) SpawnCamera(player.transform.position);
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var cue = player.GetComponent<PlayerEnergyCue>();
            Assert.IsNotNull(cue, "Player.prefab carries PlayerEnergyCue");
            yield return null;
            yield return null;

            Assert.IsNotNull(cue.ReloadBar);
            Assert.AreEqual("VFX_WorldReloadBar", cue.ReloadBar.name);
            Assert.AreSame(player.transform, cue.ReloadBar.transform.parent, "attached to the Operative");
            Assert.IsFalse(ammo.IsReloading);
            Assert.IsFalse(cue.IsReloadBarVisible, "hidden while the pool is full");
            Assert.IsFalse(cue.ReloadBar.activeSelf);
            Assert.AreEqual(0f, cue.ReloadBarProgress01);
            Assert.AreEqual(0, cue.ReloadFlashCount);

            ammo.SetAmmo(6f);
            yield return null;
            Assert.IsFalse(cue.IsReloadBarVisible, "hidden during normal regen too");

            Assert.IsTrue(ammo.TryStartReload());
            yield return null;
            Assert.IsTrue(cue.IsReloadBarVisible, "shows while reloading");
            var lines = cue.ReloadBar.GetComponentsInChildren<LineRenderer>(true);
            Assert.AreEqual(2, lines.Length, "obsidian backing + fill");
            var back = lines[0];
            Assert.AreEqual(0.95f, Vector3.Distance(back.GetPosition(0), back.GetPosition(1)), 1e-3f, "~0.95 m wide");
            Assert.AreEqual(0.085f, back.startWidth, 1e-4f, "~0.085 m tall");
            Assert.AreEqual(2.25f, cue.ReloadBar.transform.position.y - player.transform.position.y, 1e-3f, "2.25 m above the feet");
            Camera cam = Camera.main;
            Assert.IsNotNull(cam);
            Assert.Less(Quaternion.Angle(cam.transform.rotation, cue.ReloadBar.transform.rotation), 0.5f, "billboarded to Camera.main");
            Assert.Less(back.sharedMaterial.color.maxColorComponent, 0.1f, "dark backing");

            float prev = cue.ReloadBarProgress01;
            Assert.Less(prev, 0.2f, "starts near 0");
            bool advanced = false;
            float timeout = Time.time + 3f;
            while (ammo.IsReloading && Time.time < timeout)
            {
                yield return null;
                if (!ammo.IsReloading) break;
                Assert.IsTrue(cue.IsReloadBarVisible);
                Assert.AreEqual(ammo.ReloadProgress01, cue.ReloadBarProgress01, 1e-5f, "driven by ReloadProgress01");
                Assert.GreaterOrEqual(cue.ReloadBarProgress01 + 1e-5f, prev, "monotonic 0 -> 1");
                if (cue.ReloadBarProgress01 > 0.5f) advanced = true;
                prev = cue.ReloadBarProgress01;
            }
            Assert.IsTrue(advanced, "the bar filled past half");
            Assert.IsFalse(ammo.IsReloading);

            // Completion flash: 0.18 s bright cyan pop, then hidden.
            Assert.AreEqual(1, cue.ReloadFlashCount, "ReloadFinished -> flash");
            Assert.IsTrue(cue.IsReloadBarVisible, "visible during the flash");
            Assert.AreEqual(1f, cue.ReloadBarProgress01, "full during the flash");
            Assert.IsTrue(cue.IsReloadFlashing);
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(cue.IsReloadBarVisible, "hides cleanly after the flash");
            Assert.AreEqual(0f, cue.ReloadBarProgress01);

            // Disabled cue hides; a dead player shows no bar.
            ammo.SetAmmo(4f);
            Assert.IsTrue(ammo.TryStartReload());
            yield return null;
            Assert.IsTrue(cue.IsReloadBarVisible);
            cue.enabled = false;
            Assert.IsFalse(cue.IsReloadBarVisible, "disabled -> hidden");
            ammo.SetAmmo(4f); // ends the reload while the cue is off
            Assert.AreEqual(1, cue.ReloadFlashCount, "no flash while disabled");
            cue.enabled = true;
            yield return null;
            Assert.IsFalse(cue.IsReloadBarVisible);

            var health = player.GetComponent<Health>();
            Assert.IsTrue(ammo.TryStartReload());
            yield return null;
            Assert.IsTrue(cue.IsReloadBarVisible);
            for (int i = 0; i < 4 && !health.IsDead; i++)
            {
                health.TryDamage(health.MaxHealth * 10f, health.Domain);
                yield return null;
            }
            if (health.IsDead)
            {
                yield return null;
                Assert.IsFalse(cue.IsReloadBarVisible, "hidden when dead");
            }
        }

        [UnityTest]
        public IEnumerator ReloadSfx_SynthesizedClips_PlayOnStartAndFinish()
        {
            var player = SpawnPlayer(new Vector3(3700f, 0f, 0f));
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var audio = player.GetComponentInChildren<PlayerAudio>();
            Assert.IsNotNull(audio);
            yield return null;

            Assert.IsNotNull(audio.ReloadStartClip, "SynthReloadStart");
            Assert.IsNotNull(audio.ReloadFinishClip, "SynthReloadFinish");
            Assert.AreEqual(0.18f, audio.ReloadStartClip.length, 0.02f, "~0.18 s");
            Assert.AreEqual(0.20f, audio.ReloadFinishClip.length, 0.02f, "~0.20 s");
            Assert.AreNotSame(audio.ReloadStartClip, audio.ReloadFinishClip);
            var data = new float[audio.ReloadFinishClip.samples];
            audio.ReloadFinishClip.GetData(data, 0);
            float peak = 0f;
            foreach (float v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
            Assert.Greater(peak, 0.3f, "audible");

            // Deterministic: two syntheses are identical.
            var a = new float[audio.ReloadStartClip.samples];
            var b = PlayerAudio.SynthReloadStart();
            var bd = new float[b.samples];
            audio.ReloadStartClip.GetData(a, 0);
            b.GetData(bd, 0);
            CollectionAssert.AreEqual(a, bd);
            Object.Destroy(b);

            // Cached and shared by every player instance.
            var other = SpawnPlayer(new Vector3(3750f, 0f, 0f));
            yield return null;
            Assert.AreSame(audio.ReloadStartClip, other.GetComponentInChildren<PlayerAudio>().ReloadStartClip);

            Assert.AreEqual(0, audio.ReloadStartPlays);
            Assert.AreEqual(0, audio.ReloadFinishPlays);
            ammo.SetAmmo(10f);
            Assert.IsTrue(ammo.TryStartReload());
            Assert.AreEqual(1, audio.ReloadStartPlays, "start clip on ReloadStarted");
            Assert.AreEqual(0, audio.ReloadFinishPlays);
            float timeout = Time.time + 3f;
            while (ammo.IsReloading && Time.time < timeout) yield return null;
            Assert.IsFalse(ammo.IsReloading);
            Assert.AreEqual(1, audio.ReloadFinishPlays, "finish clip on ReloadFinished");
            Assert.AreEqual(1, audio.ReloadStartPlays);
        }
    }
}
#endif
