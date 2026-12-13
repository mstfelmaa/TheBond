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
    /// <summary>Test-only mobile marker: the Concussion Blast knocks back targets carrying a listed component type.</summary>
    public class SkillTestMover : MonoBehaviour { }

    /// <summary>Test-only stand-in for BossStagger: receives the Concussion Blast's AddStagger message.</summary>
    public class SkillTestStaggerProbe : MonoBehaviour
    {
        public int Calls;
        public float Total;
        public void AddStagger(float amount01) { Calls++; Total += amount01; }
    }

    /// <summary>Weapon-specific RMB skills (Rail / Concussion Blast / Whirlwind), shared cooldown and costs, Shotgun 40 deg / 8 m.</summary>
    public class PlayerWeaponSkillsPlayModeTests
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

        private static readonly Vector3 Body = new Vector3(0.6f, 2.6f, 0.6f);

        private static void SetPrivate(object obj, string field, object value) =>
            obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(obj, value);

        // ---------- shared cooldown / costs ----------

        [UnityTest]
        public IEnumerator AltFire_SkillPerWeapon_SharedCooldown3_2_AndEnergyCosts()
        {
            var player = SpawnPlayer(new Vector3(1700f, 0f, 0f));
            var alt = player.GetComponent<PlayerAltFire>();
            var shooter = player.GetComponent<PlayerShooter>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var loadout = player.GetComponent<PlayerWeaponLoadout>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(1700f, 1.1f, 20f));
            yield return null;

            Assert.AreEqual(3.2f, alt.Cooldown, 1e-4f, "RMB cooldown 1.6 -> 3.2");
            Assert.AreEqual(45f, alt.Damage, 1e-4f, "Rail Piercer 60 -> 45");
            Assert.AreEqual(4f, ammo.AltFireCostFor(WeaponId.Handgun));
            Assert.AreEqual(4f, ammo.AltFireCostFor(WeaponId.Shotgun));
            Assert.AreEqual(2f, ammo.AltFireCostFor(WeaponId.MeleeBlade), "the blade skill stays cheap");
            Assert.AreEqual(1.25f, player.GetComponent<PlayerMotor>().DashCooldown, 1e-4f, "dash 0.8 -> 1.25");
            Assert.AreEqual(18f, shooter.Damage, 1e-4f);
            Assert.AreEqual(10f, shooter.PelletDamage, 1e-4f);
            Assert.AreEqual(36f, shooter.BladeDamage, 1e-4f);

            Assert.AreEqual(AltSkill.RailPiercer, alt.CurrentSkill);
            Assert.AreEqual(AltSkill.RailPiercer, loadout.CurrentAltSkill);
            shooter.SetWeapon(WeaponId.Shotgun);
            Assert.AreEqual(AltSkill.ConcussionBlast, alt.CurrentSkill);
            shooter.SetWeapon(WeaponId.MeleeBlade);
            Assert.AreEqual(AltSkill.WhirlwindSlash, alt.CurrentSkill);
            shooter.SetWeapon(WeaponId.Handgun);

            int used = 0;
            alt.SkillUsed += _ => used++;
            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(16f - 4f, ammo.CurrentAmmo, 1e-3f, "Rail costs 4");
            Assert.AreEqual(1, alt.ShotCount);
            shooter.SetWeapon(WeaponId.MeleeBlade);
            Assert.IsFalse(alt.TryFire(), "switching weapon does not skip the shared cooldown");
            Assert.AreEqual(1, used);

            yield return new WaitForSeconds(alt.Cooldown + 0.1f);
            ammo.SetAmmo(1.5f);
            Assert.IsFalse(alt.TryFire(), "Whirlwind needs 2 energy");
            Assert.AreEqual(1.5f, ammo.CurrentAmmo, 1e-2f, "a refused skill spends nothing");
            Assert.AreEqual(0f, alt.AltFireCooldownNormalized, "and starts no cooldown");
            ammo.SetAmmo(2f);
            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(0f, ammo.CurrentAmmo, 1e-2f, "Whirlwind costs 2");
            Assert.AreEqual(1, alt.WhirlwindCount);
            Assert.AreEqual(2, used);
        }

        // ---------- Shotgun spread / range ----------

        [UnityTest]
        public IEnumerator Shotgun_40DegreeCone_PelletsStopAt8Metres()
        {
            const float x = 1760f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.3f, 30f));
            var far = Target(new Vector3(x, 1f, 9.5f), new Vector3(6f, 2.6f, 1f));   // near face 9 m: out of reach
            yield return null;
            shooter.SetWeapon(WeaponId.Shotgun);

            Assert.AreEqual(5, shooter.PelletCount);
            Assert.AreEqual(40f, shooter.SpreadDegrees, 1e-4f);
            Assert.AreEqual(8f, shooter.ShotgunRange, 1e-4f);

            PlayerProjectile centre = shooter.TryFire();
            Assert.IsNotNull(centre);
            var pellets = new List<PlayerProjectile>(shooter.LastVolley);
            Assert.AreEqual(5, pellets.Count);
            float maxAngle = 0f;
            foreach (var p in pellets)
            {
                Assert.AreEqual(8f, p.MaxRange, 1e-4f, "pellet range capped");
                maxAngle = Mathf.Max(maxAngle, Mathf.Abs(Vector3.SignedAngle(centre.Direction, p.Direction, Vector3.up)));
            }
            Assert.AreEqual(20f, maxAngle, 0.05f, "edge pellets at +-20 degrees");

            float maxTravel = 0f;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                foreach (var p in pellets) if (p != null) maxTravel = Mathf.Max(maxTravel, p.Travelled);
                yield return null;
            }
            foreach (var p in pellets) Assert.IsTrue(p == null, "pellets fade at 8 m");
            Assert.LessOrEqual(maxTravel, 8f + 1e-3f);
            Assert.AreEqual(100f, far.CurrentHealth, "no sniping past 8 m");

            far.transform.position = new Vector3(x, 1f, 6.5f);  // near face 6 m: inside the punch range
            CoreTestScene.SyncPhysics();
            yield return new WaitForSeconds(0.1f);
            int pelletHits = 0;
            float dealt = 0f;
            player.GetComponent<PlayerCombatEvents>().HitLanded += (h, dmg, pt, src) =>
            {
                if (h != far) return;
                pelletHits++;
                dealt += dmg;
                Assert.That(dmg, Is.InRange(10f * 0.4f, 10f - 0.01f), "~6 m is on the 4 -> 8 m falloff slope");
            };
            Assert.IsNotNull(shooter.TryFire());
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(5, pelletHits, "all 5 pellets land inside 8 m");
            Assert.AreEqual(100f - dealt, far.CurrentHealth, 1e-3f);
        }

        // ---------- Concussion Blast ----------

        [UnityTest]
        public IEnumerator ShotgunRmb_ConcussionBlast_Cone_Knockback_DoubleStagger()
        {
            const float x = 1820f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var alt = player.GetComponent<PlayerAltFire>();
            var shooter = player.GetComponent<PlayerShooter>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var audio = player.GetComponent<PlayerAudio>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            SetPrivate(alt, "mobileComponentNames", new[] { nameof(SkillTestMover) });
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 20f));

            var boss = Target(new Vector3(x, 1f, 4f), Body, 300f);
            var probe = boss.gameObject.AddComponent<SkillTestStaggerProbe>();
            var mobile = Target(new Vector3(x + 1f, 1f, 3f), Body);
            mobile.gameObject.AddComponent<SkillTestMover>();
            var anchored = Target(new Vector3(x - 1f, 1f, 3f), Body);
            var wide = Target(new Vector3(x + 3.6f, 1f, 3.6f), Body);         // ~45 deg: outside the 60 deg cone
            var tooFar = Target(new Vector3(x, 1f, 7.6f), Body);              // near face 7.3 m > 6.5 m
            var behind = Target(new Vector3(x, 1f, -2.5f), Body);
            var digital = Target(new Vector3(x - 0.3f, 1f, 2f), Body, 100f, DamageDomain.Digital);
            yield return null;
            shooter.SetWeapon(WeaponId.Shotgun);
            Assert.AreEqual(AltSkill.ConcussionBlast, alt.CurrentSkill);
            Assert.AreEqual(40f, alt.BlastDamage, 1e-4f);
            Assert.AreEqual(6.5f, alt.BlastReach, 1e-4f);
            Assert.AreEqual(60f, alt.BlastConeDegrees, 1e-4f);
            Assert.AreEqual(2f, alt.StaggerImpulseMultiplier, 1e-4f);

            int concussed = 0, concussionHits = 0;
            alt.Concussed += _ => concussed++;
            combat.HitLanded += (h, d, p, s) => { if (s == PlayerDamageSource.Concussion) concussionHits++; };
            Vector3 mobileStart = mobile.transform.position, anchoredStart = anchored.transform.position;

            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(1, concussed);
            Assert.AreEqual(1, alt.ConcussionCount);
            Assert.AreEqual(0, alt.ShotCount, "no rail");
            Assert.AreEqual(16f - 4f, ammo.CurrentAmmo, 1e-3f, "Concussion costs 4");
            Assert.AreEqual(300f - 40f, boss.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f - 40f, mobile.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f - 40f, anchored.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f, wide.CurrentHealth, "outside the cone");
            Assert.AreEqual(100f, tooFar.CurrentHealth, "beyond 6.5 m");
            Assert.AreEqual(100f, behind.CurrentHealth);
            Assert.AreEqual(100f, digital.CurrentHealth, "Physical shockwave");
            Assert.AreEqual(3, alt.LastConcussion.TargetsHit);
            Assert.AreEqual(3, concussionHits, "reported through PlayerCombatEvents");

            Assert.AreEqual(1, probe.Calls, "extra stagger impulse to the boss");
            Assert.AreEqual(40f / 70f, probe.Total, 1e-3f, "doubles the stagger its 40 damage builds");
            Assert.AreEqual(3, alt.LastConcussion.StaggerImpulses);

            Assert.AreEqual(1, audio.ConcussionPlays, "deep concussion boom");
            Assert.IsNotNull(audio.ConcussionClip);
            Assert.IsNotNull(GameObject.Find("VFX_ConcussionWave"), "shockwave cone VFX");
            Assert.AreEqual(1f, alt.AltFireCooldownNormalized, 1e-4f);
            Assert.IsFalse(alt.TryFire(), "shared 3.2 s cooldown");

            yield return new WaitForSeconds(0.4f);
            Vector3 moved = mobile.transform.position - mobileStart; moved.y = 0f;
            Assert.AreEqual(1, alt.LastConcussion.KnockedBack, "only the mobile target is knocked back");
            Assert.Greater(moved.magnitude, 2.5f, "heavy knockback on mobile enemies");
            Assert.Greater(Vector3.Dot(moved.normalized, (mobileStart - player.transform.position).normalized), 0.8f, "pushed away from the operative");
            Assert.AreEqual(anchoredStart, anchored.transform.position, "static targets stay put");
            Assert.IsNull(mobile.GetComponent<PlayerKnockback>(), "the knockback removes itself");
        }

        // ---------- Whirlwind Plasma Slash ----------

        [UnityTest]
        public IEnumerator BladeRmb_Whirlwind360_HitsAllAround_AsMelee_WithStaggerBonus()
        {
            const float x = 1880f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var alt = player.GetComponent<PlayerAltFire>();
            var shooter = player.GetComponent<PlayerShooter>();
            var ammo = player.GetComponent<PlayerEnergyAmmo>();
            var audio = player.GetComponent<PlayerAudio>();
            var combat = player.GetComponent<PlayerCombatEvents>();
            var link = player.GetComponent<PlayerSoulLink>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 20f));

            var front = Target(new Vector3(x, 1f, 2f), Body);
            var staggered = Target(new Vector3(x, 1f, -2.5f), Body, 500f);   // behind the operative
            var left = Target(new Vector3(x - 2.6f, 1f, 0f), Body);
            var outOfReach = Target(new Vector3(x + 4.4f, 1f, 0f), Body);   // near face 4.1 m > 3.4 m
            var digital = Target(new Vector3(x + 1.5f, 1f, 1.5f), Body, 100f, DamageDomain.Digital);
            PlayerCombatEvents.SetMeleeBonusMultiplier(h => h == staggered ? 2.5f : 1f);
            yield return null;
            shooter.SetWeapon(WeaponId.MeleeBlade);
            Assert.AreEqual(AltSkill.WhirlwindSlash, alt.CurrentSkill);
            Assert.AreEqual(50f, alt.WhirlDamage, 1e-4f);
            Assert.AreEqual(3.4f, alt.WhirlRadius, 1e-4f);

            int melee = 0, whirled = 0;
            combat.HitLanded += (h, d, p, s) => { if (s == PlayerDamageSource.Melee) melee++; };
            alt.Whirled += _ => whirled++;

            Assert.IsTrue(alt.TryFire());
            Assert.AreEqual(1, whirled);
            Assert.AreEqual(16f - 2f, ammo.CurrentAmmo, 1e-3f, "Whirlwind costs 2");
            Assert.AreEqual(100f - 50f, front.CurrentHealth, 1e-3f);
            Assert.AreEqual(100f - 50f, left.CurrentHealth, 1e-3f, "360 degrees: the side");
            Assert.AreEqual(500f - 50f * 2.5f, staggered.CurrentHealth, 1e-3f, "and behind, with the x2.5 stagger melee bonus");
            Assert.AreEqual(100f, outOfReach.CurrentHealth, "3.4 m radius");
            Assert.AreEqual(100f, digital.CurrentHealth, "Physical only without Soul Overcharge");
            Assert.AreEqual(3, alt.LastWhirlwind.TargetsHit);
            Assert.AreEqual(2.5f, alt.LastWhirlwind.MaxBonusMultiplier, 1e-4f);
            Assert.AreEqual(3, melee, "routed through PlayerCombatEvents as Melee");
            Assert.AreEqual(1, audio.WhirlwindPlays, "spinning blade whoosh");
            Assert.IsNotNull(audio.WhirlwindClip);
            Assert.IsNotNull(GameObject.Find("VFX_WhirlwindRing"), "cyan 360 ring");
            Assert.IsNotNull(GameObject.Find("VFX_WhirlwindRingGold"), "gold ring");

            // Soul Overcharge: both domains.
            yield return new WaitForSeconds(alt.Cooldown + 0.1f);
            link.GrantSoulOvercharge(3f);
            Assert.IsTrue(link.IsSoulOvercharged);
            Assert.IsTrue(alt.TryFire());
            Assert.IsTrue(alt.LastWhirlwind.SoulCharged);
            Assert.AreEqual(100f - 50f, digital.CurrentHealth, 1e-3f, "Soul Overcharge: hits Digital too");
            Assert.IsTrue(front.IsDead && left.IsDead, "second Whirlwind finishes the grunts (50 + 50)");
        }
    }
}
#endif
