#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Micro-hitstop safety and triggers, stagger slash flare, dry-fire cue, energy halo and shotgun sparks.</summary>
    public class PlayerCombatJuicePlayModeTests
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
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
            foreach (var f in Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None)) if (f != null) Object.Destroy(f.gameObject);
            PlayerCombatEvents.SetMeleeBonusMultiplier(null);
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
            return go;
        }

        private Health Target(Vector3 position, Vector3 size, float maxHealth = 100f, DamageDomain domain = DamageDomain.Physical)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Target_" + domain;
            go.transform.position = position;
            go.transform.localScale = size;
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(CultureInfo.InvariantCulture) + ",\"domain\":" + (int)domain + "}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private GameObject Partner(Vector3 position)
        {
            var go = new GameObject(PlayerSoulLink.PartnerObjectName);
            go.transform.position = position;
            spawned.Add(go);
            return go;
        }

        // ---------- Hitstop safety ----------

        [UnityTest]
        public IEnumerator HitStop_RespectsPause_AndAlwaysRestoresTimeScale()
        {
            var player = SpawnPlayer(new Vector3(2600f, 0f, 0f));
            var stop = player.GetComponent<PlayerHitStop>();
            Assert.IsNotNull(stop, "Player.prefab carries PlayerHitStop");
            yield return null;
            Assert.AreEqual(0.035f, stop.Duration, 1e-5f);

            // Paused (Pause menu / buff Picker): never starts, never touches the time scale.
            Time.timeScale = 0f;
            Assert.IsFalse(stop.Trigger());
            Assert.AreEqual(0f, Time.timeScale, "pause stays at 0");
            Assert.IsFalse(stop.IsStopping);
            Time.timeScale = 0.4f;
            Assert.IsFalse(stop.Trigger(), "no hitstop while already slowed (<= 0.5)");
            Assert.AreEqual(0.4f, Time.timeScale, 1e-5f);
            Assert.AreEqual(2, stop.RefusedCount);

            // Normal play: a crisp stop that restores 1.
            Time.timeScale = 1f;
            Assert.IsTrue(stop.Trigger());
            Assert.IsTrue(stop.IsStopping);
            Assert.AreEqual(stop.StopScale, Time.timeScale, 1e-5f);
            Assert.Greater(Time.timeScale, 0f, "the stop is never a full 0 freeze");
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.IsFalse(stop.IsStopping);
            Assert.AreEqual(1f, Time.timeScale, "restored to 1");

            // A pause that starts during the stop wins: the hitstop does not unpause it.
            Assert.IsTrue(stop.Trigger());
            Time.timeScale = 0f;
            Assert.IsFalse(stop.Trigger(), "no extension while paused");
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.AreEqual(0f, Time.timeScale, "pause kept");
            Assert.IsFalse(stop.IsStopping);
            Time.timeScale = 1f;

            // Disabled mid-stop: restored immediately.
            Assert.IsTrue(stop.Trigger());
            stop.enabled = false;
            Assert.AreEqual(1f, Time.timeScale, "OnDisable restores");
            Assert.IsFalse(stop.IsStopping);
            Assert.IsFalse(stop.Trigger(), "disabled component never stops time");
            stop.enabled = true;

            // Destroyed mid-stop (scene change, player removed): restored.
            Assert.IsTrue(stop.Trigger());
            Object.Destroy(player);
            yield return null;
            Assert.AreEqual(1f, Time.timeScale, "OnDisable/OnDestroy restore");
        }

        [UnityTest]
        public IEnumerator HitStop_OnBladeHits_BondCombo_AndPointBlankShotgunKills()
        {
            const float x = 2700f;
            RunEconomy.AddCpu(RunEconomy.ShotgunCost + RunEconomy.MeleeBladeCost);
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var stop = player.GetComponent<PlayerHitStop>();
            var shooter = player.GetComponent<PlayerShooter>();
            var aim = player.GetComponent<PlayerAim>();
            yield return null;
            yield return null;

            // Blade miss: no hitstop.
            shooter.SetWeapon(WeaponId.MeleeBlade);
            aim.SetAimPoint(new Vector3(x, 1f, 20f));
            yield return null;
            Assert.IsTrue(shooter.TryAttack());
            Assert.AreEqual(0, stop.StopCount, "a slash that hits nothing has no hitstop");

            // Blade hit.
            var dummy = Target(new Vector3(x, 1f, 1.6f), new Vector3(0.6f, 2.6f, 0.6f), 1000f);
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(shooter.TryAttack());
            Assert.AreEqual(1, stop.StopCount, "blade hit");
            Assert.AreEqual(stop.StopScale, Time.timeScale, 1e-5f);
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.AreEqual(1f, Time.timeScale);
            Object.Destroy(dummy.gameObject);
            yield return null;

            // Bond Combo burst.
            var comboTarget = Target(new Vector3(x + 6f, 1f, 6f), new Vector3(0.6f, 2.6f, 0.6f), 200f, DamageDomain.Digital);
            Assert.IsTrue(PlayerCombatEvents.TriggerBondCombo(comboTarget, comboTarget.transform.position));
            Assert.AreEqual(2, stop.StopCount, "Bond Combo burst");
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.AreEqual(1f, Time.timeScale);

            // Shotgun: a far kill does not stop; a point-blank kill does.
            shooter.SetWeapon(WeaponId.Shotgun);
            var far = Target(new Vector3(x, 1f, 9f), new Vector3(2.5f, 2.6f, 0.6f), 10f);
            aim.SetAimPoint(new Vector3(x, 1.3f, 30f));
            yield return new WaitForSeconds(0.4f);
            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(far.IsDead);
            Assert.AreEqual(2, stop.StopCount, "a far shotgun kill has no hitstop");

            var close = Target(new Vector3(x, 1f, 2.2f), new Vector3(2f, 2.6f, 0.6f), 10f);
            yield return new WaitForSeconds(0.1f);
            Assert.IsNotNull(shooter.TryFire());
            float t0 = Time.realtimeSinceStartup;
            while (!close.IsDead && Time.realtimeSinceStartup - t0 < 1f) yield return null;
            Assert.IsTrue(close.IsDead);
            Assert.AreEqual(3, stop.StopCount, "point-blank shotgun kill");
            yield return new WaitForSecondsRealtime(0.12f);
            Assert.AreEqual(1f, Time.timeScale, "restored after every hitstop");
        }

        // ---------- Stagger slash flare ----------

        [UnityTest]
        public IEnumerator StaggerMelee_Above1_5x_FlaresGoldenWhite_AndCrunches()
        {
            const float x = 2800f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var audio = player.GetComponentInChildren<PlayerAudio>();
            var boss = Target(new Vector3(x, 1f, 1.6f), new Vector3(0.6f, 2.6f, 0.6f), 1000f);
            float bonus = 2.5f;
            PlayerCombatEvents.SetMeleeBonusMultiplier(h => h == boss ? bonus : 1f);
            MeleeSlash last = default;
            int struck = 0;
            shooter.Slashed += s => last = s;
            shooter.StaggerStruck += _ => struck++;
            shooter.SetWeapon(WeaponId.MeleeBlade);
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1f, 20f));
            yield return null;
            yield return null;

            Assert.IsTrue(shooter.TryAttack());
            Assert.AreEqual(1000f - 36f * 2.5f, boss.CurrentHealth, 1e-3f);
            Assert.AreEqual(2.5f, last.MaxBonusMultiplier, 1e-5f);
            Assert.IsTrue(last.IsStaggerStrike);
            Assert.AreEqual(1, struck);
            Assert.AreEqual(1, shooter.StaggerFlareCount);
            Assert.AreEqual(1, audio.CrunchPlays, "impact crunch");
            Assert.IsNotNull(audio.CrunchClip);
            Assert.AreEqual(1, audio.SlashPlays, "the normal slice still plays under the crunch");
            Assert.IsNotNull(GameObject.Find("VFX_StaggerSlashFlare"), "golden-white flare");
            Assert.IsNotNull(GameObject.Find("VFX_StaggerImpact"), "impact ring on the staggered target");

            // Exactly 1.5x is not above the threshold.
            bonus = 1.5f;
            yield return new WaitForSeconds(0.45f);
            foreach (var f in Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None)) Object.Destroy(f.gameObject);
            yield return null;
            Assert.IsTrue(shooter.TryAttack());
            Assert.IsFalse(last.IsStaggerStrike);
            Assert.AreEqual(1, struck);
            Assert.AreEqual(1, audio.CrunchPlays);
            Assert.IsNull(GameObject.Find("VFX_StaggerSlashFlare"));
            Assert.IsNotNull(GameObject.Find("VFX_BladeSlash"), "a normal slash");
        }

        // ---------- Dry fire ----------

        [UnityTest]
        public IEnumerator DryFire_ClicksAndFlickersNozzleSparks_Throttled()
        {
            const float x = 2900f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var cue = player.GetComponent<PlayerEnergyCue>();
            var audio = player.GetComponentInChildren<PlayerAudio>();
            Assert.IsNotNull(cue, "Player.prefab carries PlayerEnergyCue");
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.3f, 30f));
            yield return null;
            yield return null;

            Assert.IsNotNull(audio.DryFireClip);
            ammo.SetAmmo(0f);
            Assert.IsNull(shooter.TryFire());
            Assert.AreEqual(1, ammo.DryFireCount);
            Assert.AreEqual(1, audio.DryFirePlays, "mechanical click");
            Assert.AreEqual(1, cue.DryFireCueCount);
            Assert.IsNotNull(GameObject.Find("VFX_DryFireSparks"), "nozzle spark flicker");
            Assert.AreEqual(0, audio.ShotPlays, "no gunshot on dry fire");

            ammo.SetAmmo(0f);
            Assert.IsNull(shooter.TryFire());
            Assert.AreEqual(2, ammo.DryFireCount);
            Assert.AreEqual(1, audio.DryFirePlays, "held trigger does not machine-gun clicks");
            Assert.AreEqual(1, cue.DryFireCueCount);

            yield return new WaitForSecondsRealtime(0.2f);
            ammo.SetAmmo(0f);
            Assert.IsNull(shooter.TryFire());
            Assert.AreEqual(2, audio.DryFirePlays);
            Assert.AreEqual(2, cue.DryFireCueCount);
        }

        // ---------- Energy halo & shotgun sparks ----------

        [UnityTest]
        public IEnumerator EnergyHalo_ShowsNearPartnerAndInOvercharge_ShotgunMuzzleSparks()
        {
            const float x = 3000f;
            RunEconomy.AddCpu(RunEconomy.ShotgunCost);
            var partner = Partner(new Vector3(x + 10f, 0f, 0f));
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var cue = player.GetComponent<PlayerEnergyCue>();
            var link = player.GetComponent<PlayerSoulLink>();
            var shooter = player.GetComponent<PlayerShooter>();
            yield return null;
            yield return null;

            Assert.IsNotNull(cue.Halo);
            Assert.IsFalse(cue.IsHaloActive, "Partner 10 m away");
            Assert.IsFalse(cue.IsHaloVisible);

            partner.transform.position = player.transform.position + new Vector3(2f, 0f, 0f);
            yield return null;
            yield return null;
            Assert.IsTrue(cue.IsHaloActive, "fast regen near the Partner");
            Assert.IsTrue(cue.IsHaloVisible);
            Assert.IsFalse(cue.IsOverchargeLook);
            Assert.Less(cue.Halo.transform.position.y - player.transform.position.y, 0.2f, "at the Operative's feet");

            partner.transform.position = player.transform.position + new Vector3(12f, 0f, 0f);
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(cue.IsHaloActive);
            Assert.IsFalse(cue.IsHaloVisible, "fades out");

            link.GrantSoulOvercharge(2f);
            yield return null;
            yield return null;
            Assert.IsTrue(cue.IsHaloActive, "Soul Overcharge");
            Assert.IsTrue(cue.IsOverchargeLook);
            Assert.IsTrue(cue.IsHaloVisible);

            shooter.SetWeapon(WeaponId.Shotgun);
            player.GetComponent<PlayerAim>().SetAimPoint(player.transform.position + new Vector3(0f, 1.3f, 30f));
            yield return null;
            Assert.IsNotNull(shooter.TryFire());
            Assert.AreEqual(1, shooter.ShotgunSparkCount);
            Assert.IsNotNull(GameObject.Find("VFX_ShotgunMuzzleSparks"), "shotgun muzzle sparks");
        }
    }
}
#endif
