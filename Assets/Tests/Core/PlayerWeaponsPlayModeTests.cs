#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>RunEconomy contract, Shotgun, Melee Blade, 1/2/3 quick switch and the hand-model swap.</summary>
    public class PlayerWeaponsPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private readonly List<GameObject> spawned = new List<GameObject>();
        private Keyboard keyboard;
        private InputSettings originalSettings;

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            PlayerUpgradeRun.Reset();
            yield return CoreTestScene.LoadIsolated(); // also RunEconomy.ResetMetaForTests()
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) Object.Destroy(go);
            spawned.Clear();
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
            foreach (var f in Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None)) if (f != null) Object.Destroy(f.gameObject);
            if (keyboard != null) { InputSystem.RemoveDevice(keyboard); keyboard = null; }
            if (originalSettings != null)
            {
                InputSettings temp = InputSystem.settings;
                InputSystem.settings = originalSettings;
                originalSettings = null;
                if (temp != null) Object.Destroy(temp);
            }
            PlayerUpgradeRun.Reset();
            RunEconomy.ResetMetaForTests();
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
            go.SetActive(false); // configure before Health.Awake initializes current health
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(CultureInfo.InvariantCulture) + ",\"domain\":" + (int)domain + "}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private static void UnlockAll()
        {
            RunEconomy.AddCpu(RunEconomy.ShotgunCost + RunEconomy.MeleeBladeCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
        }

        private IEnumerator Tap(Key key)
        {
            if (keyboard == null)
            {
                // Editor default: keyboard input only reaches Play Mode while the Game view has focus. Use a temporary
                // settings copy (the project's input settings asset is never modified) so the test ignores focus.
                originalSettings = InputSystem.settings;
                InputSettings copy = Object.Instantiate(originalSettings);
                copy.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                copy.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings = copy;
                keyboard = InputSystem.AddDevice<Keyboard>("TestKeyboard");
                yield return null;
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        // ---------- RunEconomy ----------

        [UnityTest]
        public IEnumerator RunEconomy_RamCpuUnlocksAndEquip()
        {
            yield return null;
            int ramEvents = 0, cpuEvents = 0, lastRam = -1;
            var weaponEvents = new List<WeaponId>();
            System.Action<int> onRam = v => { ramEvents++; lastRam = v; };
            System.Action<int> onCpu = _ => cpuEvents++;
            System.Action<WeaponId> onWeapon = w => weaponEvents.Add(w);
            RunEconomy.RamChanged += onRam; RunEconomy.CpuChanged += onCpu; RunEconomy.WeaponChanged += onWeapon;
            try
            {
                // RAM (run)
                Assert.AreEqual(0, RunEconomy.RunRam);
                RunEconomy.AddRam(0); RunEconomy.AddRam(-5);
                Assert.AreEqual(0, ramEvents, "non-positive RAM ignored");
                RunEconomy.AddRam(12);
                Assert.AreEqual(12, RunEconomy.RunRam);
                Assert.AreEqual(12, lastRam);
                Assert.IsFalse(RunEconomy.TrySpendRam(13), "cannot overspend");
                Assert.IsFalse(RunEconomy.TrySpendRam(-1));
                Assert.AreEqual(12, RunEconomy.RunRam);
                Assert.IsTrue(RunEconomy.TrySpendRam(5));
                Assert.AreEqual(7, RunEconomy.RunRam);
                RunEconomy.ResetRun();
                Assert.AreEqual(0, RunEconomy.RunRam);
                Assert.AreEqual(3, ramEvents);

                // CPU (meta, PlayerPrefs)
                Assert.AreEqual(0, RunEconomy.SavedCpu);
                RunEconomy.AddCpu(2);
                Assert.AreEqual(2, RunEconomy.SavedCpu);
                Assert.AreEqual(2, PlayerPrefs.GetInt("TheBond.Economy.Cpu"), "CPU is saved in PlayerPrefs");

                // Unlocks
                Assert.AreEqual(0, RunEconomy.GetWeaponCost(WeaponId.Handgun));
                Assert.AreEqual(3, RunEconomy.GetWeaponCost(WeaponId.Shotgun));
                Assert.AreEqual(4, RunEconomy.GetWeaponCost(WeaponId.MeleeBlade));
                Assert.IsTrue(RunEconomy.IsWeaponUnlocked(WeaponId.Handgun), "Handgun always unlocked");
                Assert.IsFalse(RunEconomy.IsWeaponUnlocked(WeaponId.Shotgun));
                Assert.IsFalse(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun), "2 CPU < 3");
                Assert.AreEqual(2, RunEconomy.SavedCpu, "a failed unlock spends nothing");
                Assert.IsFalse(RunEconomy.TryEquipWeapon(WeaponId.Shotgun), "locked weapons cannot be equipped");

                RunEconomy.AddCpu(5);
                Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
                Assert.AreEqual(4, RunEconomy.SavedCpu);
                Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun), "already unlocked");
                Assert.AreEqual(4, RunEconomy.SavedCpu, "re-unlocking is free");
                Assert.IsTrue(RunEconomy.TrySpendCpu(1));
                Assert.IsFalse(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade), "3 CPU < 4");
                RunEconomy.AddCpu(1);
                Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
                Assert.AreEqual(0, RunEconomy.SavedCpu);
                Assert.IsFalse(RunEconomy.TrySpendCpu(1));
                Assert.AreEqual(6, cpuEvents, "add, add, unlock, spend, add, unlock; failed spends raise nothing");

                // Loadout
                Assert.AreEqual(WeaponId.Handgun, RunEconomy.EquippedWeapon);
                Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
                Assert.AreEqual(WeaponId.Shotgun, RunEconomy.EquippedWeapon);
                Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun), "re-equip is fine");
                Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
                CollectionAssert.AreEqual(new[] { WeaponId.Shotgun, WeaponId.MeleeBlade }, weaponEvents, "one event per real change");

                // A new run keeps meta progress
                RunEconomy.ResetRun();
                Assert.AreEqual(WeaponId.MeleeBlade, RunEconomy.EquippedWeapon);
                Assert.IsTrue(RunEconomy.IsWeaponUnlocked(WeaponId.Shotgun));

                RunEconomy.ResetMetaForTests();
                Assert.AreEqual(0, RunEconomy.SavedCpu);
                Assert.IsFalse(RunEconomy.IsWeaponUnlocked(WeaponId.MeleeBlade));
                Assert.AreEqual(WeaponId.Handgun, RunEconomy.EquippedWeapon);
            }
            finally
            {
                RunEconomy.RamChanged -= onRam; RunEconomy.CpuChanged -= onCpu; RunEconomy.WeaponChanged -= onWeapon;
            }
        }

        // ---------- Shotgun ----------

        [UnityTest]
        public IEnumerator Shotgun_FiresFivePelletSpread_WithUpgradesAndHeavyFeedback()
        {
            UnlockAll();
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            PlayerUpgradeRun.Add(PlayerStatusPresets.PiercingRail);
            PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
            PlayerUpgradeRun.Add(PlayerStatusPresets.OverclockedCadence);

            var player = SpawnPlayer(new Vector3(1400f, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var audio = player.GetComponentInChildren<PlayerAudio>();
            var recoil = player.GetComponentInChildren<PlayerGunRecoil>();
            var target = Target(new Vector3(1400f, 1f, 3.6f), new Vector3(3.2f, 2.6f, 1f));
            int fired = 0;
            shooter.Fired += _ => fired++;
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(1400f, 1.3f, 30f));
            yield return null;
            yield return null;

            Assert.AreEqual(WeaponId.Shotgun, shooter.CurrentWeapon, "loadout equips RunEconomy.EquippedWeapon");
            Assert.AreEqual(10f, shooter.EffectivePelletDamage, 1e-4f);
            Assert.AreEqual(0.62f / 1.25f, shooter.EffectiveFireInterval, 1e-4f, "OverclockedCadence shortens the shotgun cooldown");

            PlayerProjectile centre = shooter.TryFire();
            Assert.IsNotNull(centre);
            Assert.AreEqual(1, fired, "one Fired per trigger pull");
            Assert.AreEqual(5, shooter.LastVolley.Count, "5 pellets");
            Assert.IsTrue(shooter.LastVolley.Contains(centre));
            var angles = shooter.LastVolley.Select(p => Vector3.SignedAngle(centre.Direction, p.Direction, Vector3.up)).OrderBy(a => a).ToArray();
            float[] expected = { -20f, -10f, 0f, 10f, 20f };
            for (int i = 0; i < 5; i++) Assert.AreEqual(expected[i], angles[i], 0.05f, "40 degree flat cone");
            foreach (var p in shooter.LastVolley)
            {
                Assert.AreEqual(DamageDomain.Physical, p.Domain);
                Assert.AreEqual(10f, p.Damage, 1e-4f);
                Assert.AreEqual(1, p.PiercesLeft, "PiercingRail applies to pellets");
                Assert.AreEqual(1, p.BouncesLeft, "RicochetRounds applies to pellets");
                Assert.AreEqual(0f, p.Direction.y, 1e-4f);
            }
            Assert.AreEqual(1, audio.ShotgunPlays, "layered shotgun blast");
            Assert.AreEqual(0, audio.ShotPlays, "no pistol sound for the shotgun");
            Assert.Greater(recoil.CurrentKick, 0.1f, "heavy recoil");
            Assert.IsNull(shooter.TryFire(), "0.62 s cooldown");

            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(100f - 5f * 10f, target.CurrentHealth, 1e-3f, "all 5 pellets land point-blank: 50 damage");

            yield return new WaitForSeconds(0.25f);
            Assert.IsNotNull(shooter.TryFire(), "ready again after the (overclocked) cooldown");
        }

        // ---------- Melee Blade ----------

        [UnityTest]
        public IEnumerator MeleeBlade_HitsEveryPhysicalTargetInArc_ChargesBondSync_AndLunges()
        {
            UnlockAll();
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            const float x = 1500f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var bond = player.GetComponent<PlayerBondSync>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            var audio = player.GetComponentInChildren<PlayerAudio>();
            var laserLine = player.GetComponentInChildren<PlayerAimLaser>(true).GetComponent<LineRenderer>();

            var ahead = Target(new Vector3(x, 1f, 2f), new Vector3(0.6f, 2.6f, 1f));
            var angled = Target(new Vector3(x + 1.2f, 1f, 1.6f), new Vector3(0.6f, 2.6f, 1f));      // ~40 degrees off the aim
            var behind = Target(new Vector3(x, 1f, -2f), new Vector3(0.6f, 2.6f, 1f));
            var tooFar = Target(new Vector3(x, 1f, 4.6f), new Vector3(0.6f, 2.6f, 1f));            // near face 4.1 m > 2.9 m
            var side = Target(new Vector3(x + 2f, 1f, 0f), new Vector3(0.6f, 2.6f, 0.6f));          // 90 degrees
            var digital = Target(new Vector3(x - 0.6f, 1f, 1.0f), new Vector3(0.4f, 2.6f, 0.6f), 100f, DamageDomain.Digital);

            int fired = 0, slashed = 0, hitsReported = 0;
            shooter.Fired += _ => fired++;
            shooter.Slashed += s => { slashed++; hitsReported = s.TargetsHit; };
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1f, 20f));
            yield return null;
            yield return null;

            Assert.AreEqual(WeaponId.MeleeBlade, shooter.CurrentWeapon);
            Assert.IsFalse(laserLine.enabled, "no aim laser while holding the blade");
            Assert.AreEqual(0.34f, shooter.EffectiveFireInterval, 1e-4f);
            float startZ = player.transform.position.z;

            Assert.IsTrue(shooter.TryAttack());
            Assert.AreEqual(1, slashed);
            Assert.AreEqual(0, fired, "the blade fires no bolts");
            Assert.AreEqual(2, hitsReported);
            Assert.AreEqual(100f - 36f, ahead.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f - 36f, angled.CurrentHealth, 1e-3f, "the 110 degree arc covers targets off the aim line");
            Assert.AreEqual(100f, behind.CurrentHealth);
            Assert.AreEqual(100f, tooFar.CurrentHealth, "2.9 m reach");
            Assert.AreEqual(100f, side.CurrentHealth);
            Assert.AreEqual(100f, digital.CurrentHealth, "Physical blade never damages digital actors");
            Assert.AreEqual(2, combat.HitCount, "hits route through PlayerCombatEvents.Deal");
            Assert.AreEqual(2f * 0.025f, bond.BondSyncCharge01, 1e-4f, "each blade hit charges Bond Sync");
            Assert.AreEqual(1, audio.SlashPlays);
            Assert.IsNotNull(Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None).FirstOrDefault(f => f.name == "VFX_BladeSlash"), "slash arc VFX");
            Assert.IsFalse(shooter.TryAttack(), "0.34 s cooldown");

            yield return new WaitForSeconds(0.15f);
            float lunge = player.transform.position.z - startZ;
            Assert.That(lunge, Is.InRange(0.2f, 0.5f), "slight forward lunge");

            yield return new WaitForSeconds(0.25f);
            Assert.IsTrue(shooter.TryAttack());
            Assert.AreEqual(100f - 72f, ahead.CurrentHealth, 1e-3f);
        }

        [UnityTest]
        public IEnumerator MeleeBlade_KillTriggersVolatileImpactAndAdrenaline()
        {
            UnlockAll();
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            PlayerUpgradeRun.Add(PlayerStatusPresets.VolatileImpact);
            PlayerUpgradeRun.Add(PlayerStatusPresets.AdrenalineLoop);
            const float x = 1600f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var effects = player.GetComponent<PlayerUpgradeEffects>();
            var stats = player.GetComponent<PlayerStats>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            var weak = Target(new Vector3(x, 1f, 1.8f), new Vector3(0.6f, 2.6f, 0.6f), 30f);
            var bystander = Target(new Vector3(x + 1.6f, 1f, 3.2f), new Vector3(0.6f, 2.6f, 0.6f)); // outside the blade, inside the blast
            var kills = new List<PlayerDamageSource>();
            combat.Killed += (_, __, s) => kills.Add(s);
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1f, 20f));
            yield return null;
            yield return null;

            Assert.IsTrue(shooter.TrySlash());
            Assert.IsTrue(weak.IsDead);
            Assert.AreEqual(PlayerDamageSource.Melee, kills[0]);
            Assert.AreEqual(1, effects.BlastCount, "a blade kill sets off Volatile Impact");
            Assert.AreEqual(100f - effects.BlastDamage, bystander.CurrentHealth, 1e-3f);
            Assert.IsTrue(stats.HasStatus(PlayerStatusPresets.AdrenalineSurge.Id), "AdrenalineLoop surge on a blade kill");
        }

        // ---------- Quick switch and hand models ----------

        [UnityTest]
        public IEnumerator QuickSwitch_123_SwapsWeaponAndHeldModel()
        {
            UnlockAll();
            var player = SpawnPlayer(new Vector3(1700f, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var loadout = player.GetComponent<PlayerWeaponLoadout>();
            Assert.IsNotNull(loadout, "Player.prefab has PlayerWeaponLoadout");
            Transform socket = player.transform.Find("Visual/WeaponSocket_R");
            GameObject handgun = socket.Find("WPN_Handgun").gameObject;
            GameObject shotgun = socket.Find("WPN_Shotgun").gameObject;
            GameObject blade = socket.Find("WPN_MeleeBlade").gameObject;
            Transform muzzle = shooter.Muzzle;
            foreach (var m in new[] { handgun, shotgun, blade })
                Assert.IsTrue(m.GetComponentsInChildren<Renderer>(true).Length > 0, m.name + " has a real mesh");
            yield return null;

            Assert.AreEqual(WeaponId.Handgun, shooter.CurrentWeapon);
            Assert.AreSame(handgun, loadout.ActiveModel);
            Assert.IsTrue(handgun.activeInHierarchy);
            Assert.IsFalse(shotgun.activeInHierarchy);
            Assert.IsFalse(blade.activeInHierarchy);
            float handgunMuzzleZ = muzzle.localPosition.z;

            yield return Tap(Key.Digit2);
            Assert.AreEqual(WeaponId.Shotgun, shooter.CurrentWeapon, "key 2 = Shotgun");
            Assert.AreEqual(WeaponId.Shotgun, RunEconomy.EquippedWeapon, "the choice is saved");
            Assert.IsTrue(shotgun.activeInHierarchy);
            Assert.IsFalse(handgun.activeInHierarchy);
            Assert.IsFalse(blade.activeInHierarchy);
            Assert.Greater(muzzle.localPosition.z, handgunMuzzleZ + 0.2f, "muzzle moves to the longer shotgun barrel");

            yield return Tap(Key.Digit3);
            Assert.AreEqual(WeaponId.MeleeBlade, shooter.CurrentWeapon, "key 3 = Melee Blade");
            Assert.IsTrue(blade.activeInHierarchy);
            Assert.IsFalse(shotgun.activeInHierarchy);
            Assert.IsFalse(handgun.activeInHierarchy);

            yield return Tap(Key.Digit1);
            Assert.AreEqual(WeaponId.Handgun, shooter.CurrentWeapon, "key 1 = Handgun");
            Assert.IsTrue(handgun.activeInHierarchy);
            Assert.IsFalse(blade.activeInHierarchy);
            Assert.AreEqual(handgunMuzzleZ, muzzle.localPosition.z, 1e-4f);
            Assert.AreEqual(3, loadout.SwitchCount);
            yield return null;
            Assert.IsTrue(player.GetComponentInChildren<PlayerAimLaser>().GetComponent<LineRenderer>().enabled, "laser back with a gun");
        }

        [UnityTest]
        public IEnumerator QuickSwitch_IgnoresLockedWeapons()
        {
            var player = SpawnPlayer(new Vector3(1800f, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var loadout = player.GetComponent<PlayerWeaponLoadout>();
            yield return null;

            yield return Tap(Key.Digit2);
            yield return Tap(Key.Digit3);
            Assert.AreEqual(WeaponId.Handgun, shooter.CurrentWeapon, "locked weapons cannot be selected");
            Assert.IsFalse(loadout.TrySelect(WeaponId.Shotgun));
            Assert.AreEqual(0, loadout.SwitchCount);

            RunEconomy.AddCpu(3);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun), "e.g. a hub/UI equips it");
            Assert.AreEqual(WeaponId.Shotgun, shooter.CurrentWeapon, "the live player follows RunEconomy.WeaponChanged");
            Assert.AreSame(player.transform.Find("Visual/WeaponSocket_R/WPN_Shotgun").gameObject, loadout.ActiveModel);
        }
    }
}
#endif
