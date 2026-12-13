#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Test-only stand-ins for Combat's ExplosiveNode / LootCache (the reticle finds them by type name).</summary>
    public class ReticleTestExplosive : MonoBehaviour { }
    public class ReticleTestLootBox : MonoBehaviour { }

    /// <summary>Weapon-adaptive ground aim reticle, hover highlight, and the polished skill / pistol VFX.</summary>
    public class PlayerAimReticlePlayModeTests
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
            go.transform.localScale = new Vector3(0.8f, 2.6f, 0.8f);
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":" + maxHealth.ToString(CultureInfo.InvariantCulture) + ",\"domain\":" + (int)domain + "}", h);
            go.SetActive(true);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private GameObject Prop<T>(Vector3 position, Vector3 size) where T : Component
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = typeof(T).Name;
            go.transform.position = position;
            go.transform.localScale = size;
            if (typeof(T) != typeof(Transform)) go.AddComponent<T>();
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return go;
        }

        private static void UnlockAll()
        {
            RunEconomy.AddCpu(RunEconomy.ShotgunCost + RunEconomy.MeleeBladeCost);
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.Shotgun));
            Assert.IsTrue(RunEconomy.TryUnlockWeapon(WeaponId.MeleeBlade));
        }

        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        private static float ColorDistance(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        // ---------- modes ----------

        [UnityTest]
        public IEnumerator Reticle_AdaptsToEquippedWeapon_OnTheGround()
        {
            UnlockAll();
            const float x = 2000f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var reticle = player.GetComponent<PlayerAimReticle>();
            Assert.IsNotNull(reticle, "Player.prefab carries PlayerAimReticle");
            var aimPoint = new Vector3(x + 3f, 1f, 4f);
            player.GetComponent<PlayerAim>().SetAimPoint(aimPoint);
            yield return Frames(2);
            yield return new WaitForEndOfFrame(); // read after the reticle's LateUpdate

            // Handgun: no ground crosshair at all (the slim aim laser is the pistol's guide).
            Assert.AreEqual(WeaponId.Handgun, reticle.Mode);
            Assert.IsFalse(reticle.IsVisible, "no pistol ground reticle");
            Assert.IsFalse(reticle.PrecisionRing.gameObject.activeInHierarchy);
            Assert.IsFalse(reticle.ShotgunCone.gameObject.activeInHierarchy);
            Assert.IsFalse(reticle.BladeArc.gameObject.activeInHierarchy);

            // Shotgun (key 2 path: RunEconomy -> loadout -> shooter): a cone hint on the ground, facing the aim.
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return Frames(2);
            yield return new WaitForEndOfFrame();
            Assert.AreEqual(WeaponId.Shotgun, reticle.Mode);
            Assert.IsTrue(reticle.IsVisible);
            float feetY = player.transform.position.y;
            Assert.AreEqual(feetY + PlayerAimReticle.GroundOffset, reticle.Root.position.y, 1e-3f, "Y = 0.05 above the feet");
            Vector3 aimDir = new Vector3(3f, 0f, 4f).normalized;
            Assert.Greater(Vector3.Dot(reticle.Root.forward, aimDir), 0.999f, "faces the aim");
            Assert.IsTrue(reticle.ShotgunCone.gameObject.activeInHierarchy);
            Assert.IsFalse(reticle.PrecisionRing.gameObject.activeInHierarchy);
            Assert.IsFalse(reticle.BladeArc.gameObject.activeInHierarchy);
            Assert.AreEqual(40f, reticle.DrawnShotgunSpread, 1e-3f, "40 degree cone bracket");
            Assert.AreEqual(8f, reticle.DrawnShotgunRange, 1e-3f, "8 m range hint");
            var arc = reticle.ShotgunCone.Find("RangeArc").GetComponent<LineRenderer>();
            Vector3 tip = arc.transform.TransformPoint(arc.GetPosition(arc.positionCount / 2));
            Assert.AreEqual(8f, Vector3.Distance(new Vector3(tip.x, 0f, tip.z), new Vector3(x, 0f, 0f)), 0.02f, "arc drawn at 8 m");
            Assert.Greater(Vector3.Dot((tip - player.transform.position).normalized, aimDir), 0.99f, "arc centred on the aim");

            // Melee Blade.
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return Frames(2);
            Assert.AreEqual(WeaponId.MeleeBlade, reticle.Mode);
            Assert.IsTrue(reticle.IsVisible);
            Assert.IsTrue(reticle.BladeArc.gameObject.activeInHierarchy);
            Assert.IsFalse(reticle.ShotgunCone.gameObject.activeInHierarchy);
            Assert.IsFalse(reticle.PrecisionRing.gameObject.activeInHierarchy);
            Assert.AreEqual(110f, reticle.DrawnBladeArc, 1e-3f, "110 degree slash bracket");
            Assert.AreEqual(2.9f, reticle.DrawnBladeReach, 1e-3f, "2.9 m reach hint");

            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Handgun));
            yield return Frames(2);
            Assert.AreEqual(WeaponId.Handgun, reticle.Mode);
            Assert.IsFalse(reticle.IsVisible, "hidden again with the pistol");

            Transform reticleRoot = reticle.Root;
            Object.Destroy(player);
            yield return null;
            Assert.IsTrue(reticleRoot == null, "the reticle leaves with the player");
        }

        // ---------- highlight ----------

        [UnityTest]
        public IEnumerator Reticle_TintsAmberCrimson_OverPhysicalEnemies_Explosives_AndLoot()
        {
            const float x = 2060f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var reticle = player.GetComponent<PlayerAimReticle>();
            var aim = player.GetComponent<PlayerAim>();
            typeof(PlayerAimReticle).GetField("hoverComponentNames", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(reticle, new[] { nameof(ReticleTestExplosive), nameof(ReticleTestLootBox) });

            // Empty ground: base tint.
            aim.SetAimPoint(new Vector3(x, 1f, 6f));
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(reticle.IsHighlighting);
            Assert.Less(ColorDistance(reticle.CurrentColor, reticle.BaseColorFor(WeaponId.Handgun)), 0.05f);

            // Cursor on a Physical enemy.
            var enemy = Target(new Vector3(x + 4f, 1.3f, 5f));
            aim.SetAimPoint(new Vector3(x + 4f, 1f, 5f));
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(ReticleHover.PhysicalEnemy, reticle.Hover);
            Assert.AreEqual(enemy.gameObject, reticle.HoveredObject);
            Assert.Less(ColorDistance(reticle.CurrentColor, reticle.HoverColor), 0.05f, "amber-crimson tint");
            Assert.Greater(reticle.HoverColor.r, reticle.HoverColor.g * 3f, "the hover tint is red-amber");

            // Digital enemies (Partner's targets) do not highlight.
            var digital = Target(new Vector3(x - 4f, 1.3f, 5f), domain: DamageDomain.Digital);
            aim.SetAimPoint(new Vector3(x - 4f, 1f, 5f));
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(reticle.IsHighlighting, "Digital enemies are not highlighted");
            Assert.Less(ColorDistance(reticle.CurrentColor, reticle.BaseColorFor(WeaponId.Handgun)), 0.05f, "tint returns");

            // The aim ray crosses a Physical enemy before the cursor: highlight; a wall in front blocks it.
            var lane = Target(new Vector3(x, 1.3f, 4f));
            aim.SetAimPoint(new Vector3(x, 1f, 9f));
            yield return Frames(2);
            Assert.AreEqual(ReticleHover.PhysicalEnemy, reticle.Hover, "aim ray over an enemy");
            Assert.AreEqual(lane.gameObject, reticle.HoveredObject);
            var wall = Prop<Transform>(new Vector3(x, 1.5f, 2.2f), new Vector3(3f, 3f, 0.3f));
            yield return Frames(2);
            Assert.IsFalse(reticle.IsHighlighting, "walls block the aim ray");
            Object.Destroy(wall);
            Object.Destroy(lane.gameObject);
            yield return Frames(2);

            // Explosive node and loot cache.
            var node = Prop<ReticleTestExplosive>(new Vector3(x + 6f, 0.5f, -3f), Vector3.one);
            aim.SetAimPoint(new Vector3(x + 6f, 1f, -3f));
            yield return Frames(2);
            Assert.AreEqual(ReticleHover.ExplosiveNode, reticle.Hover);
            Assert.AreEqual(node, reticle.HoveredObject);
            var loot = Prop<ReticleTestLootBox>(new Vector3(x - 6f, 0.5f, -3f), Vector3.one);
            aim.SetAimPoint(new Vector3(x - 6f, 1f, -3f));
            yield return Frames(2);
            Assert.AreEqual(ReticleHover.LootCache, reticle.Hover);
            Assert.AreEqual(loot, reticle.HoveredObject);

            // A dead enemy no longer highlights.
            aim.SetAimPoint(new Vector3(x + 4f, 1f, 5f));
            yield return Frames(2);
            Assert.IsTrue(reticle.IsHighlighting);
            Assert.IsTrue(enemy.TryDamage(1000f, DamageDomain.Physical));
            yield return Frames(2);
            Assert.IsFalse(reticle.IsHighlighting, "dead targets are not highlighted");
        }

        // ---------- VFX polish ----------

        [UnityTest]
        public IEnumerator SkillVfx_ShockCone_SpinningDualTrail_AndPistolSparks()
        {
            UnlockAll();
            const float x = 2120f;
            var player = SpawnPlayer(new Vector3(x, 0f, 0f));
            var shooter = player.GetComponent<PlayerShooter>();
            var alt = player.GetComponent<PlayerAltFire>();
            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(x, 1.1f, 20f));
            yield return Frames(2);

            // Pistol: crisp muzzle sparks.
            Assert.IsNotNull(shooter.TryFire());
            Assert.AreEqual(1, shooter.PistolSparkCount);
            Assert.IsNotNull(GameObject.Find("VFX_PistolMuzzleSparks"), "pistol muzzle sparks");

            // Shotgun RMB: expanding 60 degree amber-white shock cone + spark burst.
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.Shotgun));
            yield return Frames(1);
            Assert.IsTrue(alt.TryFire());
            var cone = GameObject.Find("VFX_ConcussionWave").GetComponent<PlayerFadeLine>();
            var core = GameObject.Find("VFX_ConcussionWaveCore");
            Assert.IsNotNull(core, "white-hot core cone");
            Assert.IsFalse(cone.Line.useWorldSpace, "the cone expands as one shape");
            Assert.AreEqual(cone.Line.GetPosition(0), cone.Line.GetPosition(cone.Line.positionCount - 1), "closed wedge from the apex");
            Vector3 l = cone.Line.GetPosition(1), r = cone.Line.GetPosition(cone.Line.positionCount - 2);
            Assert.AreEqual(60f, Vector3.Angle(l, r), 0.5f, "60 degree cone");
            float scale0 = cone.transform.localScale.x;
            int sparkBursts = Object.FindObjectsByType<PlayerFadeLine>(FindObjectsSortMode.None).Count(f => f.name == "VFX_ConcussionSparks");
            Assert.GreaterOrEqual(sparkBursts, 4, "spark burst at the muzzle and along the cone");
            yield return new WaitForSeconds(0.1f);
            Assert.Greater(cone.transform.localScale.x, scale0 + 1f, "the shock cone expands");

            // Blade RMB: two counter-rotating cyan / gold trails.
            yield return new WaitForSeconds(alt.Cooldown);
            Assert.IsTrue(RunEconomy.TryEquipWeapon(WeaponId.MeleeBlade));
            yield return Frames(1);
            // The cooldown wait passes the 3 s idle reload; refill so the skill is not blocked by it.
            player.GetComponent<PlayerEnergyAmmo>().Refill();
            Assert.IsTrue(alt.TryFire());
            var cyan = GameObject.Find("VFX_WhirlwindTrailCyan");
            var gold = GameObject.Find("VFX_WhirlwindTrailGold");
            Assert.IsNotNull(cyan, "cyan spinning trail");
            Assert.IsNotNull(gold, "gold spinning trail");
            Assert.IsNotNull(GameObject.Find("VFX_WhirlwindRing"));
            // Sum per-frame deltas: at 1080 deg/s a slow frame can pass 180 deg, which a single wrap-around delta misreads.
            float dc = 0f, dg = 0f;
            for (int f = 0; f < 3; f++)
            {
                float c0 = cyan.transform.eulerAngles.y, g0 = gold.transform.eulerAngles.y;
                yield return null;
                if (cyan == null || gold == null) break;
                dc += Mathf.DeltaAngle(c0, cyan.transform.eulerAngles.y);
                dg += Mathf.DeltaAngle(g0, gold.transform.eulerAngles.y);
            }
            Assert.Greater(Mathf.Abs(dc), 1f, "the cyan trail spins");
            Assert.Greater(Mathf.Abs(dg), 1f, "the gold trail spins");
            Assert.Less(Mathf.Sign(dc) * Mathf.Sign(dg), 0f, "in opposite directions");
        }
    }
}
#endif
