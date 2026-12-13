using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;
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
    /// shatters and opens the path), sliding crusher barrier (15 dmg + stepped, edge-safe knockback), the electric
    /// floor pad (0.9 s telegraph, 1.5 s shock with live arcs + sparks, 2.4 s rest, 24 dmg, dash passes through)
    /// and the partner's soft misty Bond tether. Dashes use the real PlayerMotor.
    /// </summary>
    public class CombatArenaHazardPlayModeTests
    {
        const string Hz = "Assets/Prefabs/Combat/Hazards/";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";
        Scene _scene;
        NavMeshDataInstance _navMesh;

        /// <summary>Bakes a NavMesh from the colliders inside <paramref name="bounds"/> (before hazards are spawned).</summary>
        void BakeNavMesh(Bounds bounds)
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero, Quaternion.identity);
            if (_navMesh.valid) NavMesh.RemoveNavMeshData(_navMesh);
            _navMesh = NavMesh.AddNavMeshData(data);
        }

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
            if (_navMesh.valid) NavMesh.RemoveNavMeshData(_navMesh);
            _navMesh = default;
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
            BakeNavMesh(new Bounds(new Vector3(400f, 0f, 0f), new Vector3(40f, 4f, 40f)));
            var (player, _, h) = SpawnPlayer(new Vector3(400f, 0f, 0f));
            var barrier = Spawn(Hz + "HazardSlidingBarrier.prefab", new Vector3(400f, 0f, 0f));
            var c = barrier.GetComponent("SlidingHazardBarrier");
            Assert.AreEqual(15f, (float)Get(c, "Damage"), 0.001f);
            float before = h.CurrentHealth;
            float minX = float.MaxValue, maxX = float.MinValue;
            float end = Time.time + 4f;
            bool hit = false;
            float hitTime = -1f;
            Vector3 hitPos = Vector3.zero;
            while (Time.time < end)
            {
                float x = ((Vector3)Get(c, "BlockPosition")).x;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                if (!hit && GetInt(c, "Hits") >= 1) { hit = true; hitTime = Time.time; }
                // The knockback is a 0.22 s slide: measure where it left the player once it has finished.
                if (hit && hitPos == Vector3.zero && Time.time >= hitTime + 0.3f) hitPos = player.transform.position;
                yield return null;
            }
            Assert.Less(minX, 398.5f, "travels to one end");
            Assert.Greater(maxX, 401.5f, "and back to the other");
            Assert.IsTrue(hit, "crushes the player on the rail");
            Assert.LessOrEqual(h.CurrentHealth, before - 15f + 0.001f);
            Assert.Greater(Mathf.Abs(hitPos.x - 400f), 0.5f, "knocked back along the rail");
        }

        [UnityTest]
        public IEnumerator SlidingBarrier_KnockbackIsStepped_AndNeverPushesOffAnEdge()
        {
            // A 4 x 6 m bridge 50 m up (the arena floor is far below, out of reach of the ground probe).
            var bridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(bridge, _scene);
            bridge.name = "Bridge";
            bridge.transform.position = new Vector3(900f, 49.9f, 0f);
            bridge.transform.localScale = new Vector3(4f, 0.2f, 6f); // x 898..902, top at y 50
            Physics.SyncTransforms();
            BakeNavMesh(new Bounds(new Vector3(900f, 50f, 0f), new Vector3(20f, 4f, 20f)));

            var (player, _, h) = SpawnPlayer(new Vector3(901f, 50f, 0f)); // 1 m from the +X edge
            var barrier = Spawn(Hz + "HazardSlidingBarrier.prefab", new Vector3(880f, 50f, 0f));
            var c = barrier.GetComponent("SlidingHazardBarrier");
            ((Behaviour)c).enabled = false; // drive the gate by hand
            foreach (var col in barrier.GetComponentsInChildren<Collider>()) col.enabled = false; // only the shove logic
            yield return null;
            yield return new WaitForSeconds(0.2f); // settle on the bridge
            Assert.AreEqual(2.2f, (float)Get(c, "Knockback"), 0.001f);
            Assert.AreEqual(0.25f, (float)Get(c, "KnockbackStep"), 0.001f);

            Transform block = (Transform)Get(c, "Block");
            MethodInfo crush = c.GetType().GetMethod("Crush", BindingFlags.NonPublic | BindingFlags.Instance);
            Vector2 bc = (Vector2)c.GetType().GetField("blockCenter", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(c);
            Vector3 p = player.transform.position;
            // The gate sweeps from 4 m behind (-X) to just behind the player: the shove points +X, toward the edge.
            Vector3 to = new Vector3(p.x - 0.5f, block.position.y, p.z);
            block.position = to;
            Vector3 centreOffset = block.position - block.TransformPoint(new Vector3(bc.x, 0f, bc.y));
            block.position = to + centreOffset;
            float before = h.CurrentHealth;
            crush.Invoke(c, new object[] { to + centreOffset - Vector3.right * 4f });
            Assert.AreEqual(1, GetInt(c, "Hits"), "the crush lands");
            Assert.Less(h.CurrentHealth, before);
            yield return WaitUntil(() => !(bool)Get(c, "IsPushing"), 1f, "the knockback slide to end");
            float moved = (float)Get(c, "LastKnockbackDistance");
            Assert.GreaterOrEqual(GetInt(c, "EdgeStops"), 1, "the shove stopped at the edge");
            Assert.Less(moved, 2.2f - 0.25f, "the full 2.2 m was not applied");
            Assert.Greater(moved, 0.2f, "it still shoves while there is floor");
            Assert.LessOrEqual(player.transform.position.x, 902f - 0.35f, "the capsule stays on the bridge");

            yield return new WaitForSeconds(0.6f); // gravity has had time to act
            Assert.Greater(player.transform.position.y, 49.5f, "the operative did not fall off the bridge");
            Assert.LessOrEqual(player.transform.position.x, 902f - 0.35f);

            // Away from the edge (shove toward the bridge centre) the stepped knockback runs its full length.
            Place(player, new Vector3(898.6f, 50f, -2.5f));
            yield return null;
            SetField(c, "_nextHit", 0f);
            p = player.transform.position;
            Vector3 railDirZ = Vector3.forward;
            // Rotate the rail so the gate pushes +Z across the 6 m width.
            barrier.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up); // local +X -> world +Z
            to = new Vector3(p.x, block.position.y, p.z - 0.5f);
            block.position = to;
            centreOffset = block.position - block.TransformPoint(new Vector3(bc.x, 0f, bc.y));
            block.position = to + centreOffset;
            crush.Invoke(c, new object[] { to + centreOffset - railDirZ * 4f });
            Assert.AreEqual(2, GetInt(c, "Hits"));
            yield return WaitUntil(() => !(bool)Get(c, "IsPushing"), 1f, "the knockback slide to end");
            Assert.AreEqual(2.2f, (float)Get(c, "LastKnockbackDistance"), 0.15f, "full stepped knockback on open floor");
            Assert.Greater(player.transform.position.y, 49.5f);
        }

        // ------------------------------------------------------------------ floor pad

        [UnityTest]
        public IEnumerator FloorPad_TelegraphsThenShocksForTwentyFourOnce_WithLiveArcsAndSparks()
        {
            var (player, _, h) = SpawnPlayer(new Vector3(500f, 0f, 0f));
            var pad = Spawn(Hz + "HazardFloorPad.prefab", new Vector3(500f, 0f, 0f));
            var c = pad.GetComponent("FloorHazardPad");
            Assert.AreEqual(0.9f, (float)Get(c, "TelegraphTime"), 0.001f);
            Assert.AreEqual(1.5f, (float)Get(c, "ShockTime"), 0.001f);
            Assert.AreEqual(2.4f, (float)Get(c, "IdleTime"), 0.001f);
            Assert.AreEqual(24f, (float)Get(c, "Damage"), 0.001f);
            float before = h.CurrentHealth;
            pad.SendMessage("Trigger");
            yield return null;
            Assert.AreEqual("Telegraph", Get(c, "State").ToString());
            Assert.AreEqual(0, GetInt(c, "ActiveArcs"), "no arcs during the amber telegraph");
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual(before, h.CurrentHealth, 0.001f, "telegraph is harmless");
            yield return WaitUntil(() => Get(c, "State").ToString() == "Shock", 0.6f, "shock");
            yield return null;
            Assert.AreEqual(4, GetInt(c, "ActiveArcs"), "electric arcs dance across the live pad");
            int flickers = GetInt(c, "ArcFlickers");
            var sparks = (ParticleSystem)Get(c, "ShockSparks");
            Assert.IsNotNull(sparks, "spark system");
            Assert.IsTrue(sparks.isPlaying, "sparks spray while live");
            Assert.AreEqual(1, GetInt(c, "HitPulses"), "a crisp shock pulse fires on the hit");
            var arcLines = pad.transform.Find("ElectricArcs").GetComponentsInChildren<LineRenderer>();
            Assert.AreEqual(4, arcLines.Length);
            Assert.IsTrue(arcLines.All(l => l.sharedMaterial != null), "arcs use the electric arc material");
            Vector3 first = arcLines[0].GetPosition(arcLines[0].positionCount / 2);
            yield return new WaitForSeconds(0.4f);
            Assert.Greater(GetInt(c, "ArcFlickers"), flickers + 2, "the arcs crackle (re-shape) while live");
            Assert.Greater(sparks.particleCount, 0, "sparks in the air");
            Assert.AreNotEqual(first, arcLines[0].GetPosition(arcLines[0].positionCount / 2), "jagged arc moved");
            yield return new WaitForSeconds(0.7f);
            Assert.AreEqual(before - 24f, h.CurrentHealth, 0.001f, "24 damage, once per shock");
            Assert.AreEqual(1, GetInt(c, "Hits"));
            yield return WaitUntil(() => Get(c, "State").ToString() == "Idle", 1f, "rest");
            Assert.AreEqual(0, GetInt(c, "ActiveArcs"), "arcs go dark when the shock ends");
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

        // ------------------------------------------------------------------ partner tether

        [UnityTest]
        public IEnumerator PartnerTether_IsSoftTranslucentMist_FadedEnds_TintedByTier()
        {
            var partner = Spawn(PartnerPath, new Vector3(700f, 0f, 0f));
            ((Behaviour)partner.GetComponent("PartnerAutoAttack")).enabled = false;
            var op = new GameObject("Operative");
            SceneManager.MoveGameObjectToScene(op, _scene);
            op.transform.position = new Vector3(702.5f, 0f, 1f);
            var follower = partner.GetComponent("PartnerFollower");
            follower.GetType().GetMethod("SetFollowTarget").Invoke(follower, new object[] { op.transform });
            Transform tetherT = partner.transform.Find("BondTether");
            var tether = tetherT.GetComponent("PartnerBondTether");
            var line = tetherT.GetComponent<LineRenderer>();
            yield return new WaitForSeconds(0.6f);

            Assert.IsTrue(line.enabled);
            Assert.GreaterOrEqual(GetInt(tether, "StrandCount"), 3, "core strand + misty strands");
            Material mat = line.sharedMaterial;
            Assert.IsNotNull(mat);
            Assert.AreEqual(1f, mat.GetFloat("_Surface"), "transparent (alpha-blended) material, not an opaque cable");
            var motes = (ParticleSystem)Get(tether, "Motes");
            Assert.IsNotNull(motes, "drifting mist motes");
            Assert.Greater(motes.particleCount, 0, "motes flow along the tether");

            var strands = tetherT.GetComponentsInChildren<LineRenderer>().ToList();
            foreach (string tier in new[] { "High", "Balanced", "Low" })
            {
                tether.GetType().GetMethod("SetBondTier").Invoke(tether, new object[] { tier == "High" ? 85 : tier == "Low" ? 20 : 50 });
                yield return null;
                yield return null;
                float a = (float)Get(tether, "CurrentAlpha");
                Assert.That(a, Is.InRange(0.14f - 0.001f, 0.32f + 0.001f), tier + " core alpha stays soft");
                foreach (var l in strands.Where(l => l.enabled))
                {
                    GradientAlphaKey[] keys = l.colorGradient.alphaKeys;
                    Assert.AreEqual(0f, keys.First().alpha, 0.001f, l.name + " fades to 0 at the operative end");
                    Assert.AreEqual(0f, keys.Last().alpha, 0.001f, l.name + " fades to 0 at the partner end");
                    Assert.LessOrEqual(keys.Max(k => k.alpha), 0.32f + 0.001f, l.name + " is low-alpha");
                    Color mid = l.colorGradient.Evaluate(0.5f);
                    Assert.LessOrEqual(Mathf.Max(mid.r, mid.g, mid.b), 1f, "no HDR neon");
                }
            }
            Color high, low;
            tether.GetType().GetMethod("SetBondTier").Invoke(tether, new object[] { 85 }); yield return null; yield return null;
            high = line.colorGradient.Evaluate(0.5f);
            tether.GetType().GetMethod("SetBondTier").Invoke(tether, new object[] { 20 }); yield return null; yield return null;
            low = line.colorGradient.Evaluate(0.5f);
            Assert.Greater(high.g + high.r, low.g + low.r, "tinted by tier: High is warmer and brighter than Low");
        }
    }
}
