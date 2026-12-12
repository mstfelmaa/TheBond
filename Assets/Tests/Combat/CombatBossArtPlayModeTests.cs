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
    /// Art wiring for the PR #63 boss and hazard models: every renderer has a real (non-pink) material,
    /// the worm's Head/Jaws lunge and snap on eruption, the spider's six leg pivots skitter while it moves
    /// and tuck mid-leap, the replica wears the Dark Mirror materials, the laser beam leaves the emitter Head,
    /// the barricade chunks scatter and hide on break, and the sliding barrier drives its Gate.
    /// </summary>
    public class CombatBossArtPlayModeTests
    {
        const string En = "Assets/Prefabs/Enemies/";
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

        GameObject Spawn(string path, Vector3 at)
        {
            var go = Object.Instantiate(Load<GameObject>(path), at, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        static object Get(object o, string prop) => o.GetType().GetProperty(prop).GetValue(o);
        static int GetInt(object o, string prop) => (int)Get(o, prop);
        static void SetField(object o, string field, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) { f.SetValue(o, value); return; }
            }
            Assert.Fail(field + " missing");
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

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("BossArt_" + Guid.NewGuid().ToString("N"));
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
                if (n.StartsWith("PRJ_") || n.StartsWith("FX_") || n.StartsWith("VFX_") || n.StartsWith("CombatSfx_") || n.StartsWith("Loot") || n.StartsWith("Telegraph"))
                    Object.Destroy(root.gameObject);
            }
            yield return null;
        }

        [Test]
        public void BossAndHazardPrefabs_UseArtModels_WithNoMissingOrPinkMaterials()
        {
            var models = new (string prefab, string model)[]
            {
                (En + "BossSandWorm.prefab", "Model/WormRig/CHR_Boss_SandWorm"),
                (En + "BossCyberSpider.prefab", "Model/SpiderRig/CHR_Boss_CyberSpider"),
                (En + "BossReplica.prefab", "Model/CHR_Anim_Operative"),
                (En + "BossMecha.prefab", "Model/CHR_HeavyMech"),
                (Hz + "HazardSweepingLaser.prefab", "Model/ENV_LaserEmitter_1x2"),
                (Hz + "HazardDestructibleCover.prefab", "Visual/ENV_DestructibleBarricade_4x2"),
                (Hz + "HazardSlidingBarrier.prefab", "Model/ENV_SlidingBarrier_A"),
            };
            foreach (var (prefab, model) in models)
                Assert.IsNotNull(Load<GameObject>(prefab).transform.Find(model), prefab + " mounts " + model);

            var all = new[] { "BossSandWorm", "BossCyberSpider", "BossReplica", "BossMecha", "BossDuoPhysical", "BossDuoDigital" }.Select(n => En + n + ".prefab")
                .Concat(new[] { "HazardSweepingLaser", "HazardDestructibleCover", "HazardSlidingBarrier", "HazardFloorPad" }.Select(n => Hz + n + ".prefab"));
            foreach (string path in all)
                foreach (var r in Load<GameObject>(path).GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, $"{path}: {r.name} has a missing material");
                        Assert.IsNotNull(m.shader, $"{path}: {m.name} has no shader");
                        Assert.IsTrue(m.shader.isSupported && !m.shader.name.Contains("InternalError"), $"{path}: {m.name} renders pink ({m.shader.name})");
                    }
        }

        [Test]
        public void Replica_WearsDarkMirrorMaterials()
        {
            var smr = Load<GameObject>(En + "BossReplica.prefab").GetComponentInChildren<SkinnedMeshRenderer>();
            var src = Load<GameObject>("Assets/Models/Characters/Animated/CHR_Anim_Operative.fbx").GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials;
            var mats = smr.sharedMaterials;
            for (int i = 0; i < src.Length; i++)
            {
                string slot = src[i].name;
                string want = slot.Contains("Coat") ? "M_Boss_Replica_Coat" : slot.Contains("Gear") || slot.Contains("Undersuit") ? "M_Boss_Replica_Gear" : slot.Contains("Trim") ? "M_Boss_Replica_Accent" : null;
                if (want != null) Assert.AreEqual(want, mats[i].name, "slot " + slot);
            }
        }

        [UnityTest]
        public IEnumerator SandWorm_HeadLungesAndJawsSnapOnEruption()
        {
            var player = Spawn(PlayerPath, new Vector3(100f, 0f, 0f));
            player.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            player.GetComponent<Health>().IncreaseMaxHealth(2000f);
            var boss = Spawn(En + "BossSandWorm.prefab", new Vector3(106f, 0f, 0f));
            var worm = boss.GetComponent("BossSandWorm");
            SetField(worm, "chaseTime", 0.3f);
            var head = (Transform)Get(worm, "Head");
            var jaws = (Transform)Get(worm, "Jaws");
            Assert.IsNotNull(head); Assert.IsNotNull(jaws);
            Assert.IsTrue(jaws.IsChildOf(head), "Jaws hang from the Head");
            Quaternion headRest = head.localRotation, jawRest = jaws.localRotation;

            yield return WaitUntil(() => GetInt(worm, "Eruptions") >= 1, 5f, "eruption");
            Assert.GreaterOrEqual(GetInt(worm, "HeadLunges"), 1);
            float maxLunge = 0f, maxJaw = 0f, headAngle = 0f, jawAngle = 0f;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                maxLunge = Mathf.Max(maxLunge, (float)Get(worm, "Lunge01"));
                maxJaw = Mathf.Max(maxJaw, (float)Get(worm, "JawOpen01"));
                headAngle = Mathf.Max(headAngle, Quaternion.Angle(headRest, head.localRotation));
                jawAngle = Mathf.Max(jawAngle, Quaternion.Angle(jawRest, jaws.localRotation));
                yield return null;
            }
            Assert.Greater(maxLunge, 0.5f, "head lunges");
            Assert.Greater(maxJaw, 0.5f, "jaws open");
            Assert.Greater(headAngle, 10f, "head pivot rotates");
            Assert.Greater(jawAngle, 10f, "jaw pivot rotates");
            yield return new WaitForSeconds(0.4f);
            Assert.Less(Quaternion.Angle(headRest, head.localRotation), 2f, "head settles back");
        }

        [UnityTest]
        public IEnumerator CyberSpider_LegsSkitterWhileMoving_AndTuckMidLeap()
        {
            var player = Spawn(PlayerPath, new Vector3(200f, 0f, 0f));
            player.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            player.GetComponent<Health>().IncreaseMaxHealth(2000f);
            var boss = Spawn(En + "BossCyberSpider.prefab", new Vector3(207f, 0f, 0f));
            var spider = boss.GetComponent("BossCyberSpider");
            var legs = (Transform[])Get(spider, "Legs");
            Assert.AreEqual(6, legs.Length, "six leg pivots");
            CollectionAssert.AreEquivalent(new[] { "Leg_L1", "Leg_L2", "Leg_L3", "Leg_R1", "Leg_R2", "Leg_R3" }, legs.Select(l => l.name).ToArray());
            var rest = legs.Select(l => l.localRotation).ToArray();

            float gait0 = (float)Get(spider, "GaitPhase");
            float maxSwing = 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                for (int i = 0; i < legs.Length; i++) maxSwing = Mathf.Max(maxSwing, Quaternion.Angle(rest[i], legs[i].localRotation));
                yield return null;
            }
            Assert.Greater((float)Get(spider, "GaitPhase"), gait0 + 1f, "gait advances while it scurries");
            Assert.Greater(maxSwing, 4f, "legs swing");

            SetField(spider, "attackInterval", 0.4f);
            SetField(spider, "_nextIsLeap", true);
            float maxTuck = 0f;
            float end = Time.time + 5f;
            while (GetInt(spider, "Leaps") < 1 && Time.time < end)
            {
                maxTuck = Mathf.Max(maxTuck, (float)Get(spider, "LegTuck01"));
                yield return null;
            }
            Assert.GreaterOrEqual(GetInt(spider, "Leaps"), 1, "leap slam");
            Assert.Greater(maxTuck, 0.5f, "legs tuck mid-leap");
        }

        [UnityTest]
        public IEnumerator Laser_BeamLeavesEmitterHeadLens_AndHeadTurnsWithSweep()
        {
            var laser = Spawn(Hz + "HazardSweepingLaser.prefab", new Vector3(300f, 0f, 0f));
            var c = laser.GetComponent("SweepingLaserHazard");
            SetField(c, "sweepPeriod", 1f);
            var head = (Transform)Get(c, "Emitter");
            Assert.IsNotNull(head);
            Assert.AreEqual("Head", head.name);
            Quaternion rest = head.localRotation;
            float maxTurn = 0f;
            for (int i = 0; i < 25; i++)
            {
                yield return new WaitForSeconds(0.04f);
                var start = (Vector3)Get(c, "BeamStart");
                Assert.Less(Vector3.Distance(start, head.position), 0.8f, "beam starts at the lens");
                Vector3 dir = (Vector3)Get(c, "BeamEnd") - start; dir.y = 0f;
                Vector3 fwd = head.forward; fwd.y = 0f;
                Assert.Less(Vector3.Angle(dir, fwd), 2f, "beam fires along the Head's +Z");
                maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(rest, head.localRotation));
            }
            Assert.Greater(maxTurn, 20f, "the head turns with the sweep");
        }

        [UnityTest]
        public IEnumerator Barricade_ChunksScatterAndHide_WeakPointsHideOnBreak()
        {
            var cover = Spawn(Hz + "HazardDestructibleCover.prefab", new Vector3(400f, 0f, 0f));
            var c = cover.GetComponent("DestructibleCover");
            var chunks = (Transform[])Get(c, "Chunks");
            CollectionAssert.AreEquivalent(new[] { "Chunk_L", "Chunk_M", "Chunk_R" }, chunks.Select(t => t.name).ToArray());
            var weak = cover.GetComponentsInChildren<Transform>(true).First(t => t.name == "WeakPoints").gameObject;
            var start = chunks.Select(t => t.position).ToArray();
            yield return null;
            cover.GetComponent<Health>().TryDamage(50f, DamageDomain.Physical);
            yield return null;
            Assert.AreEqual(3, GetInt(c, "ChunksScattered"));
            Assert.IsFalse(weak.activeSelf, "weak points hidden on break");
            yield return new WaitForSeconds(0.35f);
            for (int i = 0; i < chunks.Length; i++)
                Assert.Greater(Vector3.Distance(start[i], chunks[i].position), 0.5f, chunks[i].name + " flies off");
            yield return new WaitForSeconds(1.0f);
            Assert.IsTrue(cover == null || chunks.All(t => t == null || !t.gameObject.activeSelf), "chunks hidden before removal");
        }

        [UnityTest]
        public IEnumerator SlidingBarrier_DrivesGateAlongRail()
        {
            var barrier = Spawn(Hz + "HazardSlidingBarrier.prefab", new Vector3(500f, 0f, 0f));
            var c = barrier.GetComponent("SlidingHazardBarrier");
            var gate = (Transform)Get(c, "Block");
            Assert.AreEqual("Gate", gate.name);
            float y0 = gate.position.y, z0 = gate.position.z;
            float minX = float.MaxValue, maxX = float.MinValue;
            for (float t = 0f; t < 3.4f; t += Time.deltaTime)
            {
                minX = Mathf.Min(minX, gate.position.x); maxX = Mathf.Max(maxX, gate.position.x);
                Assert.AreEqual(y0, gate.position.y, 0.001f, "stays on the rail");
                Assert.AreEqual(z0, gate.position.z, 0.001f, "moves only along X");
                yield return null;
            }
            Assert.Less(minX, 498.2f); Assert.Greater(maxX, 501.8f);
        }
    }
}
