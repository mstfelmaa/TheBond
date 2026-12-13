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
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Test-only stand-in for a COMBAT enemy that must never be pushed.</summary>
    public class KnockbackImmuneDummy : MonoBehaviour { public bool IsKnockbackImmune => true; }
    /// <summary>Same property, but false: the enemy is pushed as usual.</summary>
    public class KnockbackMovableDummy : MonoBehaviour { public bool IsKnockbackImmune => false; }

    /// <summary>Mouse-wheel weapon cycling, upgrade levels 1/2/3, the five build upgrades and knockback immunity.</summary>
    public class PlayerScrollTiersBuildsPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private readonly List<GameObject> spawned = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            Time.timeScale = 1f;
            PlayerUpgradeRun.Reset();
            RunEconomy.ResetMetaForTests();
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

        private Health Target(Vector3 position, float maxHealth = 100f, DamageDomain domain = DamageDomain.Physical)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Target_" + domain;
            go.transform.position = position;
            go.transform.localScale = new Vector3(0.6f, 2.6f, 0.6f);
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(CultureInfo.InvariantCulture) + ",\"domain\":" + (int)domain + "}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        // A disabled agent keeps its speed property without needing a baked NavMesh.
        private static NavMeshAgent Agent(Health h, float speed)
        {
            var a = h.gameObject.AddComponent<NavMeshAgent>();
            a.enabled = false;
            a.speed = speed;
            return a;
        }

        private static void SetPrivate(object obj, string field, object value) =>
            obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(obj, value);

        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        // ---------- 1. mouse-wheel weapon switching ----------

        [UnityTest]
        public IEnumerator Scroll_CyclesUnlockedWeapons_Wraps_SkipsLocked_Debounces_IgnoresPauseAndDeath()
        {
            var player = SpawnPlayer(new Vector3(4000f, 0f, 0f));
            var loadout = player.GetComponent<PlayerWeaponLoadout>();
            var shooter = player.GetComponent<PlayerShooter>();
            yield return Frames(2);
            Assert.AreEqual(WeaponId.Handgun, loadout.CurrentWeapon);
            Assert.AreEqual(0.12f, loadout.ScrollDebounce, 1e-5f);
            Assert.IsFalse(loadout.TryCycleWeapon(1), "only the Handgun is unlocked: nothing to cycle to");

            RunEconomy.AddCpu(RunEconomy.ShotgunCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun)); // Blade stays locked
            Assert.IsTrue(loadout.TryCycleWeapon(1));
            Assert.AreEqual(WeaponId.Shotgun, loadout.CurrentWeapon);
            Assert.AreEqual(WeaponId.Shotgun, shooter.CurrentWeapon);
            Assert.AreEqual(WeaponId.Shotgun, RunEconomy.EquippedWeapon);
            Assert.IsFalse(loadout.TryCycleWeapon(1), "debounced: one notch never moves two weapons");
            Assert.AreEqual(WeaponId.Shotgun, loadout.CurrentWeapon);
            yield return new WaitForSecondsRealtime(0.14f);
            Assert.IsTrue(loadout.TryCycleWeapon(1));
            Assert.AreEqual(WeaponId.Handgun, loadout.CurrentWeapon, "wraps past the locked Blade back to the Handgun");

            RunEconomy.AddCpu(RunEconomy.MeleeBladeCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
            loadout.ResetScrollDebounce();
            Assert.IsTrue(loadout.TryCycleWeapon(-1));
            Assert.AreEqual(WeaponId.MeleeBlade, loadout.CurrentWeapon, "scroll down wraps backward");
            loadout.ResetScrollDebounce();
            Assert.IsTrue(loadout.TryCycleWeapon(-3), "only the sign of the step counts");
            Assert.AreEqual(WeaponId.Shotgun, loadout.CurrentWeapon);
            Assert.IsFalse(loadout.TryCycleWeapon(0));

            // Paused: ignored.
            loadout.ResetScrollDebounce();
            Time.timeScale = 0f;
            Assert.IsFalse(loadout.TryCycleWeapon(1), "no switching while paused");
            Assert.AreEqual(WeaponId.Shotgun, loadout.CurrentWeapon);
            Time.timeScale = 1f;

            // Keys 1/2/3 still work.
            Assert.IsTrue(loadout.TrySelect(WeaponId.Handgun));
            Assert.AreEqual(WeaponId.Handgun, loadout.CurrentWeapon);

            // The wheel is bound as an Input System value action on <Mouse>/scroll/y and enabled with the loadout.
            var scroll = (InputAction)typeof(PlayerWeaponLoadout).GetField("scrollAction", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(loadout);
            Assert.AreEqual(InputActionType.Value, scroll.type);
            Assert.AreEqual("<Mouse>/scroll/y", scroll.bindings[0].path);
            Assert.IsTrue(scroll.enabled);

            // Dead: ignored.
            var health = player.GetComponent<Health>();
            var lastStand = player.GetComponent<PlayerLastStand>();
            if (lastStand != null) lastStand.enabled = false;
            Assert.IsTrue(health.TryDamage(10000f, DamageDomain.Physical));
            Assert.IsTrue(health.IsDead);
            loadout.ResetScrollDebounce();
            Assert.IsFalse(loadout.TryCycleWeapon(1), "no switching when dead");
        }

        // ---------- 2. upgrade levels ----------

        [Test]
        public void UpgradeRun_Levels_StackTo3_Cap_SetLevel_Reset()
        {
            Assert.AreEqual(3, PlayerUpgradeRun.MaxLevel);
            int changes = 0;
            System.Action onChange = () => changes++;
            PlayerUpgradeRun.Changed += onChange;
            try
            {
                Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
                PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
                Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
                PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
                Assert.AreEqual(2, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
                Assert.IsFalse(PlayerUpgradeRun.IsMaxed(PlayerUpgradeRun.RicochetRounds));
                PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
                Assert.AreEqual(3, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds));
                Assert.IsTrue(PlayerUpgradeRun.IsMaxed(PlayerUpgradeRun.RicochetRounds));
                PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
                Assert.AreEqual(3, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds), "capped at MaxLevel");
                Assert.AreEqual(1, PlayerUpgradeRun.Count, "levels do not duplicate the entry");
                Assert.AreEqual(4, changes, "every Add raises Changed");

                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.FrostRounds, 2);
                Assert.IsTrue(PlayerUpgradeRun.Contains(PlayerUpgradeRun.FrostRounds));
                Assert.AreEqual(2, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds));
                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.FrostRounds, 9);
                Assert.AreEqual(3, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds), "SetLevel clamps to MaxLevel");
                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.FrostRounds, 0);
                Assert.IsFalse(PlayerUpgradeRun.Contains(PlayerUpgradeRun.FrostRounds), "level 0 removes");
                Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds));
                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.FrostRounds, -4);
                Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.FrostRounds));

                PlayerUpgradeRun.Remove(PlayerUpgradeRun.RicochetRounds);
                PlayerUpgradeRun.Add(PlayerStatusPresets.RicochetRounds);
                Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds), "re-adding after Remove restarts at Lv 1");

                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.HeavyCaliber, 3);
                PlayerUpgradeRun.Reset();
                Assert.AreEqual(0, PlayerUpgradeRun.Count);
                Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.RicochetRounds), "Reset clears levels");
                Assert.AreEqual(0, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.HeavyCaliber));
                PlayerUpgradeRun.Add(PlayerStatusPresets.HeavyCaliber);
                Assert.AreEqual(1, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.HeavyCaliber), "fresh run starts at Lv 1");
            }
            finally { PlayerUpgradeRun.Changed -= onChange; }
        }

        [UnityTest]
        public IEnumerator UpgradeLevels_ScaleTheTenCatalogUpgrades()
        {
            var player = SpawnPlayer(new Vector3(4060f, 0f, 0f));
            var stats = player.GetComponent<PlayerStats>();
            var shooter = player.GetComponent<PlayerShooter>();
            var motor = player.GetComponent<PlayerMotor>();
            var fx = player.GetComponent<PlayerUpgradeEffects>();
            var health = player.GetComponent<Health>();
            var sync = player.GetComponent<PlayerBondSync>();
            yield return null;
            float baseCd = motor.EffectiveDashCooldown;
            float baseBlastR = fx.BlastRadius, baseBlastD = fx.BlastDamage, baseWake = fx.WakeDamage;
            float baseHp = health.MaxHealth;

            int[] bounces = { 1, 2, 3 };
            float[] rate = { 1.25f, 1.45f, 1.65f };
            float[] volatileScale = { 1f, 1.4f, 1.85f };
            float[] dash = { 0.7f, 0.55f, 0.45f };
            float[] wake = { 1f, 1.45f, 1.9f };
            float[] plating = { 30f, 65f, 105f };
            float[] surge = { 2f, 3f, 4f };
            float[] siphon = { 8f, 13f, 19f };
            string[] ids =
            {
                PlayerUpgradeRun.RicochetRounds, PiercingRailId, PlayerUpgradeRun.OverclockedCadence, PlayerUpgradeRun.VolatileImpact,
                PlayerUpgradeRun.PhaseDash, PlayerUpgradeRun.KineticPlating, PlayerUpgradeRun.AdrenalineLoop,
                PlayerUpgradeRun.TwinBeam, PlayerUpgradeRun.ResonanceCapacitor, PlayerUpgradeRun.TetherSiphon,
            };

            Assert.AreEqual(0f, PlayerUpgradeLevels.GetTetherSiphonHeal(), "no siphon without the upgrade");
            Assert.AreEqual(1f, PlayerUpgradeLevels.GetTwinBeamMultiplier());
            float lastSurgeSpeed = 1f;
            for (int lv = 1; lv <= 3; lv++)
            {
                // Level up every catalog upgrade the way a buff terminal does (PlayerStats.AddStatus as run upgrade).
                foreach (string id in ids)
                {
                    Assert.IsTrue(PlayerStatusPresets.TryGet(id, out StatusEffect e));
                    stats.AddStatus(e, runUpgrade: true);
                    Assert.AreEqual(lv, PlayerUpgradeRun.GetLevel(id), id);
                    Assert.AreEqual(lv, stats.LevelOf(id), id);
                }
                int i = lv - 1;
                Assert.AreEqual(bounces[i], shooter.BoltBounces, "Ricochet bounces");
                Assert.AreEqual(bounces[i], shooter.BoltPierce, "Piercing extra targets");
                Assert.AreEqual(rate[i], stats.FireRateMultiplier, 1e-4f, "Overclocked Cadence");
                Assert.AreEqual(baseBlastR * volatileScale[i], fx.BlastRadius, 1e-4f, "Volatile radius");
                Assert.AreEqual(baseBlastD * volatileScale[i], fx.BlastDamage, 1e-4f, "Volatile damage");
                Assert.AreEqual(baseCd * dash[i], motor.EffectiveDashCooldown, 1e-4f, "Phase Dash cooldown");
                Assert.AreEqual(baseWake * wake[i], fx.WakeDamage, 1e-4f, "Phase Dash wake");
                Assert.AreEqual(baseHp + plating[i], health.MaxHealth, 1e-4f, "Kinetic Plating");
                Assert.AreEqual(health.MaxHealth, health.CurrentHealth, 1e-4f, "the plating delta heals");
                StatusEffect s = PlayerStatusPresets.AdrenalineSurgeAt(lv);
                Assert.AreEqual(surge[i], s.Duration, 1e-4f, "Adrenaline surge length");
                Assert.Greater(s.MoveSpeed, lastSurgeSpeed, "stronger surge each level");
                lastSurgeSpeed = s.MoveSpeed;
                Assert.AreEqual(siphon[i], PlayerUpgradeLevels.GetTetherSiphonHeal(), 1e-4f, "Tether Siphon heal");
                Assert.AreEqual(PlayerUpgradeLevels.TwinBeamMultiplier(lv), PlayerUpgradeLevels.GetTwinBeamMultiplier(), 1e-5f);
                Assert.AreEqual(PlayerUpgradeLevels.ResonanceRadiusMultiplier(lv), PlayerUpgradeLevels.GetResonanceRadiusMultiplier(), 1e-5f);
                Assert.AreEqual(PlayerUpgradeLevels.ResonanceSyncRateMultiplier(lv), sync.ChargeRateMultiplier, 1e-5f);
            }
            Assert.AreEqual(1.7f, PlayerUpgradeLevels.GetTwinBeamMultiplier(), 1e-5f);
            Assert.Greater(PlayerUpgradeLevels.GetResonanceRadiusMultiplier(), 1.3f, "wider Q at Lv 3");
            Assert.AreEqual(1.5f, sync.ChargeRateMultiplier, 1e-5f, "faster Bond Sync at Lv 3");

            // A 4th pick stays at Lv 3.
            stats.AddStatus(PlayerStatusPresets.KineticPlating, runUpgrade: true);
            Assert.AreEqual(3, PlayerUpgradeRun.GetLevel(PlayerUpgradeRun.KineticPlating));
            Assert.AreEqual(baseHp + 105f, health.MaxHealth, 1e-4f);

            // The kill surge uses the level's duration.
            var combat = player.GetComponent<PlayerCombatEvents>();
            var victim = Target(new Vector3(4064f, 1.3f, 4f), 5f);
            Assert.IsTrue(combat.Deal(victim, 50f, DamageDomain.Physical, victim.transform.position, PlayerDamageSource.Bolt));
            Assert.IsTrue(stats.HasStatus("adrenaline_surge"));
            bool found = false;
            foreach (ActiveStatus a in stats.ActiveStatuses)
                if (a.Id == "adrenaline_surge") { found = true; Assert.AreEqual(4f, a.Remaining, 0.05f, "Lv 3 surge: 4 s"); }
            Assert.IsTrue(found);
        }

        private const string PiercingRailId = PlayerUpgradeRun.PiercingRail;

        // ---------- 2b. the five build upgrades ----------

        [UnityTest]
        public IEnumerator FrostRounds_ChillsNavAgent_RestoresSpeed_Lv3BonusDamage()
        {
            var player = SpawnPlayer(new Vector3(4120f, 0f, 0f));
            var combat = player.GetComponent<PlayerCombatEvents>();
            var fx = player.GetComponent<PlayerUpgradeEffects>();
            var enemy = Target(new Vector3(4120f, 1.3f, 5f), 1000f);
            NavMeshAgent agent = Agent(enemy, 4f);
            yield return null;

            Assert.IsTrue(combat.Deal(enemy, 10f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Bolt));
            Assert.IsFalse(fx.IsChilled(enemy), "no chill without the upgrade");
            Assert.AreEqual(4f, agent.speed, 1e-4f);

            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.FrostRounds, 1);
            yield return null;
            Assert.AreEqual(1, player.GetComponent<PlayerStats>().LevelOf(PlayerUpgradeRun.FrostRounds));
            float hp = enemy.CurrentHealth;
            Assert.IsTrue(combat.Deal(enemy, 10f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Bolt));
            Assert.AreEqual(10f, hp - enemy.CurrentHealth, 1e-4f, "no bonus below Lv 3");
            Assert.IsTrue(fx.IsChilled(enemy));
            Assert.AreEqual(4f * 0.8f, agent.speed, 1e-4f, "Lv 1: -20% speed");
            Assert.IsNotNull(GameObject.Find("VFX_FrostChill"));

            // Area damage does not chill; Lv 1 lasts 2 s and restores the speed.
            yield return new WaitForSeconds(2.1f);
            Assert.IsFalse(fx.IsChilled(enemy));
            Assert.AreEqual(4f, agent.speed, 1e-4f, "speed restored when the chill ends");
            Assert.IsTrue(combat.Deal(enemy, 1f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Blast));
            Assert.IsFalse(fx.IsChilled(enemy), "blasts do not chill");

            // Lv 3: -45% for 3 s, melee chills too, +10% vs chilled targets.
            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.FrostRounds, 3);
            yield return null;
            hp = enemy.CurrentHealth;
            Assert.IsTrue(combat.Deal(enemy, 10f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Melee));
            Assert.AreEqual(10f, hp - enemy.CurrentHealth, 1e-4f, "the chilling hit itself gets no bonus");
            Assert.AreEqual(4f * 0.55f, agent.speed, 1e-4f, "Lv 3: -45% speed");
            hp = enemy.CurrentHealth;
            Assert.IsTrue(combat.Deal(enemy, 10f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Bolt));
            Assert.AreEqual(11f, hp - enemy.CurrentHealth, 1e-4f, "+10% vs a chilled target");

            // Enemy AI changes its own speed mid-chill: the slow follows the new base, and the new base comes back.
            agent.speed = 6f;
            yield return null;
            Assert.AreEqual(6f * 0.55f, agent.speed, 1e-4f);
            yield return new WaitForSeconds(3.1f);
            Assert.AreEqual(6f, agent.speed, 1e-4f, "restores the AI's latest speed");

            // Chill then the player goes away: speeds are put back.
            Assert.IsTrue(combat.Deal(enemy, 1f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Rail));
            Assert.AreEqual(6f * 0.55f, agent.speed, 1e-4f, "rail shots chill");
            Object.Destroy(player);
            yield return null;
            Assert.AreEqual(6f, agent.speed, 1e-4f, "no permanent slow if the player is removed mid-chill");
        }

        [UnityTest]
        public IEnumerator VampiricEdge_HealsOnMeleeAndKills_WithCooldown()
        {
            var player = SpawnPlayer(new Vector3(4180f, 0f, 0f));
            var combat = player.GetComponent<PlayerCombatEvents>();
            var health = player.GetComponent<Health>();
            var enemy = Target(new Vector3(4180f, 1.3f, 2f), 1000f);
            yield return null;
            Assert.IsTrue(health.TryDamage(60f, DamageDomain.Physical));
            float hp = health.CurrentHealth;

            Assert.IsTrue(combat.Deal(enemy, 5f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Melee));
            Assert.AreEqual(hp, health.CurrentHealth, 1e-4f, "no heal without the upgrade");

            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.VampiricEdge, 1);
            yield return null;
            Assert.IsTrue(combat.Deal(enemy, 5f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Melee));
            Assert.AreEqual(hp + 3f, health.CurrentHealth, 1e-4f, "Lv 1: +3 per melee hit");
            Assert.IsTrue(combat.Deal(enemy, 5f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Melee));
            Assert.AreEqual(hp + 3f, health.CurrentHealth, 1e-4f, "0.5 s heal cooldown: AoE cannot instant-heal");
            Assert.IsTrue(combat.Deal(enemy, 5f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Bolt));
            Assert.AreEqual(hp + 3f, health.CurrentHealth, 1e-4f, "ranged hits do not heal");
            var weak = Target(new Vector3(4182f, 1.3f, 2f), 5f);
            Assert.IsTrue(combat.Deal(weak, 50f, DamageDomain.Physical, weak.transform.position, PlayerDamageSource.Bolt));
            Assert.AreEqual(hp + 7f, health.CurrentHealth, 1e-4f, "Lv 1: +4 per weapon kill");

            yield return new WaitForSeconds(0.55f);
            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.VampiricEdge, 3);
            yield return null;
            hp = health.CurrentHealth;
            Assert.IsTrue(combat.Deal(enemy, 5f, DamageDomain.Physical, enemy.transform.position, PlayerDamageSource.Melee));
            Assert.AreEqual(hp + 8f, health.CurrentHealth, 1e-4f, "Lv 3: +8 per melee hit");
            var weak2 = Target(new Vector3(4184f, 1.3f, 2f), 5f);
            Assert.IsTrue(combat.Deal(weak2, 50f, DamageDomain.Physical, weak2.transform.position, PlayerDamageSource.Melee));
            Assert.AreEqual(hp + 8f + 11f, health.CurrentHealth, 1e-4f, "Lv 3: +11 per kill (kill heal has its own cooldown)");
            var weak3 = Target(new Vector3(4186f, 1.3f, 2f), 5f);
            Assert.IsTrue(combat.Deal(weak3, 50f, DamageDomain.Physical, weak3.transform.position, PlayerDamageSource.Blast));
            Assert.AreEqual(hp + 19f, health.CurrentHealth, 1e-4f, "non-weapon kills do not heal");
        }

        [UnityTest]
        public IEnumerator OverloadShield_AbsorbsBeforeHp_GatesLethalHit_RechargesAfter5s()
        {
            var player = SpawnPlayer(new Vector3(4240f, 0f, 0f));
            var fx = player.GetComponent<PlayerUpgradeEffects>();
            var health = player.GetComponent<Health>();
            var lastStand = player.GetComponent<PlayerLastStand>();
            yield return null;
            Assert.AreEqual(0f, fx.MaxShield);

            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.OverloadShield, 1);
            yield return Frames(2);
            Assert.AreEqual(20f, fx.MaxShield, 1e-4f);
            Assert.AreEqual(20f, fx.CurrentShield, 1e-4f, "starts full");

            Assert.IsTrue(health.TryDamage(15f, DamageDomain.Physical));
            yield return null;
            Assert.AreEqual(health.MaxHealth, health.CurrentHealth, 1e-4f, "the shield takes the hit");
            Assert.AreEqual(5f, fx.CurrentShield, 1e-4f);
            Assert.IsTrue(health.TryDamage(15f, DamageDomain.Physical));
            yield return null;
            Assert.AreEqual(health.MaxHealth - 10f, health.CurrentHealth, 1e-4f, "the remaining 5 absorbed, 10 reach HP");
            Assert.AreEqual(0f, fx.CurrentShield, 1e-4f);
            Assert.AreEqual(1, fx.ShieldBreaks);

            yield return new WaitForSeconds(3f);
            Assert.AreEqual(0f, fx.CurrentShield, 1e-4f, "no recharge while still in combat (< 5 s)");
            yield return new WaitForSeconds(3.4f);
            Assert.AreEqual(20f, fx.CurrentShield, 0.5f, "recharged after 5 s without damage");

            // Lv 2 / 3 capacity; a level-up tops the shield up by the new capacity.
            PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.OverloadShield, 3);
            yield return null;
            Assert.AreEqual(50f, fx.MaxShield, 1e-4f);
            Assert.AreEqual(50f, fx.CurrentShield, 0.5f);
            Assert.AreEqual(35f, PlayerUpgradeLevels.OverloadShieldMax(2), 1e-4f);

            // A lethal hit breaks the shield instead of killing, and Last Stand is not spent.
            Assert.IsTrue(health.TryDamage(10000f, DamageDomain.Physical));
            Assert.IsFalse(health.IsDead, "shield gate");
            Assert.AreEqual(0f, fx.CurrentShield, 1e-4f);
            Assert.That(health.CurrentHealth, Is.InRange(1f, 50f));
            if (lastStand != null) Assert.IsTrue(lastStand.LastStandAvailable, "the shield goes first; Last Stand stays ready");
            yield return null;
            Assert.IsFalse(health.IsDead);
        }

        [UnityTest]
        public IEnumerator SoulMagnet_And_HeavyCaliber_Scale()
        {
            var player = SpawnPlayer(new Vector3(4300f, 0f, 0f));
            var fx = player.GetComponent<PlayerUpgradeEffects>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var shooter = player.GetComponent<PlayerShooter>();
            var alt = player.GetComponent<PlayerAltFire>();
            yield return null;
            float regen = ammo.CurrentRegenRate;
            float dmg = shooter.EffectiveDamage, pellet = shooter.EffectivePelletDamage, blade = shooter.EffectiveBladeDamage;
            float knock = alt.EffectiveKnockbackDistance;
            Assert.AreEqual(1f, PlayerUpgradeLevels.PickupRadiusMultiplier);
            Assert.AreEqual(1f, PlayerUpgradeLevels.BondGainMultiplier);

            float[] regenM = { 1.25f, 1.45f, 1.7f }, pickup = { 1.35f, 1.7f, 2.1f }, bond = { 1.2f, 1.35f, 1.55f };
            float[] heavy = { 1.18f, 1.34f, 1.52f };
            float lastImpact = 1f;
            for (int lv = 1; lv <= 3; lv++)
            {
                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.SoulMagnet, lv);
                PlayerUpgradeRun.SetLevel(PlayerUpgradeRun.HeavyCaliber, lv);
                yield return null;
                int i = lv - 1;
                Assert.AreEqual(regen * regenM[i], ammo.CurrentRegenRate, 1e-4f, "Soul Energy regen");
                Assert.AreEqual(pickup[i], fx.PickupRadiusMultiplier, 1e-5f);
                Assert.AreEqual(pickup[i], PlayerUpgradeLevels.PickupRadiusMultiplier, 1e-5f);
                Assert.AreEqual(bond[i], fx.BondGainMultiplier, 1e-5f);
                Assert.AreEqual(bond[i], PlayerUpgradeLevels.BondGainMultiplier, 1e-5f);
                Assert.AreEqual(dmg * heavy[i], shooter.EffectiveDamage, 1e-3f, "Heavy Caliber pistol damage");
                Assert.AreEqual(pellet * heavy[i], shooter.EffectivePelletDamage, 1e-3f);
                Assert.AreEqual(blade * heavy[i], shooter.EffectiveBladeDamage, 1e-3f);
                Assert.Greater(alt.EffectiveKnockbackDistance, knock, "harder knockback");
                Assert.Greater(fx.ImpactMultiplier, lastImpact, "stronger impact each level");
                lastImpact = fx.ImpactMultiplier;
            }

            // Heavier stagger impulse on the Concussion Blast.
            RunEconomy.AddCpu(RunEconomy.ShotgunCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(4300f, 1.1f, 20f));
            var boss = Target(new Vector3(4300f, 1.3f, 3f), 1000f);
            var probe = boss.gameObject.AddComponent<SkillTestStaggerProbe>();
            yield return Frames(2);
            ammo.Refill();
            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(1, probe.Calls);
            float heavyImpulse = probe.Total;
            float plainImpulse = (40f * heavy[2]) * (2f - 1f) / 70f; // what the 2x multiplier alone would send
            Assert.Greater(heavyImpulse, plainImpulse + 0.1f, "Heavy Caliber Lv 3 adds stagger impulse");
        }

        // ---------- 3. knockback immunity ----------

        [UnityTest]
        public IEnumerator Knockback_SkipsImmuneTargets_ButStillDamages_NoGcPerCheck()
        {
            const float x = 4360f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var alt = player.GetComponent<PlayerAltFire>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            SetPrivate(alt, "mobileComponentNames", new[] { nameof(SkillTestMover) });
            RunEconomy.AddCpu(RunEconomy.ShotgunCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 20f));

            var movable = Target(new Vector3(x + 1f, 1.3f, 3f));
            movable.gameObject.AddComponent<SkillTestMover>();
            movable.gameObject.AddComponent<KnockbackMovableDummy>();
            var immune = Target(new Vector3(x - 1f, 1.3f, 3f));
            immune.gameObject.AddComponent<SkillTestMover>();
            // Immunity reported by the parent (e.g. a boss root), the Health on a child.
            var bossRoot = new GameObject("ImmuneBossRoot");
            spawned.Add(bossRoot);
            bossRoot.AddComponent<KnockbackImmuneDummy>();
            immune.transform.SetParent(bossRoot.transform, true);
            yield return Frames(2);

            Assert.IsTrue(PlayerKnockbackImmunity.IsImmune(immune));
            Assert.IsFalse(PlayerKnockbackImmunity.IsImmune(movable), "IsKnockbackImmune == false is not immune");
            Assert.IsFalse(PlayerKnockbackImmunity.IsImmune(player.GetComponent<Health>()));

            // Zero GC per check once the types are cached.
            for (int i = 0; i < 4; i++) { PlayerKnockbackImmunity.IsImmune(immune); PlayerKnockbackImmunity.IsImmune(movable); }
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) { PlayerKnockbackImmunity.IsImmune(immune); PlayerKnockbackImmunity.IsImmune(movable); }
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated, "immunity checks allocate nothing after the first lookup per type");

            Vector3 movableStart = movable.transform.position, immuneStart = immune.transform.position;
            ammo.Refill();
            Assert.IsTrue(alt.TryFire(), "Concussion Blast");
            Assert.Less(movable.CurrentHealth, 100f);
            Assert.Less(immune.CurrentHealth, 100f, "immune targets still take the blast damage");
            Assert.AreEqual(1, alt.KnockbackImmuneSkips);
            Assert.AreEqual(1, alt.LastConcussion.KnockedBack);
            Assert.IsNotNull(GameObject.Find("VFX_ConcussionWave"), "VFX as usual");
            yield return new WaitForSeconds(0.4f);
            Assert.Greater(Vector3.Distance(movable.transform.position, movableStart), 1f, "normal targets are pushed");
            Assert.AreEqual(0f, Vector3.Distance(immune.transform.position, immuneStart), 1e-4f, "immune targets do not move");
            Assert.IsNull(immune.GetComponent<PlayerKnockback>());

            // Last Stand shockwave: dynamic bodies are shoved unless immune.
            var shoved = Target(new Vector3(x + 1.5f, 1.3f, -1.5f));
            var rbA = shoved.gameObject.AddComponent<Rigidbody>(); rbA.useGravity = false;
            var anchored = Target(new Vector3(x - 1.5f, 1.3f, -1.5f));
            var rbB = anchored.gameObject.AddComponent<Rigidbody>(); rbB.useGravity = false;
            anchored.gameObject.AddComponent<KnockbackImmuneDummy>();
            yield return null;
            var lastStand = player.GetComponent<PlayerLastStand>();
            var health = player.GetComponent<Health>();
            while (health.IsInvulnerable) yield return null;
            Assert.IsTrue(health.TryDamage(10000f, DamageDomain.Physical));
            Assert.AreEqual(1, lastStand.TriggerCount);
            Assert.AreEqual(1, lastStand.LastPulseImmuneSkips);
            Assert.Greater(rbA.linearVelocity.magnitude, 1f, "Last Stand shoves normal enemies");
            Assert.AreEqual(0f, rbB.linearVelocity.magnitude, 1e-4f, "immune enemies get zero impulse");
        }
    }
}
#endif
