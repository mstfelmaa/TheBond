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
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>
    /// Health any-domain damage and BeforeFatalDamage, Last Stand, Soul Dash + Soul Overcharge, Soul Energy ammo and
    /// the Bond Combo / staggered-melee hooks.
    /// </summary>
    public class PlayerSoulPlayModeTests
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
            foreach (var f in Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None)) if (f != null) Object.Destroy(f.gameObject);
            PlayerCombatEvents.SetMeleeBonusMultiplier(null);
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

        private Health Target(Vector3 position, Vector3 size, float maxHealth = 100f, DamageDomain domain = DamageDomain.Physical, bool primitive = true)
        {
            var go = primitive ? GameObject.CreatePrimitive(PrimitiveType.Cube) : new GameObject();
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

        private GameObject Partner(Vector3 position)
        {
            var go = new GameObject(PlayerSoulLink.PartnerObjectName); // no collider: never blocks shots
            go.transform.position = position;
            spawned.Add(go);
            return go;
        }

        // ---------- Health contract extensions ----------

        [UnityTest]
        public IEnumerator Health_TryDamageAnyDomain_AndBeforeFatalDamage()
        {
            var physical = Target(new Vector3(2000f, 1f, 0f), Vector3.one, 100f, DamageDomain.Physical, false);
            yield return null;

            Assert.IsFalse(physical.TryDamage(10f, DamageDomain.Digital), "TryDamage still rejects the other domain");
            Assert.IsTrue(physical.TryDamageAnyDomain(30f), "any-domain damage ignores Domain");
            Assert.AreEqual(70f, physical.CurrentHealth, 1e-4f);
            Assert.IsFalse(physical.TryDamageAnyDomain(0f));
            Assert.IsFalse(physical.TryDamageAnyDomain(-5f));
            physical.IsInvulnerable = true;
            Assert.IsFalse(physical.TryDamageAnyDomain(10f), "invulnerable targets reject any-domain damage");
            physical.IsInvulnerable = false;

            int died = 0, asked = 0;
            physical.Died += _ => died++;
            bool cancel = true, heal = true;
            physical.BeforeFatalDamage += () => { asked++; return false; };
            physical.BeforeFatalDamage += () =>
            {
                asked++;
                Assert.AreEqual(0f, physical.CurrentHealth, 1e-4f, "listeners see the fatal value");
                Assert.IsFalse(physical.IsDead, "not dead yet inside the listener");
                if (cancel && heal) physical.TryHeal(40f);
                return cancel;
            };

            Assert.IsFalse(physical.TryDamage(10f, DamageDomain.Digital), "wrong domain never reaches the fatal check");
            Assert.AreEqual(0, asked);
            Assert.IsTrue(physical.TryDamage(500f, DamageDomain.Physical), "fatal hit is still an accepted hit");
            Assert.AreEqual(2, asked, "every listener is asked until one cancels");
            Assert.AreEqual(0, died, "cancelled death raises no Died");
            Assert.IsFalse(physical.IsDead);
            Assert.AreEqual(40f, physical.CurrentHealth, 1e-4f, "listener healing is kept");

            heal = false;
            Assert.IsTrue(physical.TryDamageAnyDomain(40f), "a cancelled fatal any-domain hit");
            Assert.IsFalse(physical.IsDead);
            Assert.AreEqual(1f, physical.CurrentHealth, 1e-4f, "a cancel without healing leaves 1 health");

            cancel = false;
            Assert.IsTrue(physical.TryDamageAnyDomain(5f));
            Assert.IsTrue(physical.IsDead);
            Assert.AreEqual(1, died, "Died raised once when nobody cancels");
            Assert.IsFalse(physical.TryDamageAnyDomain(5f), "dead targets reject damage");
            Assert.AreEqual(1, died);

            var plain = Target(new Vector3(2002f, 1f, 0f), Vector3.one, 50f, DamageDomain.Digital, false);
            int plainDied = 0;
            plain.Died += _ => plainDied++;
            Assert.IsTrue(plain.TryDamageAnyDomain(80f));
            Assert.IsTrue(plain.IsDead, "no listeners: unchanged death behaviour");
            Assert.AreEqual(1, plainDied);
        }

        // ---------- Last Stand ----------

        [UnityTest]
        public IEnumerator LastStand_CancelsDeathOnce_HealsHalf_IFrames_KnockbackAndEvent()
        {
            const float x = 2100f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var health = player.GetComponent<Health>();
            var lastStand = player.GetComponent<PlayerLastStand>();
            Assert.IsNotNull(lastStand, "Player.prefab carries PlayerLastStand");

            var enemyGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            enemyGo.transform.position = new Vector3(x + 2f, 1f, 0f);
            enemyGo.AddComponent<Health>();
            var rb = enemyGo.AddComponent<Rigidbody>();
            rb.useGravity = false;
            spawned.Add(enemyGo);
            var prop = Target(new Vector3(x - 2f, 1f, 0f), new Vector3(0.6f, 0.6f, 0.6f)); // static prop: not pushed
            CoreTestScene.SyncPhysics();

            float offline = -1f;
            int died = 0;
            System.Action<float> onLastStand = s => offline = s;
            PlayerLastStand.LastStandTriggered += onLastStand;
            health.Died += _ => died++;
            try
            {
                yield return null;
                yield return null;
                Assert.IsTrue(lastStand.LastStandAvailable);

                Assert.IsTrue(health.TryDamage(health.MaxHealth * 5f, DamageDomain.Physical));
                Assert.IsFalse(health.IsDead, "Last Stand cancels the fatal hit");
                Assert.AreEqual(0, died, "no Died");
                Assert.AreEqual(health.MaxHealth * 0.5f, health.CurrentHealth, 1e-3f, "healed to 50%");
                Assert.IsFalse(lastStand.LastStandAvailable, "once per sector/run");
                Assert.AreEqual(12f, offline, 1e-4f, "LastStandTriggered carries the 12 s Partner offline time");
                Assert.IsTrue(lastStand.IsLastStandInvulnerable);
                Assert.IsTrue(health.IsInvulnerable, "1.5 s i-frames");
                Assert.IsFalse(health.TryDamage(10f, DamageDomain.Physical));
                Assert.AreEqual(1, lastStand.LastPulseKnockbacks, "pulse pushes the mobile enemy only");
                Assert.Greater(Vector3.Dot(rb.linearVelocity, Vector3.right), 1f, "pushed straight away from the Operative");
                Assert.AreEqual(new Vector3(x - 2f, 1f, 0f), prop.transform.position, "static props stay put");
                Assert.IsNotNull(Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None).FirstOrDefault(f => f.name == "VFX_LastStandPulse"), "cyan pulse VFX");

                yield return new WaitForSeconds(0.8f);
                Assert.IsTrue(health.IsInvulnerable, "still protected mid i-frames");
                yield return new WaitForSeconds(0.9f);
                Assert.IsFalse(health.IsInvulnerable, "i-frames end after 1.5 s");

                Assert.IsTrue(health.TryDamage(health.MaxHealth * 5f, DamageDomain.Physical));
                Assert.IsTrue(health.IsDead, "the second fatal hit kills");
                Assert.AreEqual(1, died);
                Assert.AreEqual(1, lastStand.TriggerCount);
            }
            finally { PlayerLastStand.LastStandTriggered -= onLastStand; }
        }

        // ---------- Soul Dash ----------

        [UnityTest]
        public IEnumerator SoulDash_NearPartner_BonusIFrames_OverchargeHitsBothDomains()
        {
            const float x = 2200f;
            Partner(new Vector3(x + 1f, 0f, 0f));
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            var link = player.GetComponent<PlayerSoulLink>();
            var shooter = player.GetComponent<PlayerShooter>();
            var health = player.GetComponent<Health>();
            Assert.IsNotNull(link, "Player.prefab carries PlayerSoulLink");
            yield return null;
            yield return null;

            Assert.IsNotNull(link.Partner, "found by the name DigitalPartner");
            Assert.IsFalse(link.IsSoulOvercharged);
            Assert.IsTrue(motor.TryDash(Vector3.forward));
            Assert.AreEqual(1, link.SoulDashCount);
            Assert.IsTrue(link.IsSoulOvercharged, "Soul Overcharge");
            Assert.AreEqual(4.5f, link.SoulOverchargeRemaining, 1e-3f);
            Assert.AreEqual(motor.DashIFrames + 0.35f, motor.IFramesRemaining, 1e-3f, "+0.35 s bonus i-frames");
            Assert.IsNotNull(Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None).FirstOrDefault(f => f.name == "VFX_SoulDash"));

            yield return new WaitForSeconds(0.35f);
            Assert.IsTrue(health.IsInvulnerable, "past the base 0.22 s dash i-frames");
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(health.IsInvulnerable, "bonus i-frames end");
            Assert.IsTrue(link.IsSoulOvercharged);

            // Soul-charged pistol bolt damages a Digital enemy.
            Vector3 p = player.transform.position;
            var digital = Target(new Vector3(p.x, 1f, p.z + 4f), new Vector3(1.6f, 2.6f, 0.6f), 100f, DamageDomain.Digital);
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(p.x, 1.3f, p.z + 30f));
            yield return null;
            PlayerProjectile bolt = shooter.TryFire();
            Assert.IsNotNull(bolt);
            Assert.IsTrue(bolt.IsSoulCharged, "bolts are Soul-charged");
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(100f - 18f, digital.CurrentHealth, 1e-3f, "Soul-charged bolt hits Digital");
            Object.Destroy(digital.gameObject);

            // Soul-charged pellets.
            var physical = Target(new Vector3(p.x, 1f, p.z + 4f), new Vector3(3.2f, 2.6f, 0.6f), 200f, DamageDomain.Physical);
            yield return null;
            shooter.SetWeapon(WeaponId.Shotgun);
            Assert.IsNotNull(shooter.TryFire());
            Assert.IsTrue(shooter.LastVolley.All(v => v.IsSoulCharged), "pellets are Soul-charged");
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(200f - 50f, physical.CurrentHealth, 1e-3f, "and still hit Physical");
            Object.Destroy(physical.gameObject);

            // Soul-charged blade cuts both layers.
            var bladeDigital = Target(new Vector3(p.x + 0.5f, 1f, p.z + 1.6f), new Vector3(0.6f, 2.6f, 0.6f), 100f, DamageDomain.Digital);
            var bladePhysical = Target(new Vector3(p.x - 0.7f, 1f, p.z + 1.6f), new Vector3(0.6f, 2.6f, 0.6f), 100f, DamageDomain.Physical);
            yield return null;
            shooter.SetWeapon(WeaponId.MeleeBlade);
            yield return new WaitForSeconds(0.65f);
            Assert.IsTrue(link.IsSoulOvercharged);
            Assert.IsTrue(shooter.TryAttack());
            Assert.AreEqual(100f - 36f, bladeDigital.CurrentHealth, 1e-3f, "Soul blade hits Digital");
            Assert.AreEqual(100f - 36f, bladePhysical.CurrentHealth, 1e-3f, "and Physical");
            Assert.IsNotNull(Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None).FirstOrDefault(f => f.name == "VFX_BladeSlashSoul"), "cyan-gold slash");
        }

        [UnityTest]
        public IEnumerator SoulDash_FarFromPartner_IsANormalDash()
        {
            const float x = 2300f;
            Partner(new Vector3(x + 3f, 0f, 0f));
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            var link = player.GetComponent<PlayerSoulLink>();
            var shooter = player.GetComponent<PlayerShooter>();
            yield return null;
            yield return null;

            Assert.IsTrue(motor.TryDash(Vector3.forward));
            Assert.AreEqual(0, link.SoulDashCount, "3 m > 1.8 m");
            Assert.IsFalse(link.IsSoulOvercharged);
            Assert.AreEqual(motor.DashIFrames, motor.IFramesRemaining, 1e-3f, "base i-frames only");

            yield return new WaitForSeconds(0.3f);
            Vector3 p = player.transform.position;
            var digital = Target(new Vector3(p.x, 1f, p.z + 4f), new Vector3(1.6f, 2.6f, 0.6f), 100f, DamageDomain.Digital);
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(p.x, 1.3f, p.z + 30f));
            yield return null;
            PlayerProjectile bolt = shooter.TryFire();
            Assert.IsNotNull(bolt);
            Assert.IsFalse(bolt.IsSoulCharged);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(100f, digital.CurrentHealth, "normal bolts pass through Digital enemies");
        }

        // ---------- Soul Energy ammo ----------

        [UnityTest]
        public IEnumerator SoulEnergy_CostsPerWeapon_BladeIsFree_RegenNearAndFar()
        {
            const float x = 2400f;
            var partner = Partner(new Vector3(x + 10f, 0f, 0f));
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var shooter = player.GetComponent<PlayerShooter>();
            Assert.IsNotNull(ammo, "Player.prefab carries PlayerEnergyAmmo");
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.3f, 30f));
            yield return null;
            yield return null;

            Assert.AreEqual(16f, ammo.MaxAmmo);
            Assert.AreEqual(16f, ammo.CurrentAmmo, 1e-4f, "starts full");
            Assert.AreEqual(1f, ammo.AmmoNormalized, 1e-4f);
            Assert.IsFalse(ammo.IsNearPartner, "10 m away");
            Assert.AreEqual(2f, ammo.CostFor(WeaponId.Handgun));
            Assert.AreEqual(5f, ammo.CostFor(WeaponId.Shotgun));
            Assert.AreEqual(0f, ammo.CostFor(WeaponId.MeleeBlade));

            Assert.IsNotNull(shooter.TryFire());
            Assert.AreEqual(14f, ammo.CurrentAmmo, 1e-3f, "pistol costs 2");

            ammo.SetAmmo(2f);
            shooter.SetWeapon(WeaponId.Shotgun);
            yield return new WaitForSeconds(0.25f);
            ammo.SetAmmo(2f);
            Assert.IsNull(shooter.TryFire(), "shotgun needs 5");
            Assert.AreEqual(1, ammo.DryFireCount);
            Assert.AreEqual(2f, ammo.CurrentAmmo, 1e-3f, "a refused shot spends nothing");
            ammo.SetAmmo(5f);
            Assert.IsNotNull(shooter.TryFire());
            Assert.AreEqual(0f, ammo.CurrentAmmo, 1e-3f, "shotgun costs 5");

            shooter.SetWeapon(WeaponId.MeleeBlade);
            yield return new WaitForSeconds(0.65f); // shotgun cooldown carries over
            ammo.SetAmmo(0f);
            Assert.IsTrue(shooter.TryAttack(), "the blade works on an empty pool");
            Assert.AreEqual(0f, ammo.CurrentAmmo, 1e-3f, "the blade is free");

            // Far regen: 0.8/s.
            ammo.SetAmmo(0f);
            float t0 = Time.time;
            yield return new WaitForSeconds(0.5f);
            float farRate = ammo.CurrentAmmo / (Time.time - t0);
            Assert.AreEqual(0.8f, farRate, 0.3f, "0.8/s far from the Partner");

            // Near regen: 3/s within 4.5 m.
            partner.transform.position = player.transform.position + new Vector3(3f, 0f, 0f);
            Assert.IsTrue(ammo.IsNearPartner);
            ammo.SetAmmo(0f);
            t0 = Time.time;
            yield return new WaitForSeconds(0.5f);
            float nearRate = ammo.CurrentAmmo / (Time.time - t0);
            Assert.AreEqual(3f, nearRate, 0.8f, "3/s near the Partner");

            ammo.SetAmmo(15.9f);
            yield return new WaitForSeconds(0.25f);
            Assert.AreEqual(16f, ammo.CurrentAmmo, 1e-4f, "capped at MaxAmmo");
        }

        // ---------- Bond Combo & staggered melee ----------

        [UnityTest]
        public IEnumerator BondCombo_BurstDamagesAnyDomain_WithVfxAndChime_AndStaggerMeleeBonus()
        {
            const float x = 2500f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var combat = player.GetComponent<PlayerCombatEvents>();
            var audio = player.GetComponentInChildren<PlayerAudio>();
            var shooter = player.GetComponent<PlayerShooter>();
            var digital = Target(new Vector3(x + 5f, 1f, 5f), new Vector3(0.6f, 2.6f, 0.6f), 100f, DamageDomain.Digital);
            var physical = Target(new Vector3(x - 5f, 1f, 5f), new Vector3(0.6f, 2.6f, 0.6f), 100f, DamageDomain.Physical);
            yield return null;
            yield return null;

            Assert.AreSame(combat, PlayerCombatEvents.Active, "the live player's hub");
            int bursts = 0;
            PlayerDamageSource lastSource = PlayerDamageSource.Bolt;
            System.Action<Health, Vector3> onCombo = (h, _) => bursts++;
            PlayerCombatEvents.BondComboTriggered += onCombo;
            combat.HitLanded += (h, d, pt, s) => lastSource = s;
            try
            {
                int hits = combat.HitCount;
                Assert.IsTrue(PlayerCombatEvents.TriggerBondCombo(digital, digital.transform.position));
                Assert.AreEqual(100f - 45f, digital.CurrentHealth, 1e-3f, "+45 shock damage to a Digital enemy");
                Assert.IsTrue(PlayerCombatEvents.TriggerBondCombo(physical, physical.transform.position));
                Assert.AreEqual(100f - 45f, physical.CurrentHealth, 1e-3f, "and to a Physical enemy");
                Assert.AreEqual(hits + 2, combat.HitCount, "reported through the player's hub");
                Assert.AreEqual(PlayerDamageSource.BondCombo, lastSource);
                Assert.AreEqual(2, bursts);
                Assert.AreEqual(2, audio.ComboPlays, "combo chime");
                Assert.IsNotNull(audio.ComboClip);
                var fx = Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None);
                Assert.IsTrue(fx.Any(f => f.name == "VFX_BondComboCyan") && fx.Any(f => f.name == "VFX_BondComboAmber"), "cyan-amber burst");

                Assert.IsTrue(digital.TryDamageAnyDomain(digital.CurrentHealth));
                Assert.IsFalse(PlayerCombatEvents.TriggerBondCombo(digital, digital.transform.position), "dead targets do nothing");
                Assert.IsFalse(PlayerCombatEvents.TriggerBondCombo(null, Vector3.zero));
                Assert.AreEqual(2, bursts);

                // Staggered boss takes x2.5 melee; others x1.
                var boss = Target(new Vector3(x, 1f, 1.6f), new Vector3(0.6f, 2.6f, 0.6f), 500f, DamageDomain.Physical);
                var grunt = Target(new Vector3(x + 0.9f, 1f, 1.6f), new Vector3(0.6f, 2.6f, 0.6f), 100f, DamageDomain.Physical);
                PlayerCombatEvents.SetMeleeBonusMultiplier(h => h == boss ? 2.5f : 1f);
                Assert.AreEqual(2.5f, PlayerCombatEvents.MeleeBonusFor(boss));
                Assert.AreEqual(1f, PlayerCombatEvents.MeleeBonusFor(grunt));
                shooter.SetWeapon(WeaponId.MeleeBlade);
                player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1f, 20f));
                yield return null;
                Assert.IsTrue(shooter.TryAttack());
                Assert.AreEqual(500f - 36f * 2.5f, boss.CurrentHealth, 1e-3f, "x2.5 on a staggered boss");
                Assert.AreEqual(100f - 36f, grunt.CurrentHealth, 1e-3f);

                PlayerCombatEvents.SetMeleeBonusMultiplier(_ => -3f);
                Assert.AreEqual(1f, PlayerCombatEvents.MeleeBonusFor(boss), "invalid multipliers count as 1");
            }
            finally { PlayerCombatEvents.BondComboTriggered -= onCombo; }
        }
    }
}
#endif
