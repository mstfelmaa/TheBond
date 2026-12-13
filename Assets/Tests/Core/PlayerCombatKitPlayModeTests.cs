#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Health extensions, dash i-frames, Rail Piercer, Bond Sync and the 10-buff catalog.</summary>
    public class PlayerCombatKitPlayModeTests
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

        private Health Target(Vector3 position, float maxHealth = 100f, DamageDomain domain = DamageDomain.Physical, float width = 1.5f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Target_" + domain;
            go.transform.position = position;
            go.transform.localScale = new Vector3(width, 2.6f, 1f);
            go.SetActive(false); // configure before Health.Awake initializes current health
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"domain\":" + (int)domain + "}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private GameObject Wall(Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Wall";
            go.transform.position = position;
            go.transform.localScale = scale;
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return go;
        }

        private static List<string> BindingPaths(object component, string field)
        {
            var action = (InputAction)component.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
            var paths = new List<string>();
            foreach (var b in action.bindings) paths.Add(b.path);
            return paths;
        }

        // ---------- Health contract extensions ----------

        [UnityTest]
        public IEnumerator Health_TryHeal_IsInvulnerable_IncreaseMaxHealth()
        {
            var h = Target(new Vector3(1100f, 1f, 0f));
            int died = 0;
            h.Died += _ => died++;
            yield return null;

            Assert.IsFalse(h.TryHeal(10f), "no heal at full health");
            Assert.IsTrue(h.TryDamage(40f, DamageDomain.Physical));
            Assert.IsFalse(h.TryHeal(0f));
            Assert.IsFalse(h.TryHeal(-5f));
            Assert.IsTrue(h.TryHeal(15f));
            Assert.AreEqual(75f, h.CurrentHealth, 1e-4f);
            Assert.IsTrue(h.TryHeal(500f));
            Assert.AreEqual(100f, h.CurrentHealth, 1e-4f, "heal clamps to MaxHealth");

            h.IsInvulnerable = true;
            Assert.IsFalse(h.TryDamage(30f, DamageDomain.Physical), "invulnerable rejects damage");
            Assert.AreEqual(100f, h.CurrentHealth);
            h.IsInvulnerable = false;
            Assert.IsTrue(h.TryDamage(30f, DamageDomain.Physical));
            Assert.IsFalse(h.TryDamage(30f, DamageDomain.Digital), "domain rule unchanged");

            h.IncreaseMaxHealth(35f);
            Assert.AreEqual(135f, h.MaxHealth, 1e-4f);
            Assert.AreEqual(105f, h.CurrentHealth, 1e-4f, "alsoHeal adds the bonus to current health");
            h.IncreaseMaxHealth(10f, alsoHeal: false);
            Assert.AreEqual(145f, h.MaxHealth, 1e-4f);
            Assert.AreEqual(105f, h.CurrentHealth, 1e-4f);
            h.IncreaseMaxHealth(-20f);
            Assert.AreEqual(145f, h.MaxHealth, 1e-4f, "non-positive bonus ignored");

            Assert.IsTrue(h.TryDamage(1000f, DamageDomain.Physical));
            Assert.IsTrue(h.IsDead);
            Assert.IsFalse(h.TryHeal(50f), "no revive");
            h.IncreaseMaxHealth(20f);
            Assert.AreEqual(0f, h.CurrentHealth, "dead stays at zero");
            Assert.AreEqual(1, died);
        }

        // ---------- Dash ----------

        [UnityTest]
        public IEnumerator Dash_GrantsIFrames_CooldownNormalized_AndShiftBinding()
        {
            var player = SpawnPlayer(new Vector3(1140f, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            var health = player.GetComponent<Health>();
            var cue = player.GetComponentInChildren<PlayerDashCue>();
            int ended = 0;
            motor.DashEnded += (a, b) => ended++;
            yield return null;

            CollectionAssert.Contains(BindingPaths(motor, "dashAction"), "<Keyboard>/space");
            CollectionAssert.Contains(BindingPaths(motor, "dashAction"), "<Keyboard>/leftShift");
            Assert.AreEqual(0f, motor.DashCooldownNormalized);

            Assert.IsTrue(motor.TryDash(Vector3.forward));
            Assert.IsTrue(motor.IsDashing);
            Assert.IsTrue(health.IsInvulnerable, "dash i-frames");
            Assert.IsTrue(motor.HasDashIFrames);
            Assert.AreEqual(1f, motor.DashCooldownNormalized, 1e-4f);
            Assert.IsFalse(health.TryDamage(20f, DamageDomain.Physical), "damage rejected during i-frames");
            Assert.AreEqual(100f, health.CurrentHealth);
            if (cue != null) Assert.IsTrue(cue.IsCueActive, "dash trail cue");

            yield return new WaitForSeconds(0.35f);
            Assert.IsFalse(motor.IsDashing);
            Assert.IsFalse(health.IsInvulnerable, "i-frames end");
            Assert.AreEqual(1, ended, "DashEnded fired once");
            float n = motor.DashCooldownNormalized;
            Assert.That(n, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.IsTrue(health.TryDamage(20f, DamageDomain.Physical));

            yield return new WaitForSeconds(motor.EffectiveDashCooldown);
            Assert.AreEqual(0f, motor.DashCooldownNormalized);
            Assert.IsTrue(motor.CanDash);

            // Invulnerability granted by another system is left alone.
            health.IsInvulnerable = true;
            Assert.IsTrue(motor.TryDash(Vector3.right));
            yield return new WaitForSeconds(0.35f);
            Assert.IsTrue(health.IsInvulnerable, "dash does not clear someone else's invulnerability");
            health.IsInvulnerable = false;
        }

        [UnityTest]
        public IEnumerator PhaseDash_ShortensCooldown_AndWakeDamagesPhysicalOnly()
        {
            var player = SpawnPlayer(new Vector3(1180f, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            var fx = player.GetComponent<PlayerUpgradeEffects>();
            var beside = Target(new Vector3(1181f, 1.1f, 1.5f), width: 0.4f);
            var digital = Target(new Vector3(1179f, 1.1f, 1.5f), domain: DamageDomain.Digital, width: 0.4f);
            yield return null;
            float baseCd = motor.EffectiveDashCooldown;

            Assert.IsTrue(motor.TryDash(Vector3.forward));
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(100f, beside.CurrentHealth, "no wake without PhaseDash");
            Assert.AreEqual(0, fx.WakeCount);

            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.PhaseDash);
            Assert.AreEqual(baseCd * 0.7f, motor.EffectiveDashCooldown, 1e-4f, "Lv 1: -30% dash cooldown");
            yield return new WaitForSeconds(baseCd);
            player.transform.position = new Vector3(1180f, 0f, 0f);
            Physics.SyncTransforms();
            yield return null;
            Assert.IsTrue(motor.TryDash(Vector3.forward));
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(1, fx.WakeCount);
            Assert.AreEqual(100f - fx.WakeDamage, beside.CurrentHealth, 1e-3f, "kinetic wake hits Physical enemies near the path");
            Assert.AreEqual(100f, digital.CurrentHealth, "wake never hurts Digital actors");
        }

        // ---------- Rail Piercer ----------

        [UnityTest]
        public IEnumerator AltFire_PiercesPhysical_PassesDigital_StopsAtWall()
        {
            const float x = 1220f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var alt = player.GetComponent<PlayerAltFire>();
            var audio = player.GetComponent<PlayerAudio>();
            var recoil = player.GetComponent<PlayerGunRecoil>();
            var a = Target(new Vector3(x, 1.1f, 4f));
            var digital = Target(new Vector3(x, 1.1f, 5.5f), domain: DamageDomain.Digital);
            var b = Target(new Vector3(x, 1.1f, 7f));
            Wall(new Vector3(x, 1.5f, 10f), new Vector3(4f, 3f, 0.5f));
            var behind = Target(new Vector3(x, 1.1f, 12f));
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 20f));
            CollectionAssert.Contains(BindingPaths(alt, "altFireAction"), "<Mouse>/rightButton");
            yield return null;

            Assert.AreEqual(0f, alt.AltFireCooldownNormalized);
            int fired = 0;
            alt.Fired += _ => fired++;
            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(1, fired);
            Assert.AreEqual(100f - 45f, a.CurrentHealth, 1e-3f, "first Physical enemy");
            Assert.AreEqual(100f - 45f, b.CurrentHealth, 1e-3f, "pierced second Physical enemy");
            Assert.AreEqual(100f, digital.CurrentHealth, "passes through Digital");
            Assert.AreEqual(100f, behind.CurrentHealth, "wall stops the rail");
            Assert.AreEqual(2, alt.LastShot.TargetsHit);
            Assert.Less(alt.LastShot.End.z, 10f);
            Assert.AreEqual(1f, alt.AltFireCooldownNormalized, 1e-4f);
            Assert.IsFalse(alt.TryFire(), "on cooldown");
            Assert.Greater(recoil.CurrentKick, 0.1f, "heavy recoil");
            Assert.AreEqual(1, audio.RailPlays);
            Assert.IsNotNull(GameObject.Find("VFX_RailBeam"), "rail beam VFX");
            Assert.IsNotNull(GameObject.Find("VFX_RailCore"));

            yield return new WaitForSeconds(alt.Cooldown * 0.5f);
            Assert.That(alt.AltFireCooldownNormalized, Is.InRange(0.3f, 0.7f));
            yield return new WaitForSeconds(alt.Cooldown * 0.6f);
            Assert.AreEqual(0f, alt.AltFireCooldownNormalized);
            // 3.5 s without firing triggers the idle reload; refill so this checks the cooldown only.
            player.GetComponent<PlayerEnergyAmmo>().Refill();
            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(100f - 90f, a.CurrentHealth, 1e-3f, "second rail: 45 + 45");
            Assert.AreEqual(100f - 90f, b.CurrentHealth, 1e-3f);
        }

        // ---------- Bond Sync ----------

        [UnityTest]
        public IEnumerator BondSync_ChargesFromCombat_TriggersOverdrive_AndBondTiers()
        {
            const float x = 1260f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var sync = player.GetComponent<PlayerBondSync>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            var stats = player.GetComponent<PlayerStats>();
            var health = player.GetComponent<Health>();
            var shooter = player.GetComponent<PlayerShooter>();
            var target = Target(new Vector3(x, 1.1f, 6f), maxHealth: 30f);
            CollectionAssert.Contains(BindingPaths(sync, "syncAction"), "<Keyboard>/q");
            var fired = new List<BondSyncTier>();
            sync.SyncTriggered += t => fired.Add(t);
            yield return null;

            Assert.AreEqual(0f, sync.BondSyncCharge01);
            Assert.IsFalse(sync.TryTriggerSync(), "not ready at 0 charge");

            Assert.IsTrue(combat.Deal(target, 10f, DamageDomain.Physical, target.transform.position, PlayerDamageSource.Bolt));
            float afterHit = sync.BondSyncCharge01;
            Assert.Greater(afterHit, 0f, "hits charge Bond Sync");
            Assert.IsTrue(combat.Deal(target, 50f, DamageDomain.Physical, target.transform.position, PlayerDamageSource.Bolt));
            Assert.Greater(sync.BondSyncCharge01 - afterHit, afterHit, "a kill charges more than a hit");

            // Real bolt hits also report through the hub.
            var t2 = Target(new Vector3(x + 3f, 1.1f, 6f));
            player.GetComponent<PlayerAim>().SetAimPoint(t2.transform.position);
            float before = sync.BondSyncCharge01;
            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(100f - 18f, t2.CurrentHealth, 1e-3f);
            Assert.Greater(sync.BondSyncCharge01, before, "bolt hit charged Bond Sync");

            // High Bond: overdrive + healing pulse.
            sync.ApplyBondTier(80);
            Assert.AreEqual(BondSyncTier.High, sync.Tier);
            sync.AddCharge(1f);
            Assert.AreEqual(1f, sync.BondSyncCharge01);
            Assert.IsTrue(sync.IsSyncReady);
            Assert.IsTrue(health.TryDamage(50f, DamageDomain.Physical));
            Assert.IsTrue(sync.TryTriggerSync());
            CollectionAssert.AreEqual(new[] { BondSyncTier.High }, fired);
            Assert.AreEqual(0f, sync.BondSyncCharge01, "charge spent");
            Assert.AreEqual(80f, health.CurrentHealth, 1e-3f, "High Bond healing pulse (+30)");
            Assert.IsTrue(stats.HasStatus(PlayerStatusPresets.SyncOverdrive.Id));
            Assert.IsTrue(sync.IsOverdriveActive);
            Assert.AreEqual(1.3f, stats.DamageMultiplier, 1e-4f);
            Assert.IsNotNull(GameObject.Find("VFX_BondSyncPulse"));

            // Low Bond: Cold Protocol, no heal.
            stats.RemoveStatus(PlayerStatusPresets.SyncOverdrive.Id);
            sync.ApplyBondTier(10);
            Assert.AreEqual(BondSyncTier.Low, sync.Tier);
            sync.AddCharge(1f);
            Assert.IsTrue(health.TryDamage(20f, DamageDomain.Physical));
            Assert.IsTrue(sync.TryTriggerSync());
            Assert.AreEqual(BondSyncTier.Low, fired[1]);
            Assert.AreEqual(60f, health.CurrentHealth, 1e-3f, "no heal at Low Bond");
            Assert.IsTrue(stats.HasStatus(PlayerStatusPresets.ColdProtocol.Id));
            Assert.AreEqual(18f * 1.6f, shooter.EffectiveDamage, 1e-3f, "Cold Protocol boosts solo damage");

            sync.ApplyBondTier(50);
            Assert.AreEqual(BondSyncTier.Mid, sync.Tier);
            Assert.AreEqual(PlayerStatusPresets.SyncOverdrive.Id, sync.OverdriveStatus.Id);
        }

        // ---------- Catalog upgrades ----------

        [Test]
        public void Catalog_HasFifteenExactIds()
        {
            var ids = new List<string>();
            foreach (var e in PlayerStatusPresets.Catalog) ids.Add(e.Id);
            CollectionAssert.AreEqual(new[]
            {
                "RicochetRounds", "PiercingRail", "OverclockedCadence", "VolatileImpact",
                "PhaseDash", "KineticPlating", "AdrenalineLoop",
                "TwinBeam", "ResonanceCapacitor", "TetherSiphon",
                "FrostRounds", "VampiricEdge", "OverloadShield", "SoulMagnet", "HeavyCaliber",
            }, ids);
            foreach (string id in ids) Assert.IsTrue(PlayerStatusPresets.TryGet(id, out var e) && e.Id == id && !e.IsDebuff);
            Assert.IsFalse(PlayerStatusPresets.TryGet("nope", out _));
            Assert.AreEqual(1.25f, PlayerStatusPresets.OverclockedCadence.FireRate, 1e-4f, "Lv 1 +25%");
            Assert.AreEqual(30f, PlayerStatusPresets.KineticPlating.MaxHealthBonus, 1e-4f, "Lv 1 +30");

            PlayerUpgradeRun.Add(PlayerStatusPresets.TwinBeam);
            Assert.IsTrue(PlayerUpgradeRun.Contains(PlayerUpgradeRun.TwinBeam), "partner IDs are queryable");
        }

        [UnityTest]
        public IEnumerator RicochetRounds_BounceOffWall_WithSparks()
        {
            const float x = 1300f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            var audio = player.GetComponent<PlayerAudio>();
            Wall(new Vector3(x, 1.5f, 5f), new Vector3(6f, 3f, 0.5f));
            var behind = Target(new Vector3(x, 1.1f, -4f), width: 3f);
            int ricochets = 0;
            combat.Ricocheted += _ => ricochets++;
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 12f));
            yield return null;

            Assert.AreEqual(0, shooter.BoltBounces);
            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual(0, ricochets, "plain bolts stop on walls");
            Assert.AreEqual(100f, behind.CurrentHealth);

            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.RicochetRounds);
            Assert.AreEqual(1, shooter.BoltBounces);
            var bolt = shooter.TryFire();
            Assert.IsNotNull(bolt);
            yield return new WaitForSeconds(0.25f);
            Assert.AreEqual(1, ricochets, "bounced once");
            Assert.IsNotNull(GameObject.Find("VFX_PlayerSparks"), "ricochet sparks");
            Assert.AreEqual(1, audio.RicochetPlays);
            if (bolt != null) Assert.AreEqual(0, bolt.BouncesLeft);
            yield return new WaitForSeconds(0.6f);
            // ~4.6 m out + ~4.6 m back + ~3.6 m to the target: just past the pistol's 10 m full-damage range.
            Assert.That(100f - behind.CurrentHealth, Is.InRange(18f * 0.85f, 18f - 0.01f),
                "bounced bolt hits the target behind the player (falloff counts the whole ricochet path)");
            Assert.AreEqual(1, ricochets, "only one bounce");
        }

        [UnityTest]
        public IEnumerator PiercingRail_PrimaryBoltPiercesOneExtraEnemy()
        {
            const float x = 1340f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var first = Target(new Vector3(x, 1.1f, 4f));
            var second = Target(new Vector3(x, 1.1f, 7f));
            var third = Target(new Vector3(x, 1.1f, 10f));
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 14f));
            yield return null;

            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(100f - 18f, first.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f, second.CurrentHealth, "plain bolt stops at the first enemy");

            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.PiercingRail);
            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(100f - 36f, first.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f - 18f, second.CurrentHealth, 1e-3f, "pierced +1");
            Assert.AreEqual(100f, third.CurrentHealth, "only +1");
        }

        [UnityTest]
        public IEnumerator VolatileImpact_PhysicalKillBlastsNeighbours_WithoutChaining()
        {
            const float x = 1380f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var fx = player.GetComponent<PlayerUpgradeEffects>();
            var shooter = player.GetComponent<PlayerShooter>();
            var victim = Target(new Vector3(x, 1.1f, 6f), maxHealth: 15f);
            var neighbour = Target(new Vector3(x + 2f, 1.1f, 6f), maxHealth: 20f);
            var farther = Target(new Vector3(x + 4.2f, 1.1f, 6f));
            var digital = Target(new Vector3(x - 2f, 1.1f, 6f), domain: DamageDomain.Digital);
            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.VolatileImpact);
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 6f));
            bool ringSeen = false;
            fx.BlastTriggered += (p, n) => ringSeen = GameObject.Find("VFX_VolatileBlast") != null;
            yield return null;

            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(victim.IsDead);
            Assert.AreEqual(1, fx.BlastCount, "kill set off one blast");
            Assert.IsTrue(neighbour.IsDead, "blast damages nearby Physical enemy");
            Assert.AreEqual(100f, farther.CurrentHealth, "a blast kill does not chain");
            Assert.AreEqual(100f, digital.CurrentHealth, "blast ignores Digital actors");
            Assert.IsTrue(ringSeen, "blast ring VFX spawned");
        }

        [UnityTest]
        public IEnumerator KineticPlating_RaisesMaxHealth_Heals_AndCarriesToNextSector()
        {
            var player = SpawnPlayer(new Vector3(1420f, 0f, 0f));
            var health = player.GetComponent<Health>();
            var stats = player.GetComponent<PlayerStats>();
            yield return null;
            Assert.IsTrue(health.TryDamage(50f, DamageDomain.Physical));

            stats.AddStatus(PlayerStatusPresets.KineticPlating, runUpgrade: true);
            Assert.AreEqual(130f, health.MaxHealth, 1e-4f, "Lv 1: +30");
            Assert.AreEqual(80f, health.CurrentHealth, 1e-4f, "instant heal of the bonus");
            stats.AddStatus(PlayerStatusPresets.KineticPlating);
            Assert.AreEqual(130f, health.MaxHealth, 1e-4f, "a non-run refresh does not stack");
            stats.AddStatus(PlayerStatusPresets.KineticPlating, runUpgrade: true);
            Assert.AreEqual(2, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.KineticPlating));
            Assert.AreEqual(165f, health.MaxHealth, 1e-4f, "Lv 2: +65 total");
            Assert.AreEqual(115f, health.CurrentHealth, 1e-4f, "level-up heals the delta (+35)");

            var next = SpawnPlayer(new Vector3(1460f, 0f, 0f));
            yield return null;
            var nh = next.GetComponent<Health>();
            Assert.AreEqual(165f, nh.MaxHealth, 1e-4f, "next sector's player keeps the plating at its level");
            Assert.AreEqual(165f, nh.CurrentHealth, 1e-4f);
        }

        [UnityTest]
        public IEnumerator AdrenalineLoop_KillGrantsMoveSurge()
        {
            const float x = 1500f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var stats = player.GetComponent<PlayerStats>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            var a = Target(new Vector3(x, 1.1f, 6f), maxHealth: 10f);
            var b = Target(new Vector3(x + 3f, 1.1f, 6f), maxHealth: 10f);
            yield return null;

            combat.Deal(a, 50f, DamageDomain.Physical, a.transform.position, PlayerDamageSource.Bolt);
            Assert.IsFalse(stats.HasStatus(PlayerStatusPresets.AdrenalineSurge.Id), "no surge without the upgrade");

            stats.AddStatus(PlayerStatusPresets.AdrenalineLoop);
            combat.Deal(b, 50f, DamageDomain.Physical, b.transform.position, PlayerDamageSource.Bolt);
            Assert.IsTrue(stats.HasStatus(PlayerStatusPresets.AdrenalineSurge.Id));
            Assert.AreEqual(1.35f, stats.MoveSpeedMultiplier, 1e-4f);
            yield return new WaitForSeconds(PlayerStatusPresets.AdrenalineSurge.Duration + 0.1f);
            Assert.IsFalse(stats.HasStatus(PlayerStatusPresets.AdrenalineSurge.Id), "surge is brief");
            Assert.AreEqual(1f, stats.MoveSpeedMultiplier, 1e-4f);
        }

        [UnityTest]
        public IEnumerator OverclockedCadence_RaisesFireRate()
        {
            var player = SpawnPlayer(new Vector3(1540f, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            yield return null;
            player.GetComponent<PlayerStats>().AddStatus(PlayerStatusPresets.OverclockedCadence);
            Assert.AreEqual(shooter.FireInterval / 1.25f, shooter.EffectiveFireInterval, 1e-4f, "Lv 1: +25% fire rate");
        }

        // ---------- Audio ----------

        [UnityTest]
        public IEnumerator Audio_LayeredClips_ForRailSyncAndRicochet()
        {
            var player = SpawnPlayer(new Vector3(1580f, 0f, 0f));
            var audio = player.GetComponent<PlayerAudio>();
            yield return null;
            foreach (var clip in new[] { audio.ShotClip, audio.DashClip, audio.HitClip, audio.RailClip, audio.SyncClip, audio.RicochetClip })
            {
                Assert.IsNotNull(clip);
                Assert.Greater(clip.samples, 0);
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = 0f;
                foreach (float s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
                Assert.That(peak, Is.InRange(0.5f, 1f), clip.name + " is normalized and not clipping");
                Assert.IsFalse(float.IsNaN(data[data.Length / 2]));
            }
            Assert.That(audio.ShotClip.length, Is.InRange(0.2f, 0.5f), "pistol has a short room tail");
            Assert.Greater(audio.RailClip.length, audio.ShotClip.length, "rail boom is longer than the pistol");

            player.GetComponent<PlayerBondSync>().AddCharge(1f);
            Assert.IsTrue(player.GetComponent<PlayerBondSync>().TryTriggerSync());
            Assert.AreEqual(1, audio.SyncPlays);
        }
    }
}
#endif
