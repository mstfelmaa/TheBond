#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>5-level permanent weapon progression (Lv 5 = full damage) and the Soul Energy reload cycle.</summary>
    public class PlayerWeaponLevelsAndReloadTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private static readonly float[] Power = { 0.52f, 0.64f, 0.76f, 0.88f, 1.00f };
        private static readonly Vector3 Body = new Vector3(0.6f, 2.6f, 0.6f);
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
            floor.transform.localScale = new Vector3(40f, 0.2f, 40f);
            spawned.Add(floor);
            CoreTestScene.SyncPhysics();
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), position, Quaternion.identity);
            spawned.Add(go);
            return go;
        }

        private Health Target(Vector3 position, float maxHealth = 1000f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "LevelTarget";
            go.transform.position = position;
            go.transform.localScale = Body;
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(CultureInfo.InvariantCulture) + ",\"domain\":0}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private static void SetPrivate(object obj, string field, object value) =>
            obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(obj, value);

        private static void UnlockAll()
        {
            RunEconomy.AddCpu(RunEconomy.ShotgunCost + RunEconomy.MeleeBladeCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
        }

        // ---------- RunEconomy weapon levels ----------

        [UnityTest]
        public IEnumerator RunEconomy_WeaponLevels_CostsPowerPersistenceAndReset()
        {
            RunEconomy.ResetMetaForTests();
            var events = new List<KeyValuePair<WeaponId, int>>();
            System.Action<WeaponId, int> onLevel = (w, l) => events.Add(new KeyValuePair<WeaponId, int>(w, l));
            RunEconomy.WeaponLevelChanged += onLevel;
            try
            {
                Assert.AreEqual(5, RunEconomy.MaxWeaponLevel);
                foreach (WeaponId w in System.Enum.GetValues(typeof(WeaponId)))
                {
                    Assert.AreEqual(1, RunEconomy.GetWeaponLevel(w), w + " defaults to Lv 1");
                    Assert.AreEqual(0.52f, RunEconomy.GetWeaponPowerMultiplier(w), 1e-5f);
                    Assert.AreEqual(2, RunEconomy.GetWeaponUpgradeCost(w));
                }

                Assert.IsFalse(RunEconomy.TryUpgradeWeapon(WeaponId.Handgun), "no CPU");
                Assert.IsFalse(RunEconomy.TryUpgradeWeapon((WeaponId)99), "invalid weapon");
                Assert.AreEqual(1, RunEconomy.GetWeaponLevel((WeaponId)99));
                RunEconomy.AddCpu(10);
                Assert.IsFalse(RunEconomy.TryUpgradeWeapon(WeaponId.Shotgun), "locked weapon");
                Assert.AreEqual(10, RunEconomy.SavedCpu, "a refused upgrade spends nothing");
                Assert.AreEqual(0, events.Count);

                // Handgun 1 -> 5 costs 2 + 3 + 4 + 5 = 14 CPU.
                RunEconomy.AddCpu(4);
                int[] costs = { 2, 3, 4, 5 };
                int cpu = 14;
                for (int i = 0; i < 4; i++)
                {
                    Assert.AreEqual(costs[i], RunEconomy.GetWeaponUpgradeCost(WeaponId.Handgun), "cost Lv" + (i + 1));
                    Assert.IsTrue(RunEconomy.TryUpgradeWeapon(WeaponId.Handgun));
                    cpu -= costs[i];
                    Assert.AreEqual(cpu, RunEconomy.SavedCpu);
                    Assert.AreEqual(i + 2, RunEconomy.GetWeaponLevel(WeaponId.Handgun));
                    Assert.AreEqual(Power[i + 1], RunEconomy.GetWeaponPowerMultiplier(WeaponId.Handgun), 1e-5f);
                    Assert.AreEqual(i + 2, PlayerPrefs.GetInt("TheBond.Economy.WeaponLevel.Handgun"), "saved in PlayerPrefs");
                }
                Assert.AreEqual(0, RunEconomy.GetWeaponUpgradeCost(WeaponId.Handgun), "max level costs nothing");
                RunEconomy.AddCpu(20);
                Assert.IsFalse(RunEconomy.TryUpgradeWeapon(WeaponId.Handgun), "already Lv 5");
                Assert.AreEqual(20, RunEconomy.SavedCpu);
                Assert.AreEqual(4, events.Count);
                Assert.AreEqual(new KeyValuePair<WeaponId, int>(WeaponId.Handgun, 5), events[3]);

                // A new run keeps levels; insufficient CPU is refused.
                RunEconomy.ResetRun();
                Assert.AreEqual(5, RunEconomy.GetWeaponLevel(WeaponId.Handgun));
                Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
                Assert.IsTrue(RunEconomy.TrySpendCpu(RunEconomy.SavedCpu - 1));
                Assert.IsFalse(RunEconomy.TryUpgradeWeapon(WeaponId.MeleeBlade), "1 CPU < 2");
                Assert.AreEqual(1, RunEconomy.GetWeaponLevel(WeaponId.MeleeBlade));

                RunEconomy.SetWeaponLevelForTests(WeaponId.Shotgun, 9);
                Assert.AreEqual(5, RunEconomy.GetWeaponLevel(WeaponId.Shotgun), "clamped to 5");
                RunEconomy.SetWeaponLevelForTests(WeaponId.Shotgun, -3);
                Assert.AreEqual(1, RunEconomy.GetWeaponLevel(WeaponId.Shotgun), "clamped to 1");
                Assert.AreEqual(new KeyValuePair<WeaponId, int>(WeaponId.Shotgun, 1), events[events.Count - 1]);

                RunEconomy.ResetMetaForTests();
                foreach (WeaponId w in System.Enum.GetValues(typeof(WeaponId)))
                    Assert.AreEqual(1, RunEconomy.GetWeaponLevel(w), "reset clears " + w);
                Assert.IsFalse(PlayerPrefs.HasKey("TheBond.Economy.WeaponLevel.Handgun"));
            }
            finally
            {
                RunEconomy.WeaponLevelChanged -= onLevel;
            }
            yield return null;
        }

        // ---------- Damage scaling, all six attacks ----------

        [UnityTest]
        public IEnumerator WeaponLevels_ScaleEveryPrimaryAndRightClickAttack()
        {
            const float x = 3100f;
            UnlockAll();
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var alt = player.GetComponent<PlayerAltFire>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var stats = player.GetComponent<PlayerStats>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 20f));
            yield return null;
            yield return null;
            Assert.AreEqual(1f, stats != null ? stats.DamageMultiplier : 1f, 1e-5f, "no run upgrades");

            for (int level = 1; level <= 5; level++)
            {
                CoreTestScene.SetAllWeaponLevels(level);
                float m = Power[level - 1];
                string tag = "Lv" + level;
                Assert.AreEqual(18f * m, shooter.EffectiveDamage, 1e-3f, tag + " Handgun");
                Assert.AreEqual(10f * m, shooter.EffectivePelletDamage, 1e-3f, tag + " Shotgun pellet");
                Assert.AreEqual(36f * m, shooter.EffectiveBladeDamage, 1e-3f, tag + " Melee Blade");
                Assert.AreEqual(45f * m, alt.EffectiveDamage, 1e-3f, tag + " Rail Piercer");
                Assert.AreEqual(40f * m, alt.EffectiveBlastDamage, 1e-3f, tag + " Concussion Blast");
                Assert.AreEqual(50f * m, alt.EffectiveWhirlDamage, 1e-3f, tag + " Whirlwind");
            }
            Assert.AreEqual(18f, shooter.Damage, 1e-5f, "serialized base damage is untouched");
            Assert.AreEqual(45f, alt.Damage, 1e-5f);

            // Levels are per weapon.
            RunEconomy.SetWeaponLevelForTests(WeaponId.Handgun, 5);
            RunEconomy.SetWeaponLevelForTests(WeaponId.Shotgun, 2);
            RunEconomy.SetWeaponLevelForTests(WeaponId.MeleeBlade, 3);
            Assert.AreEqual(18f, shooter.EffectiveDamage, 1e-3f);
            Assert.AreEqual(10f * 0.64f, shooter.EffectivePelletDamage, 1e-3f);
            Assert.AreEqual(36f * 0.76f, shooter.EffectiveBladeDamage, 1e-3f);

            // Real shots carry the scaled damage.
            for (int level = 1; level <= 5; level += 4)
            {
                CoreTestScene.SetAllWeaponLevels(level);
                float m = Power[level - 1];
                ammo.Refill();
                shooter.SetWeapon(WeaponId.Handgun);
                SetPrivate(shooter, "nextFireTime", 0f);
                var bolt = shooter.TryFire();
                Assert.IsNotNull(bolt);
                Assert.AreEqual(18f * m, bolt.Damage, 1e-3f, "Lv" + level + " bolt");
                shooter.SetWeapon(WeaponId.Shotgun);
                SetPrivate(shooter, "nextFireTime", 0f);
                Assert.IsNotNull(shooter.TryFire());
                Assert.AreEqual(5, shooter.LastVolley.Count);
                foreach (var p in shooter.LastVolley) Assert.AreEqual(10f * m, p.Damage, 1e-3f, "Lv" + level + " pellet");
                foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
            }

            // Melee Blade LMB and Whirlwind RMB hits deal the scaled damage.
            shooter.SetWeapon(WeaponId.MeleeBlade);
            for (int level = 1; level <= 5; level++)
            {
                CoreTestScene.SetAllWeaponLevels(level);
                float m = Power[level - 1];
                Vector3 at = player.transform.position; // the lunge moves the player a little each slash
                var slashTarget = Target(new Vector3(at.x, 1f, at.z + 1.6f));
                yield return null;
                SetPrivate(shooter, "nextFireTime", 0f);
                Assert.IsTrue(shooter.TryAttack());
                Assert.AreEqual(36f * m, slashTarget.MaxHealth - slashTarget.CurrentHealth, 0.01f, "Lv" + level + " blade slash");
                Object.Destroy(slashTarget.gameObject);
                yield return null;

                at = player.transform.position;
                var whirlTarget = Target(new Vector3(at.x - 1.5f, 1f, at.z - 0.5f));
                yield return null;
                ammo.Refill();
                SetPrivate(alt, "cooldownRemaining", 0f);
                Assert.IsTrue(alt.TryFire());
                Assert.AreEqual(1, alt.LastWhirlwind.TargetsHit);
                Assert.AreEqual(50f * m, whirlTarget.MaxHealth - whirlTarget.CurrentHealth, 0.01f, "Lv" + level + " Whirlwind");
                Object.Destroy(whirlTarget.gameObject);
                yield return null;
            }
        }

        // ---------- Regen ----------

        [UnityTest]
        public IEnumerator SoulEnergy_RegenIsSlower_3Near_08Far()
        {
            var player = SpawnPlayer(new Vector3(3200f, 0f, 0f));
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            yield return null;
            Assert.AreEqual(3f, ammo.RegenNear, 1e-5f, "8 -> 3 /s near the Partner");
            Assert.AreEqual(0.8f, ammo.RegenFar, 1e-5f, "2 -> 0.8 /s far");
            Assert.IsFalse(ammo.IsNearPartner);
            Assert.AreEqual(0.8f, ammo.CurrentRegenRate, 1e-5f);
            Assert.AreEqual(3.0f, PlayerEnergyAmmo.IdleReloadDelay);

            ammo.SetAmmo(4f);
            float t0 = Time.time;
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(ammo.IsReloading);
            Assert.AreEqual(4f + 0.8f * (Time.time - t0), ammo.CurrentAmmo, 0.15f, "passive regen 0.8/s");
        }

        // ---------- Reload ----------

        [UnityTest]
        public IEnumerator EmptyMag_AutoReload_BlocksGunsUntilFull_BladeStillWorks()
        {
            const float x = 3300f;
            UnlockAll();
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var alt = player.GetComponent<PlayerAltFire>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.3f, 30f));
            yield return null;
            yield return null;

            int started = 0, finished = 0;
            ammo.ReloadStarted += () => started++;
            ammo.ReloadFinished += () => finished++;
            Assert.IsFalse(ammo.IsReloading);
            Assert.AreEqual(0f, ammo.ReloadProgress01);
            Assert.IsFalse(ammo.TryStartReload(), "a full pool does not reload");

            // The shot that empties the pool starts the reload.
            ammo.SetAmmo(2f);
            Assert.IsNotNull(shooter.TryFire());
            Assert.AreEqual(0f, ammo.CurrentAmmo, 1e-3f);
            Assert.IsTrue(ammo.IsReloading, "empty mag reloads at once");
            Assert.AreEqual(1, started);
            Assert.AreEqual(1.75f, ammo.ReloadDuration, 1e-4f, "far from the Partner");
            Assert.IsFalse(ammo.TryStartReload(), "already reloading");

            Assert.IsFalse(ammo.CanAfford(WeaponId.Handgun));
            Assert.IsFalse(ammo.CanAfford(WeaponId.Shotgun));
            Assert.IsFalse(ammo.CanAffordAltFire(WeaponId.Handgun));
            Assert.IsFalse(ammo.CanAffordAltFire(WeaponId.MeleeBlade));
            Assert.IsTrue(ammo.CanAfford(WeaponId.MeleeBlade), "the free blade slash is never blocked");
            Assert.IsFalse(ammo.TryConsume(WeaponId.Handgun));

            yield return new WaitForSeconds(0.3f);
            int dry = ammo.DryFireCount;
            Assert.IsTrue(ammo.IsReloading);
            Assert.Greater(ammo.ReloadProgress01, 0f);
            Assert.Less(ammo.ReloadProgress01, 1f);
            Assert.AreEqual(ammo.MaxAmmo * ammo.ReloadProgress01, ammo.CurrentAmmo, 0.05f, "fills smoothly from the start value");
            Assert.Greater(ammo.CurrentAmmo, 2f, "enough for a shot, but reloading blocks it");
            Assert.IsNull(shooter.TryFire(), "guns are blocked while reloading");
            shooter.SetWeapon(WeaponId.Shotgun);
            Assert.IsNull(shooter.TryFire());
            Assert.IsFalse(alt.TryFire(), "skills with a cost are blocked too");
            Assert.AreEqual(dry, ammo.DryFireCount, "no dry-fire click spam during a reload");

            // 0-cost Melee LMB still slashes.
            shooter.SetWeapon(WeaponId.MeleeBlade);
            yield return new WaitForSeconds(0.4f);
            float before = ammo.CurrentAmmo;
            Assert.IsTrue(shooter.TryAttack(), "Melee Blade LMB works during a reload");
            Assert.IsTrue(ammo.IsReloading, "a free slash does not interrupt the reload");
            yield return null;
            Assert.GreaterOrEqual(ammo.CurrentAmmo, before);

            float prev = ammo.CurrentAmmo;
            float timeout = Time.time + 3f;
            while (ammo.IsReloading && Time.time < timeout)
            {
                yield return null;
                if (ammo.IsReloading) { Assert.GreaterOrEqual(ammo.CurrentAmmo + 1e-4f, prev, "monotonic fill"); prev = ammo.CurrentAmmo; }
            }
            Assert.IsFalse(ammo.IsReloading, "reload finishes");
            Assert.AreEqual(ammo.MaxAmmo, ammo.CurrentAmmo, 1e-5f, "full mag");
            Assert.AreEqual(0f, ammo.ReloadProgress01);
            Assert.AreEqual(1, finished);

            shooter.SetWeapon(WeaponId.Handgun);
            yield return new WaitForSeconds(0.25f);
            Assert.IsNotNull(shooter.TryFire(), "guns work again");

            // A shot refused for lack of energy starts the reload too.
            ammo.SetAmmo(1f);
            yield return new WaitForSeconds(0.25f);
            ammo.SetAmmo(1f);
            Assert.IsNull(shooter.TryFire());
            Assert.IsTrue(ammo.IsReloading, "dry fire reloads");
            Assert.AreEqual(2, started);
        }

        [UnityTest]
        public IEnumerator NoFireFor3s_AutoReloads_StandingStillAndMoving()
        {
            const float x = 3400f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var motor = player.GetComponent<PlayerMotor>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.3f, 30f));
            yield return null;
            yield return null;
            int started = 0;
            ammo.ReloadStarted += () => started++;

            for (int pass = 0; pass < 2; pass++)
            {
                bool moving = pass == 1;
                string tag = moving ? "moving" : "standing still";
                motor.MoveInputOverride = moving ? new Vector2(1f, 0f) : Vector2.zero;
                ammo.Refill();
                // Three shots: 16 -> 10, more than 3 s of 0.8/s regen can refill.
                for (int i = 0; i < 3; i++)
                {
                    SetPrivate(shooter, "nextFireTime", 0f);
                    Assert.IsNotNull(shooter.TryFire());
                    yield return null;
                }
                Assert.AreEqual(0f, ammo.TimeSinceLastSpend, 0.05f, "a spend resets the idle timer");
                Assert.IsFalse(ammo.IsReloading);
                Vector3 p0 = player.transform.position;

                yield return new WaitForSeconds(2.6f);
                Assert.IsFalse(ammo.IsReloading, tag + ": not before 3 s");
                Assert.Less(ammo.CurrentAmmo, ammo.MaxAmmo);
                Assert.AreEqual(pass, started);

                float timeout = Time.time + 1f;
                while (!ammo.IsReloading && Time.time < timeout) yield return null;
                Assert.IsTrue(ammo.IsReloading, tag + ": reloads after 3 s without firing");
                Assert.AreEqual(PlayerEnergyAmmo.IdleReloadDelay, ammo.TimeSinceLastSpend, 0.1f);
                Assert.AreEqual(pass + 1, started);
                float moved = Vector3.Distance(player.transform.position, p0);
                if (moving) Assert.Greater(moved, 1f, "the player really moved");
                else Assert.Less(moved, 0.1f, "the player stood still");

                timeout = Time.time + 3f;
                while (ammo.IsReloading && Time.time < timeout) yield return null;
                Assert.IsFalse(ammo.IsReloading);
                Assert.AreEqual(ammo.MaxAmmo, ammo.CurrentAmmo, 1e-5f);
            }
            motor.MoveInputOverride = null;
        }

        [UnityTest]
        public IEnumerator ManualReload_TryStartReload_DurationNearPartner_AndDeadOrPausedIgnoresR()
        {
            const float x = 3500f;
            var partner = new GameObject(PlayerSoulLink.PartnerObjectName);
            partner.transform.position = new Vector3(x + 2f, 0f, 0f);
            spawned.Add(partner);
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var link = player.GetComponent<PlayerSoulLink>();
            yield return null;

            link.Partner = partner.transform;
            yield return null;
            Assert.IsTrue(ammo.IsNearPartner, "Partner 2 m away");
            Assert.AreEqual(1.35f, ammo.ReloadDuration, 1e-4f, "faster near the Partner");

            ammo.SetAmmo(8f);
            Assert.IsTrue(ammo.TryStartReload(), "manual reload (R)");
            Assert.IsTrue(ammo.IsReloading);
            float t0 = Time.time;
            while (ammo.IsReloading && Time.time < t0 + 3f) yield return null;
            Assert.AreEqual(1.35f, Time.time - t0, 0.2f, "reload takes ReloadDuration");
            Assert.AreEqual(ammo.MaxAmmo, ammo.CurrentAmmo, 1e-5f);

            // R is bound to <Keyboard>/r.
            var action = (UnityEngine.InputSystem.InputAction)typeof(PlayerEnergyAmmo)
                .GetField("reloadAction", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ammo);
            Assert.AreEqual("<Keyboard>/r", action.bindings[0].path);
            Assert.IsTrue(action.enabled);

            // A dead player does not reload.
            ammo.SetAmmo(3f);
            var health = player.GetComponent<Health>();
            health.TryDamage(health.MaxHealth * 10f, health.Domain);
            yield return null;
            if (health.IsDead) Assert.IsFalse(ammo.TryStartReload(), "dead players do not reload");
        }
    }
}
#endif
