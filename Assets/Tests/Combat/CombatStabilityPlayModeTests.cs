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
    /// Playtest stability fixes: the sand worm is knockback-immune and rooted to its emerge anchor while surfaced;
    /// BossSafeMove refuses destinations over void gaps and keeps a 0.65 m NavMesh edge margin; walking bosses and
    /// enemies recover from falling / drifting off the map; the digital partner phase-warps back beside the
    /// operative when distant or snagged; the sliding barrier's knockback is a smooth 0.22 s slide that still
    /// never pushes the player off a bridge. COMBAT scripts live in Assembly-CSharp, so they are reached by reflection.
    /// </summary>
    public class CombatStabilityPlayModeTests
    {
        const string En = "Assets/Prefabs/Enemies/";
        const string Hz = "Assets/Prefabs/Combat/Hazards/";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";

        Scene _scene;
        NavMeshDataInstance _navMesh;

        static Type T(string name) => Type.GetType(name + ", Assembly-CSharp");

        static T0 Load<T0>(string path) where T0 : Object
        {
#if UNITY_EDITOR
            var a = AssetDatabase.LoadAssetAtPath<T0>(path);
            Assert.IsNotNull(a, path);
            return a;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        GameObject Spawn(string path, Vector3 at)
        {
            var go = Object.Instantiate(Load<GameObject>(path), at, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        static object Get(object o, string prop)
        {
            var p = o.GetType().GetProperty(prop, BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(p, o.GetType().Name + "." + prop);
            return p.GetValue(o);
        }
        static bool B(object o, string prop) => (bool)Get(o, prop);
        static float F(object o, string prop) => Convert.ToSingle(Get(o, prop));
        static int I(object o, string prop) => (int)Get(o, prop);
        static void SetField(object o, string field, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(field, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) { f.SetValue(o, value); return; }
            }
            Assert.Fail(o.GetType().Name + "." + field + " missing");
        }
        static object Field(object o, string field)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(field, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) return f.GetValue(o);
            }
            Assert.Fail(o.GetType().Name + "." + field + " missing");
            return null;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static IEnumerator WaitUntil(Func<bool> cond, float timeout, string what)
        {
            float end = Time.time + timeout;
            while (!cond())
            {
                if (Time.time > end) Assert.Fail("timed out waiting for " + what);
                yield return null;
            }
        }

        GameObject Box(string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            return go;
        }

        void BakeNavMesh(Bounds bounds)
        {
            Physics.SyncTransforms();
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero, Quaternion.identity);
            if (_navMesh.valid) NavMesh.RemoveNavMeshData(_navMesh);
            _navMesh = NavMesh.AddNavMeshData(data);
        }

        (GameObject go, Health health) SpawnPlayer(Vector3 at)
        {
            var p = Spawn(PlayerPath, at);
            p.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            var h = p.GetComponent<Health>();
            h.IncreaseMaxHealth(5000f);
            return (p, h);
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
            _scene = SceneManager.CreateScene("Stability_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded && !sc.name.StartsWith("InitTestScene")) others.Add(sc);
            }
            foreach (Scene sc in others) yield return SceneManager.UnloadSceneAsync(sc);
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
                if (n.StartsWith("PRJ_") || n.StartsWith("PlayerProjectile") || n.StartsWith("FX_") || n.StartsWith("VFX_") || n.StartsWith("CombatSfx_") || n.StartsWith("Loot") || n.StartsWith("Telegraph"))
                    Object.Destroy(root.gameObject);
            }
            yield return null;
        }

        // ------------------------------------------------------------------ sand worm

        [UnityTest]
        public IEnumerator SandWorm_IsKnockbackImmune_SurfacedWormStaysOnItsEmergeAnchor()
        {
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(4000f, 0.2f, 4000f));
            Physics.SyncTransforms();
            var boss = Spawn(En + "BossSandWorm.prefab", new Vector3(50f, 0f, 50f));
            var worm = boss.GetComponent("BossSandWorm");
            Assert.IsTrue(B(worm, "IsKnockbackImmune"), "IsKnockbackImmune");
            yield return null;

            // Hold the worm in a surfaced state (Recover) so nothing of its own moves it.
            SetField(worm, "recoverTime", 100f);
            Type state = worm.GetType().GetNestedType("S", BindingFlags.NonPublic);
            worm.GetType().GetMethod("Enter", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(worm, new[] { Enum.Parse(state, "Recover") });
            yield return null;
            Assert.IsTrue(B(worm, "IsAnchored"));
            Vector3 anchor = (Vector3)Get(worm, "EmergeAnchor");
            Vector3 start = boss.transform.position;
            Assert.Less(Flat(anchor, start), 0.01f, "anchored where it surfaced");

            // 1) A Concussion-Blast style skill slide.
            PlayerKnockback.Apply(boss.transform, Vector3.right, 3.2f, 0.22f);
            // 2) A dynamic rigidbody shove (explosion impulse / collision).
            var body = boss.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.linearVelocity = new Vector3(12f, 0f, -9f);
            for (int i = 0; i < 20; i++)
            {
                // 3) An instant positional shove every few frames (e.g. Last Stand pulse).
                if (i % 5 == 0) boss.transform.position += new Vector3(-2f, 0f, 1.5f);
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.Less(Flat(boss.transform.position, start), 0.05f, "frame " + i + ": the worm never slides off its anchor");
            }
            Assert.IsNull(boss.GetComponent<PlayerKnockback>(), "the skill slide was cancelled");
            Assert.Less(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude, 0.01f, "external horizontal velocity zeroed");
            Assert.Greater(I(worm, "PushesCancelled"), 0);

            // While paused (stagger), the anchor still holds.
            ((Behaviour)worm).enabled = false;
            yield return null;
            boss.transform.position += new Vector3(3f, 0f, 0f);
            yield return null;
            yield return null;
            Assert.Less(Flat(boss.transform.position, start), 0.05f, "a paused (staggered) worm is still rooted");
            Object.Destroy(body);
        }

        // ------------------------------------------------------------------ BossSafeMove

        static bool TryResolve(Transform self, Vector3 from, Vector3 to, float minFraction, out Vector3 result)
        {
            var m = T("TheBond.Enemies.BossSafeMove").GetMethod("TryResolve", BindingFlags.Public | BindingFlags.Static);
            var args = new object[] { self, from, to, 0.6f, minFraction, null };
            bool ok = (bool)m.Invoke(null, args);
            result = (Vector3)args[5];
            return ok;
        }

        [UnityTest]
        public IEnumerator SafeMove_RejectsVoidGaps_AndKeepsAnEdgeMargin()
        {
            // Two 10 x 10 m platforms with a 3 m void gap between them, plus a floor tile whose collider is
            // removed after the bake (NavMesh says "walkable", but there is no floor: a void).
            Box("PlatformA", new Vector3(200f, -0.5f, 0f), new Vector3(10f, 1f, 10f));   // x 195..205
            Box("PlatformB", new Vector3(213f, -0.5f, 0f), new Vector3(10f, 1f, 10f));   // x 208..218
            var ghost = Box("GhostTile", new Vector3(200f, -0.5f, 9f), new Vector3(10f, 1f, 8f)); // z 5..13
            BakeNavMesh(new Bounds(new Vector3(206f, 0f, 3f), new Vector3(30f, 6f, 30f)));
            ghost.GetComponent<Collider>().enabled = false;
            Physics.SyncTransforms();
            var self = new GameObject("Mover").transform;
            SceneManager.MoveGameObjectToScene(self.gameObject, _scene);
            yield return null;

            // Across the gap: clipped at platform A's edge, far short of the dash -> rejected.
            Assert.IsFalse(TryResolve(self, new Vector3(203f, 0f, 0f), new Vector3(209.5f, 0f, 0f), 0.6f, out _), "no dash over the void gap");
            // Toward the edge: allowed, but the end stays >= 0.65 m inside the NavMesh edge and over real floor.
            Assert.IsTrue(TryResolve(self, new Vector3(200f, 0f, 0f), new Vector3(205.5f, 0f, 0f), 0f, out Vector3 end), "a short move toward the edge is fine");
            Assert.LessOrEqual(end.x, 205f - 0.65f, "keeps the inward safety margin: " + end);
            Assert.IsTrue(NavMesh.FindClosestEdge(end, out NavMeshHit edge, NavMesh.AllAreas));
            Assert.GreaterOrEqual(edge.distance, 0.6f, "at least ~0.65 m from the NavMesh edge");
            // Onto the NavMesh-only ghost tile (no collider): rejected by the ground check even though it is on the mesh.
            Vector3 ghostPoint = new Vector3(200f, 0f, 9f);
            Assert.IsTrue(NavMesh.SamplePosition(ghostPoint, out _, 0.6f, NavMesh.AllAreas), "fixture: the ghost tile is on the NavMesh");
            Assert.IsFalse(TryResolve(self, new Vector3(200f, 0f, 1f), ghostPoint, 0.6f, out Vector3 ghostEnd), "no floor under the end point -> rejected: " + ghostEnd);
        }

        // ------------------------------------------------------------------ off-map recovery

        [UnityTest]
        public IEnumerator TwinVanguard_And_EnemyPursuer_RecoverFromFallingBelowTheMap()
        {
            Box("Walkway", new Vector3(300f, -0.5f, 0f), new Vector3(20f, 1f, 20f)); // x 290..310
            BakeNavMesh(new Bounds(new Vector3(300f, 0f, 0f), new Vector3(30f, 6f, 30f)));
            Box("PlainFloor", new Vector3(360f, -0.5f, 0f), new Vector3(20f, 1f, 20f)); // no NavMesh: built-in steering
            Physics.SyncTransforms();
            var twin = Spawn(En + "BossDuoPhysical.prefab", new Vector3(300f, 0f, 0f));
            var vanguard = twin.GetComponent("BossTwinVanguard");
            var evade = twin.GetComponent("BossEvade");
            if (evade != null) ((Behaviour)evade).enabled = false; // only the twin's own watchdog is under test
            var grunt = Spawn(En + "PhysicalEnemy.prefab", new Vector3(360f, 0f, 0f));
            var pursuer = grunt.GetComponent("EnemyPursuer");
            ((Behaviour)pursuer).enabled = true;
            yield return new WaitForSeconds(0.3f); // both record a grounded safe position

            twin.transform.position = new Vector3(300f, -1.6f, 0f);
            grunt.transform.position = new Vector3(360f, -1.6f, 0f);
            yield return null;
            yield return null;
            Assert.Greater(twin.transform.position.y, -0.6f, "the twin is back on the walkway: " + twin.transform.position);
            Assert.Less(Flat(twin.transform.position, new Vector3(300f, 0f, 0f)), 3f);
            Assert.GreaterOrEqual(I(vanguard, "OffMapRecoveries"), 1);
            Assert.Greater(grunt.transform.position.y, -0.6f, "the enemy is back on the floor: " + grunt.transform.position);
            Assert.Less(Flat(grunt.transform.position, new Vector3(360f, 0f, 0f)), 1f, "at its last safe position");
            Assert.GreaterOrEqual(I(pursuer, "OffMapRecoveries"), 1);

            // Drifting off the edge (no NavMesh, no floor under it) also recovers.
            yield return new WaitForSeconds(0.2f);
            twin.transform.position = new Vector3(320f, 0f, 0f);
            yield return new WaitForSeconds(0.25f);
            Assert.LessOrEqual(twin.transform.position.x, 310f, "pulled back onto the walkway: " + twin.transform.position);
            Assert.GreaterOrEqual(I(vanguard, "OffMapRecoveries"), 2);
        }

        [UnityTest]
        public IEnumerator TwinVanguard_FlankingNeverWalksOffTheWalkway()
        {
            // A 4 m wide walkway (z -2..2); the flank goal (5.5 m from the player, opposite the other twin) is over the void.
            Box("Walkway", new Vector3(400f, -0.5f, 0f), new Vector3(30f, 1f, 4f));
            BakeNavMesh(new Bounds(new Vector3(400f, 0f, 0f), new Vector3(40f, 6f, 12f)));
            var (player, _) = SpawnPlayer(new Vector3(400f, 0f, 0f));
            // Twins side by side across the walkway: "opposite the other twin" points straight out over the void.
            var a = Spawn(En + "BossDuoPhysical.prefab", new Vector3(400.5f, 0f, -1.2f));
            var b = Spawn(En + "BossDuoPhysical.prefab", new Vector3(399.5f, 0f, 1.2f));
            var va = a.GetComponent("BossTwinVanguard");
            var vb = b.GetComponent("BossTwinVanguard");
            va.GetType().GetMethod("SetTwin").Invoke(va, new object[] { vb });
            foreach (var go in new[] { a, b })
            {
                SetField(go.GetComponent("BossTwinVanguard"), "burstInterval", 1000f);
                SetField(go.GetComponent("BossTwinVanguard"), "crossfireInterval", 1000f);
                var ev = go.GetComponent("BossEvade");
                if (ev != null) ((Behaviour)ev).enabled = false;
            }
            float end = Time.time + 3f;
            bool clipped = false, goalOverVoid = false;
            while (Time.time < end)
            {
                foreach (var go in new[] { a, b })
                {
                    var v = go.GetComponent("BossTwinVanguard");
                    Assert.LessOrEqual(Mathf.Abs(go.transform.position.z), 2f - 0.3f, go.name + " stays on the walkway: " + go.transform.position);
                    Assert.Greater(go.transform.position.y, -0.5f);
                    clipped |= B(v, "SafeGoalClipped");
                    goalOverVoid |= Mathf.Abs(((Vector3)Get(v, "FlankGoal")).z) > 2f;
                }
                yield return null;
            }
            if (goalOverVoid) Assert.IsTrue(clipped, "the flank goal over the void was cut short");
            Assert.IsTrue(goalOverVoid, "fixture: the pincer wanted to flank out over the void");
            Object.Destroy(player);
        }

        // ------------------------------------------------------------------ partner phase-back

        (GameObject partner, Component follower, Transform op) SpawnPartner(Vector3 at, Vector3 opAt)
        {
            var partner = Spawn(PartnerPath, at);
            ((Behaviour)partner.GetComponent("PartnerAutoAttack")).enabled = false;
            var op = new GameObject("Operative");
            SceneManager.MoveGameObjectToScene(op, _scene);
            op.transform.position = opAt;
            var follower = partner.GetComponent("PartnerFollower");
            follower.GetType().GetMethod("SetFollowTarget").Invoke(follower, new object[] { op.transform });
            return (partner, follower, op.transform);
        }

        [UnityTest]
        public IEnumerator Partner_PhaseWarpsBesideOperative_WhenDistant_WithCooldown()
        {
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(4000f, 0.2f, 4000f));
            var (partner, follower, op) = SpawnPartner(new Vector3(600f, 0f, 0f), new Vector3(602f, 0f, 0f));
            Assert.AreEqual(8.5f, F(follower, "PhaseWarpDistance"), 0.001f);
            Assert.AreEqual(2f, F(follower, "PhaseWarpCooldown"), 0.001f);
            SetField(follower, "teleportDistance", 0f); // isolate the phase-warp from the old 18 m hard snap
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(0, I(follower, "PhaseWarps"), "no warp while close");

            op.position = new Vector3(614f, 0f, 0f); // 12 m+ away in one frame
            yield return WaitUntil(() => I(follower, "PhaseWarps") >= 1, 0.3f, "distant phase-warp");
            Assert.AreEqual("Distant", (string)Get(follower, "LastPhaseReason"));
            Assert.AreEqual(2.2f, Flat(partner.transform.position, op.position), 0.35f, "lands on a clear orbit point beside the operative");
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name == "FX_PartnerPhaseFlash" || t.name == "FX_ExpandingRing"), "cyan phase cue");

            // Cooldown: a second jump right away does not warp again within 2 s.
            float first = F(follower, "LastPhaseTime");
            // Slow the partner so it cannot close the gap itself: only the (cooled-down) phase-warp can.
            SetField(follower, "catchUpSpeed", 0.5f);
            SetField(follower, "moveSpeed", 0.5f);
            op.position = new Vector3(640f, 0f, 0f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(1, I(follower, "PhaseWarps"), "2 s cooldown: no jitter");
            yield return WaitUntil(() => I(follower, "PhaseWarps") >= 2, 2.5f, "second warp after the cooldown");
            Assert.GreaterOrEqual(F(follower, "LastPhaseTime") - first, 2f - 0.02f);
        }

        [UnityTest]
        public IEnumerator Partner_SnaggedBehindAWall_PhasesBackToTheOperativeSide()
        {
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(4000f, 0.2f, 4000f));
            Box("Pillar", new Vector3(702f, 2f, 0f), new Vector3(0.4f, 4f, 40f)); // a long wall between them
            Physics.SyncTransforms();
            var (partner, follower, op) = SpawnPartner(new Vector3(700f, 0f, 0f), new Vector3(706f, 0f, 0f));
            SetField(follower, "orbitAngularSpeed", 0f); // a still anchor: head-on into the wall
            SetField(follower, "_currentAngularSpeed", 0f);
            yield return WaitUntil(() => I(follower, "PhaseWarps") >= 1, 3.5f, "stuck phase-warp");
            Assert.AreEqual("Stuck", (string)Get(follower, "LastPhaseReason"));
            Assert.Greater(partner.transform.position.x, 702.3f, "now on the operative's side of the wall: " + partner.transform.position);
            Assert.AreEqual(2.2f, Flat(partner.transform.position, op.position), 0.35f);
            var hits = Physics.OverlapSphere(partner.transform.position + Vector3.up, 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(c => !c.transform.IsChildOf(partner.transform) && c.name != "Floor");
            Assert.IsFalse(hits.Any(), "not inside a wall");
        }

        // ------------------------------------------------------------------ sliding barrier

        (Component c, MethodInfo crush, Transform block, Vector2 bc) ManualBarrier(Vector3 at)
        {
            var barrier = Spawn(Hz + "HazardSlidingBarrier.prefab", at);
            var c = barrier.GetComponent("SlidingHazardBarrier");
            ((Behaviour)c).enabled = false; // drive the gate by hand
            foreach (var col in barrier.GetComponentsInChildren<Collider>()) col.enabled = false; // only the shove logic
            return (c, c.GetType().GetMethod("Crush", BindingFlags.NonPublic | BindingFlags.Instance), (Transform)Get(c, "Block"), (Vector2)Field(c, "blockCenter"));
        }

        static void CrushToward(Component c, MethodInfo crush, Transform block, Vector2 bc, Vector3 playerPos, Vector3 dir)
        {
            Vector3 to = new Vector3(playerPos.x, block.position.y, playerPos.z) - dir * 0.5f;
            block.position = to;
            Vector3 centreOffset = block.position - block.TransformPoint(new Vector3(bc.x, 0f, bc.y));
            block.position = to + centreOffset;
            crush.Invoke(c, new object[] { to + centreOffset - dir * 4f });
        }

        [UnityTest]
        public IEnumerator SlidingBarrier_KnockbackIsASmoothSlide_NotAOneFrameSnap()
        {
            Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(4000f, 0.2f, 4000f));
            BakeNavMesh(new Bounds(new Vector3(800f, 0f, 0f), new Vector3(30f, 4f, 30f)));
            var (player, h) = SpawnPlayer(new Vector3(800f, 0f, 0f));
            var (c, crush, block, bc) = ManualBarrier(new Vector3(780f, 0f, 0f));
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(0.22f, F(c, "KnockbackDuration"), 0.001f);

            Vector3 start = player.transform.position;
            float before = h.CurrentHealth;
            CrushToward(c, crush, block, bc, start, Vector3.right);
            Assert.AreEqual(1, I(c, "Hits"));
            Assert.Less(h.CurrentHealth, before);
            Assert.IsTrue(B(c, "IsPushing"), "a slide is running");
            Assert.Less(Flat(player.transform.position, start), 0.3f, "no one-frame snap");

            // A second contact during the slide does not stack a second push.
            SetField(c, "_nextHit", 0f);
            CrushToward(c, crush, block, bc, player.transform.position, Vector3.right);
            Assert.AreEqual(1, I(c, "Pushes"), "pushCooldown: one slide per target at a time");

            var samples = new List<float>();
            float t0 = Time.time;
            while (B(c, "IsPushing"))
            {
                yield return null;
                samples.Add(Flat(player.transform.position, start));
                if (Time.time - t0 > 1f) Assert.Fail("slide never ended");
            }
            float total = Flat(player.transform.position, start);
            Assert.AreEqual(2.2f, total, 0.15f, "full knockback on open floor");
            Assert.GreaterOrEqual(I(c, "PushFrames"), 2, "moved over several frames");
            Assert.That(F(c, "LastPushDuration"), Is.InRange(0.2f, 0.45f), "~0.22 s slide");
            Assert.IsTrue(samples.Any(s => s > 0.2f && s < total - 0.2f), "intermediate positions mid-slide (eased)");
            for (int i = 1; i < samples.Count; i++) Assert.GreaterOrEqual(samples[i], samples[i - 1] - 0.02f, "monotonic slide");
        }

        [UnityTest]
        public IEnumerator SlidingBarrier_SmoothSlide_StillNeverPushesOffABridge()
        {
            var bridge = Box("Bridge", new Vector3(900f, 49.9f, 0f), new Vector3(4f, 0.2f, 6f)); // x 898..902, top y 50
            BakeNavMesh(new Bounds(new Vector3(900f, 50f, 0f), new Vector3(20f, 4f, 20f)));
            var (player, _) = SpawnPlayer(new Vector3(901f, 50f, 0f)); // 1 m from the +X edge
            var (c, crush, block, bc) = ManualBarrier(new Vector3(880f, 50f, 0f));
            yield return new WaitForSeconds(0.3f);
            CrushToward(c, crush, block, bc, player.transform.position, Vector3.right);
            Assert.AreEqual(1, I(c, "Hits"));
            float maxX = player.transform.position.x;
            yield return WaitUntil(() => { maxX = Mathf.Max(maxX, player.transform.position.x); return !B(c, "IsPushing"); }, 1f, "slide end");
            Assert.GreaterOrEqual(I(c, "EdgeStops"), 1, "the slide stopped at the edge");
            Assert.Less(F(c, "LastKnockbackDistance"), 2.2f - 0.25f);
            Assert.Greater(F(c, "LastKnockbackDistance"), 0.2f, "it still shoves while there is floor");
            Assert.LessOrEqual(maxX, 902f - 0.35f, "never past the edge at any frame");
            yield return new WaitForSeconds(0.6f);
            Assert.Greater(player.transform.position.y, 49.5f, "the operative did not fall off the bridge");
            Object.Destroy(bridge, 0.1f);
        }
    }
}
