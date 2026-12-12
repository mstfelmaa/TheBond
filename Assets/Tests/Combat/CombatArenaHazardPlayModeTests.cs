using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif
using Object = UnityEngine.Object;

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Arena hazard prefabs: sweeping laser (20 dmg, dash passes through), destructible cover (50 HP,
    /// shatters and opens the path), sliding crusher barrier (15 dmg + knockback) and the electric floor pad
    /// (1.0 s telegraph, 1.4 s shock, 18 dmg, dash passes through). Dashes use the real PlayerMotor.
    /// </summary>
    public class CombatArenaHazardPlayModeTests
    {
        const string Hz = "Assets/Prefabs/Combat/Hazards/";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        Scene _scene;

        static T Load<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(a, path);
            return a;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        GameObject Spawn(string path, Vector3 at, Quaternion? rot = null)
        {
            var go = Object.Instantiate(Load<GameObject>(path), at, rot ?? Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        static object Get(object o, string prop) => o.GetType().GetProperty(prop).GetValue(o);
        static int GetInt(object o, string prop) => (int)Get(o, prop);
        static void SetField(object o, string field, object value)
        {
            var f = o.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, field);
            f.SetValue(o, value);
        }

        static IEnumerator WaitUntil(Func<bool> cond, float timeout, string what)
        {
            float end = Time.time + timeout;
            while (!cond())
            {
                if (Time.time > end) Assert.Fail("timed out waiting for " + what);
                yield return null;
            }
        }

        (GameObject go, PlayerMotor motor, Health health) SpawnPlayer(Vector3 at)
        {
            var p = Spawn(PlayerPath, at);
            var m = p.GetComponent<PlayerMotor>();
            m.MoveInputOverride = Vector2.zero;
            var h = p.GetComponent<Health>();
            h.IncreaseMaxHealth(500f);
            return (p, m, h);
        }

        static void Place(GameObject player, Vector3 at)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = at;
            cc.enabled = true;
            Physics.SyncTransforms();
        }

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("Hazard_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded && !sc.name.StartsWith("InitTestScene")) others.Add(sc);
            }
            foreach (Scene sc in others) yield return SceneManager.UnloadSceneAsync(sc);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(floor, _scene);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(4000f, 0.2f, 4000f);
            Physics.SyncTransforms();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var root in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t != null && t.parent == null).ToList())
            {
                string n = root.name;
                if (n.StartsWith("PRJ_") || n.StartsWith("PlayerProjectile") || n.StartsWith("FX_") || n.StartsWith("VFX_") || n.StartsWith("CombatSfx_"))
                    Object.Destroy(root.gameObject);
            }
            yield return null;
        }

        // ------------------------------------------------------------------ laser

        GameObject StaticLaser(Vector3 at)
        {
            var laser = Spawn(Hz + "HazardSweepingLaser.prefab", at);
            var c = laser.GetComponent("SweepingLaserHazard");
            SetField(c, "sweepArc", 0f); // fixed bar along +Z
            return laser;
        }

        [UnityTest]
        public IEnumerator Laser_DealsTwentyOnContact()
        {
            var (player, _, h) = SpawnPlayer(new Vector3(100f, 0f, 4f));
            var laser = StaticLaser(new Vector3(100f, 0f, 0f));
            var c = laser.GetComponent("SweepingLaserHazard");
            Assert.AreEqual(20f, (float)Get(c, "Damage"), 0.001f);
            float before = h.CurrentHealth;
            yield return WaitUntil(() => GetInt(c, "Hits") >= 1, 1f, "laser hit");
            Assert.AreEqual(before - 20f, h.CurrentHealth, 0.001f);
            Assert.IsTrue(laser.GetComponentInChildren<LineRenderer>().enabled, "beam visible");
        }

        [UnityTest]
        public IEnumerator Laser_SweepsAcrossItsArc()
        {
            var laser = Spawn(Hz + "HazardSweepingLaser.prefab", new Vector3(150f, 0f, 0f));
            var c = laser.GetComponent("SweepingLaserHazard");
            SetField(c, "sweepPeriod", 1f);
            yield return null;
            var dirs = new List<Vector3>();
            for (int i = 0; i < 30; i++)
            {
                dirs.Add(((Vector3)Get(c, "BeamEnd") - (Vector3)Get(c, "BeamStart")).normalized);
                yield return new WaitForSeconds(0.04f);
            }
            float maxAngle = dirs.Max(d => Vector3.Angle(d, Vector3.forward));
            Assert.Greater(maxAngle, 30f, "the bar sweeps");
        }

        [UnityTest]
        public IEnumerator Laser_TimedMode_WarnsThenFires()
        {
            var laser = Spawn(Hz + "HazardSweepingLaser.prefab", new Vector3(170f, 0f, 0f));
            var c = laser.GetComponent("SweepingLaserHazard");
            SetField(c, "mode", Enum.Parse(c.GetType().GetNestedType("Mode"), "Timed"));
            SetField(c, "offTime", 0.3f);
            SetField(c, "warnTime", 0.3f);
            yield return null;
            Assert.IsFalse((bool)Get(c, "IsLive"));
            yield return WaitUntil(() => (bool)Get(c, "IsWarning"), 1f, "warning");
            Assert.IsFalse((bool)Get(c, "IsLive"));
            yield return WaitUntil(() => (bool)Get(c, "IsLive"), 1f, "live");
        }

        [UnityTest]
        public IEnumerator Laser_DashIFramesPassThroughSafely()
        {
            var (player, motor, h) = SpawnPlayer(new Vector3(198.6f, 0f, 4f));
            var laser = StaticLaser(new Vector3(200f, 0f, 0f));
            var c = laser.GetComponent("SweepingLaserHazard");
            yield return new WaitForSeconds(0.2f);
            float before = h.CurrentHealth;
            Assert.IsTrue(motor.TryDash(Vector3.right));
            yield return WaitUntil(() => !motor.IsDashing, 1f, "dash end");
            yield return new WaitForSeconds(0.3f);
            Assert.Greater(player.transform.position.x, 200.7f, "dashed through the bar");
            Assert.AreEqual(before, h.CurrentHealth, 0.001f, "no damage through i-frames");
            Assert.AreEqual(0, GetInt(c, "Hits"));
            Assert.GreaterOrEqual(GetInt(c, "BlockedByIFrames"), 1, "the beam touched the dashing player");

            // Control: walking into the bar hurts.
            Place(player, new Vector3(200f, 0f, 4f));
            yield return WaitUntil(() => GetInt(c, "Hits") >= 1, 1f, "hit without dash");
            Assert.AreEqual(before - 20f, h.CurrentHealth, 0.001f);
        }

        // ------------------------------------------------------------------ cover

        [UnityTest]
        public IEnumerator Cover_HasHealthHitVolumeObstacle_ShattersAndOpensPath()
        {
            var cover = Spawn(Hz + "HazardDestructibleCover.prefab", new Vector3(300f, 0f, 0f));
            var c = cover.GetComponent("DestructibleCover");
            var h = cover.GetComponent<Health>();
            Assert.AreEqual(50f, h.MaxHealth, 0.001f);
            Assert.AreEqual(DamageDomain.Physical, h.Domain);
            var hv = cover.transform.Find("HitVolume");
            Assert.IsNotNull(hv);
            Assert.AreEqual(2, hv.gameObject.layer, "HitVolume on Ignore Raycast");
            var obstacle = cover.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            Assert.IsNotNull(obstacle);
            Assert.IsTrue(obstacle.carving);

            int destroyed = 0;
            EventInfo ev = c.GetType().GetEvent("Destroyed", BindingFlags.Public | BindingFlags.Static);
            var recorder = new CoverRecorder();
            var handler = Delegate.CreateDelegate(ev.EventHandlerType, recorder, typeof(CoverRecorder).GetMethod("On").MakeGenericMethod(c.GetType()));
            ev.AddEventHandler(null, handler);
            try
            {
                yield return null;
                Assert.IsFalse(h.TryDamage(30f, DamageDomain.Digital), "digital damage does nothing");
                Assert.IsTrue(h.TryDamage(30f, DamageDomain.Physical));
                yield return null;
                Assert.IsFalse((bool)Get(c, "IsDestroyed"));
                Assert.IsTrue(h.TryDamage(30f, DamageDomain.Physical));
                yield return null;
                destroyed = recorder.Count;
                Assert.IsTrue((bool)Get(c, "IsDestroyed"));
                Assert.AreEqual(1, destroyed, "Destroyed raised once");
                Assert.IsFalse(obstacle.enabled, "path opens");
                Assert.IsTrue(cover.GetComponentsInChildren<Collider>().All(col => !col.enabled), "colliders off");
                Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name.StartsWith("CombatSfx_")), "shatter SFX");
                yield return new WaitForSeconds(1.6f);
                Assert.IsTrue(cover == null, "removed after the shatter");
            }
            finally { ev.RemoveEventHandler(null, handler); }
        }

        public class CoverRecorder
        {
            public int Count;
            public void On<TCover>(TCover _) => Count++;
        }

        // ------------------------------------------------------------------ sliding barrier

        [UnityTest]
        public IEnumerator SlidingBarrier_OscillatesOnRail_CrushesForFifteenWithKnockback()
        {
            var (player, _, h) = SpawnPlayer(new Vector3(400f, 0f, 0f));
            var barrier = Spawn(Hz + "HazardSlidingBarrier.prefab", new Vector3(400f, 0f, 0f));
            var c = barrier.GetComponent("SlidingHazardBarrier");
            Assert.AreEqual(15f, (float)Get(c, "Damage"), 0.001f);
            float before = h.CurrentHealth;
            float minX = float.MaxValue, maxX = float.MinValue;
            float end = Time.time + 4f;
            bool hit = false;
            Vector3 hitPos = Vector3.zero;
            while (Time.time < end)
            {
                float x = ((Vector3)Get(c, "BlockPosition")).x;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                if (!hit && GetInt(c, "Hits") >= 1) { hit = true; hitPos = player.transform.position; }
                yield return null;
            }
            Assert.Less(minX, 398.5f, "travels to one end");
            Assert.Greater(maxX, 401.5f, "and back to the other");
            Assert.IsTrue(hit, "crushes the player on the rail");
            Assert.LessOrEqual(h.CurrentHealth, before - 15f + 0.001f);
            Assert.Greater(Mathf.Abs(hitPos.x - 400f), 0.5f, "knocked back along the rail");
        }

        // ------------------------------------------------------------------ floor pad

        [UnityTest]
        public IEnumerator FloorPad_TelegraphsThenShocksForEighteenOnce()
        {
            var (player, _, h) = SpawnPlayer(new Vector3(500f, 0f, 0f));
            var pad = Spawn(Hz + "HazardFloorPad.prefab", new Vector3(500f, 0f, 0f));
            var c = pad.GetComponent("FloorHazardPad");
            Assert.AreEqual(1f, (float)Get(c, "TelegraphTime"), 0.001f);
            Assert.AreEqual(1.4f, (float)Get(c, "ShockTime"), 0.001f);
            Assert.AreEqual(18f, (float)Get(c, "Damage"), 0.001f);
            float before = h.CurrentHealth;
            pad.SendMessage("Trigger");
            yield return null;
            Assert.AreEqual("Telegraph", Get(c, "State").ToString());
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(before, h.CurrentHealth, 0.001f, "telegraph is harmless");
            yield return WaitUntil(() => Get(c, "State").ToString() == "Shock", 0.6f, "shock");
            yield return new WaitForSeconds(1.2f);
            Assert.AreEqual(before - 18f, h.CurrentHealth, 0.001f, "18 damage, once per shock");
            Assert.AreEqual(1, GetInt(c, "Hits"));
        }

        [UnityTest]
        public IEnumerator FloorPad_DashAcrossDuringShockIsSafe()
        {
            var (player, motor, h) = SpawnPlayer(new Vector3(598.8f, 0f, 0f));
            var pad = Spawn(Hz + "HazardFloorPad.prefab", new Vector3(600f, 0f, 0f));
            var c = pad.GetComponent("FloorHazardPad");
            yield return new WaitForSeconds(0.2f);
            pad.SendMessage("Trigger");
            yield return WaitUntil(() => Get(c, "State").ToString() == "Shock", 2f, "shock");
            float before = h.CurrentHealth;
            Assert.IsTrue(motor.TryDash(Vector3.right));
            yield return WaitUntil(() => !motor.IsDashing, 1f, "dash end");
            yield return new WaitForSeconds(0.3f);
            Assert.Greater(player.transform.position.x, 601.05f, "crossed the whole pad");
            Assert.AreEqual(before, h.CurrentHealth, 0.001f, "dash i-frames are safe on the pad");
            Assert.AreEqual(0, GetInt(c, "Hits"));
            Assert.GreaterOrEqual(GetInt(c, "BlockedByIFrames"), 1, "the shock touched the dashing player");
        }
    }
}
