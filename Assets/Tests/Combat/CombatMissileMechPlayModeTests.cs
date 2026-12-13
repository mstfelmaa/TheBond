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
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// MissileMechEnemy (four-legged homing missile mech): prefab wiring, diagonal 4-leg gait synced to real travel
    /// (no stepping while standing), 2-missile homing salvo with pod recoil, Dash dodge, the 30 RAM + 1 CPU drop,
    /// and the sliding barrier's swept crush test. Gameplay types live in Assembly-CSharp and are reached by
    /// reflection.
    /// </summary>
    public class CombatMissileMechPlayModeTests
    {
        const string MechPath = "Assets/Prefabs/Enemies/MissileMechEnemy.prefab";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string MissilePath = "Assets/Prefabs/Combat/PRJ_HomingMissile.prefab";
        const string BarrierPath = "Assets/Prefabs/Combat/Hazards/HazardSlidingBarrier.prefab";
        const string FbxPath = "Assets/Models/Characters/MissileMech/CHR_QuadMissileMech.fbx";

        Scene _scene;

        static object Get(object o, string prop) => o.GetType().GetProperty(prop).GetValue(o);
        static int GetInt(object o, string prop) => (int)Get(o, prop);
        static float GetF(object o, string prop) => Convert.ToSingle(Get(o, prop));
        static object Field(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) return f.GetValue(o);
            }
            Assert.Fail(o.GetType().Name + "." + name + " missing"); return null;
        }
        static void SetField(object o, string name, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) { f.SetValue(o, value); return; }
            }
            Assert.Fail(o.GetType().Name + "." + name + " missing");
        }
        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static GameObject Load(string path)
        {
#if UNITY_EDITOR
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(p, path);
            return p;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        GameObject Spawn(string path, Vector3 at)
        {
            var go = Object.Instantiate(Load(path), at, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        (GameObject go, Health health) SpawnPlayer(Vector3 at)
        {
            var p = Spawn(PlayerPath, at);
            p.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            var h = p.GetComponent<Health>();
            h.IncreaseMaxHealth(2000f);
            return (p, h);
        }

        /// <summary>A mech that does not walk or shoot on its own (the test drives it).</summary>
        GameObject StillMech(Vector3 at)
        {
            var mech = Spawn(MechPath, at);
            ((Behaviour)mech.GetComponent("EnemyPursuer")).enabled = false;
            ((Behaviour)mech.GetComponent("MissileLauncherAttack")).enabled = false;
            return mech;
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

        static IEnumerator Drive(GameObject go, Vector3 dir, float speed, float seconds, Action each = null)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                go.transform.position += dir.normalized * speed * Time.deltaTime;
                each?.Invoke();
                yield return null;
            }
        }

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("MissileMech_" + Guid.NewGuid().ToString("N"));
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
                if (n.StartsWith("PRJ_") || n.StartsWith("PlayerProjectile") || n.StartsWith("FX_") || n.StartsWith("VFX_") || n.StartsWith("CombatSfx_") || n.StartsWith("Loot") || n.StartsWith("Telegraph"))
                    Object.Destroy(root.gameObject);
            }
            yield return null;
        }

        // ------------------------------------------------------------------ prefab

        [Test]
        public void MissileMechPrefab_IsWiredToTheQuadMechModelAndHomingMissiles()
        {
            var mech = Load(MechPath);
            var h = mech.GetComponent<Health>();
            Assert.IsNotNull(h);
            Assert.AreEqual(DamageDomain.Physical, h.Domain);
            Assert.AreEqual(190f, h.MaxHealth, 0.001f);

            var pursuer = mech.GetComponent("EnemyPursuer");
            Assert.IsNotNull(pursuer);
            Assert.AreEqual(2.1f, (float)Field(pursuer, "moveSpeed"), 0.001f);
            Assert.AreEqual(7.5f, (float)Field(pursuer, "stoppingDistance"), 0.001f);

            var death = mech.GetComponent("EnemyDeathHandler");
            Assert.AreEqual(30, GetInt(death, "RamAmount"));
            Assert.AreEqual(1, GetInt(death, "CpuCount"));

            Assert.IsNull(mech.GetComponent("EnemyRangedAttack"), "missiles replace the bolt attack");
            var launcher = mech.GetComponent("MissileLauncherAttack");
            Assert.IsNotNull(launcher);
            var missile = (Component)Field(launcher, "missilePrefab");
            Assert.IsNotNull(missile);
#if UNITY_EDITOR
            Assert.AreEqual(MissilePath, AssetDatabase.GetAssetPath(missile.gameObject));
            var tele = (Material)Field(launcher, "telegraphMaterial");
            Assert.IsNotNull(tele);
            Assert.AreEqual("M_Telegraph", tele.name);
#endif
            Assert.AreEqual(2, GetInt(launcher, "MissilesPerSalvo"));
            var left = (Transform)Field(launcher, "leftPod");
            var right = (Transform)Field(launcher, "rightPod");
            Assert.IsNotNull(left); Assert.IsNotNull(right);
            Assert.IsTrue(left.name == "Pod_L" || left.parent.name == "Pod_L", "left launch point sits on Pod_L");
            Assert.IsTrue(right.name == "Pod_R" || right.parent.name == "Pod_R", "right launch point sits on Pod_R");
            Vector3 podOffset = (Vector3)Field(launcher, "podOffset");
            Assert.AreEqual(mech.transform.InverseTransformPoint(right.position).x, podOffset.x, 0.01f, "pod offset matches Pod_R");

            Transform model = mech.transform.Find("Model");
            Assert.IsNotNull(model);
            Assert.IsNotNull(model.GetComponent("QuadMechLegMotion"));
#if UNITY_EDITOR
            Assert.IsTrue(mech.GetComponentsInChildren<MeshFilter>(true).Any(mf => mf.sharedMesh != null && AssetDatabase.GetAssetPath(mf.sharedMesh) == FbxPath),
                "renders CHR_QuadMissileMech");
#endif
            foreach (var leg in new[] { "Leg_FL", "Leg_FR", "Leg_BL", "Leg_BR", "Pod_L", "Pod_R" })
                Assert.IsTrue(model.GetComponentsInChildren<Transform>(true).Any(t => t.name == leg), leg);
            foreach (var r in mech.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) Assert.IsNotNull(m, r.name + " has a material");
        }

        // ------------------------------------------------------------------ gait

        [UnityTest]
        public IEnumerator QuadGait_DiagonalPairsAlternate_SyncedToRealTravel_NoStepsStanding()
        {
            var mech = StillMech(new Vector3(100f, 0f, 0f));
            var gait = mech.transform.Find("Model").GetComponent("QuadMechLegMotion");
            Transform legFL = mech.GetComponentsInChildren<Transform>().First(t => t.name == "Leg_FL");
            Transform chassis = (Transform)Get(gait, "Chassis");
            Quaternion restFL = legFL.localRotation;
            Vector3 restChassis = chassis.localPosition;

            yield return new WaitForSeconds(0.4f);
            int steps0 = GetInt(gait, "Footfalls");
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(0f, GetF(gait, "Speed"), 0.0001f, "standing = zero speed");
            Assert.AreEqual(steps0, GetInt(gait, "Footfalls"), "no steps while idle");
            Assert.Less(Quaternion.Angle(restFL, legFL.localRotation), 0.5f, "legs at rest while idle");

            float stride = GetF(gait, "StrideLength");
            bool sawPairs = false;
            float minY = float.MaxValue, maxY = float.MinValue, maxLegAngle = 0f;
            yield return Drive(mech, Vector3.forward, 2.1f, 2f, () =>
            {
                var swing = (float[])Get(gait, "HipSwing");
                if (Mathf.Abs(swing[0]) > 6f)
                {
                    Assert.AreEqual(swing[0], swing[3], 0.01f, "FL and BR step together");
                    Assert.AreEqual(swing[1], swing[2], 0.01f, "FR and BL step together");
                    Assert.AreEqual(-swing[0], swing[1], 0.01f, "the diagonal pairs alternate");
                    sawPairs = true;
                }
                minY = Mathf.Min(minY, chassis.localPosition.y); maxY = Mathf.Max(maxY, chassis.localPosition.y);
                maxLegAngle = Mathf.Max(maxLegAngle, Quaternion.Angle(restFL, legFL.localRotation));
            });
            float travelled = GetF(gait, "TravelDistance");
            Assert.AreEqual(4.2f, travelled, 0.5f, "gait reads the real travel");
            int steps = GetInt(gait, "Footfalls") - steps0;
            Assert.AreEqual(travelled / (stride * 0.5f), steps, 1.5f, "one footfall per half stride of real travel");
            Assert.IsTrue(sawPairs, "alternating-diagonal gait");
            Assert.Greater(maxLegAngle, 10f, "hips visibly swing");
            Assert.Greater(maxY - minY, 0.02f, "chassis bobs on footfalls");

            // Cadence follows ground speed: same distance per step at half speed.
            int s1 = GetInt(gait, "Footfalls");
            float d1 = GetF(gait, "TravelDistance");
            yield return Drive(mech, Vector3.forward, 1.05f, 2f);
            float slowDist = GetF(gait, "TravelDistance") - d1;
            Assert.AreEqual(2.1f, slowDist, 0.4f);
            Assert.AreEqual(slowDist / (stride * 0.5f), GetInt(gait, "Footfalls") - s1, 1.5f, "half speed = half cadence, feet never slide");

            yield return new WaitForSeconds(0.8f);
            int still = GetInt(gait, "Footfalls");
            yield return new WaitForSeconds(0.8f);
            Assert.AreEqual(still, GetInt(gait, "Footfalls"), "stops stepping when it stops");
            Assert.Less(GetF(gait, "Strength"), 0.05f);
            Assert.Less(Quaternion.Angle(restFL, legFL.localRotation), 1.5f, "legs settle back to rest");
            Assert.Less(Vector3.Distance(restChassis, chassis.localPosition), 0.01f);
        }

        [UnityTest]
        public IEnumerator QuadGait_PursuingTheTarget_StepsWhileWalking_StandsAtStoppingDistance()
        {
            var (player, _) = SpawnPlayer(new Vector3(200f, 0f, 0f));
            var mech = Spawn(MechPath, new Vector3(200f, 0f, 16f));
            ((Behaviour)mech.GetComponent("MissileLauncherAttack")).enabled = false;
            var pursuer = mech.GetComponent("EnemyPursuer");
            pursuer.GetType().GetMethod("SetTarget").Invoke(pursuer, new object[] { player.transform });
            var gait = mech.transform.Find("Model").GetComponent("QuadMechLegMotion");
            yield return WaitUntil(() => GetF(gait, "Speed") > 1.5f, 3f, "walking");
            Assert.AreEqual(2.1f, GetF(gait, "Speed"), 0.35f, "gait reads the 2.1 m/s walk");
            yield return WaitUntil(() => Flat(mech.transform.position, player.transform.position) < 8f, 8f, "closing in");
            yield return new WaitForSeconds(1.2f);
            Assert.AreEqual(7.5f, Flat(mech.transform.position, player.transform.position), 0.6f, "holds at 7.5 m");
            int steps = GetInt(gait, "Footfalls");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(steps, GetInt(gait, "Footfalls"), "no stepping in place while holding");
            Assert.AreEqual(0f, GetF(gait, "Speed"), 0.0001f);
        }

        // ------------------------------------------------------------------ missiles

        [UnityTest]
        public IEnumerator Salvo_TwoHomingMissilesFromBothPods_WithRecoil_HitAStandingPlayer()
        {
            var (player, ph) = SpawnPlayer(new Vector3(300f, 0f, 0f));
            var mech = Spawn(MechPath, new Vector3(300f, 0f, 9f));
            ((Behaviour)mech.GetComponent("EnemyPursuer")).enabled = false;
            var launcher = mech.GetComponent("MissileLauncherAttack");
            launcher.GetType().GetMethod("SetTarget").Invoke(launcher, new object[] { player.transform });
            var gait = mech.transform.Find("Model").GetComponent("QuadMechLegMotion");
            float before = ph.CurrentHealth;

            yield return null;
            Assert.IsTrue((bool)launcher.GetType().GetMethod("BeginTelegraph").Invoke(launcher, null));
            Assert.IsTrue((bool)Get(launcher, "IsTelegraphing"), "red lock-on telegraph first");
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.GetComponent("TelegraphMarker") != null), "lock ring under the player");
            Assert.AreEqual(0, GetInt(launcher, "MissilesFired"), "nothing fires during the telegraph");

            float kickL = 0f, kickR = 0f;
            float end = Time.time + 2f;
            while (Time.time < end && (GetInt(launcher, "MissilesFired") < 2 || kickL <= 0f || kickR <= 0f))
            {
                kickL = Mathf.Max(kickL, GetF(gait, "PodKickL01"));
                kickR = Mathf.Max(kickR, GetF(gait, "PodKickR01"));
                yield return null;
            }
            Assert.AreEqual(1, GetInt(launcher, "SalvosFired"));
            Assert.AreEqual(2, GetInt(launcher, "MissilesFired"), "a 2-missile salvo");
            Assert.AreEqual(2, GetInt(gait, "PodKicks"), "each launch kicks its pod");
            Assert.Greater(kickL, 0.3f, "left pod recoils");
            Assert.Greater(kickR, 0.3f, "right pod recoils");

            var salvo = ((IEnumerable)Get(launcher, "LastSalvo")).Cast<Component>().ToList();
            Assert.AreEqual(2, salvo.Count);
            Transform podL = (Transform)Get(gait, "PodL"), podR = (Transform)Get(gait, "PodR");
            Assert.IsTrue(salvo.Any(m => m != null && Vector3.Distance(m.transform.position, podL.position) < 1.2f) ||
                          salvo.Any(m => m != null && Vector3.Distance(m.transform.position, podR.position) < 1.2f), "missiles leave from the pods");
            foreach (var m in salvo) Assert.AreEqual(player.transform, Get(m, "Target"), "homing on the player");
            var live = salvo.FirstOrDefault(m => m != null);
            if (live != null)
                Assert.Greater((float)Get(live, "FuseRadius"), 0.32f, "the actor fuse reaches past the solid hit collider (no depenetration miss)");

            yield return WaitUntil(() => salvo.All(m => m == null || (bool)Get(m, "IsDone")), 5f, "missiles land");
            Assert.Less(ph.CurrentHealth, before, "homing missiles hit a standing player");
        }

        [UnityTest]
        public IEnumerator Salvo_DashThroughTheMissiles_DodgesCleanly()
        {
            var (player, ph) = SpawnPlayer(new Vector3(400f, 0f, 0f));
            var motor = player.GetComponent<PlayerMotor>();
            var mech = Spawn(MechPath, new Vector3(400f, 0f, 9f));
            ((Behaviour)mech.GetComponent("EnemyPursuer")).enabled = false;
            var launcher = mech.GetComponent("MissileLauncherAttack");
            launcher.GetType().GetMethod("SetTarget").Invoke(launcher, new object[] { player.transform });
            float before = ph.CurrentHealth;
            yield return null;
            launcher.GetType().GetMethod("BeginTelegraph").Invoke(launcher, null);
            yield return WaitUntil(() => GetInt(launcher, "MissilesFired") >= 2, 2f, "salvo");
            var salvo = ((IEnumerable)Get(launcher, "LastSalvo")).Cast<Component>().ToList();

            // Dash sideways the moment the first missile is about to connect.
            bool dashed = false;
            yield return WaitUntil(() =>
            {
                float nearest = salvo.Where(m => m != null && !(bool)Get(m, "IsDone"))
                    .Select(m => Flat(m.transform.position, player.transform.position)).DefaultIfEmpty(99f).Min();
                if (!dashed && nearest < 1.9f) dashed = motor.TryDash(Vector3.right);
                return dashed;
            }, 4f, "missiles in dash range");
            Assert.IsTrue(motor.IsDashing);
            Assert.IsTrue(ph.IsInvulnerable, "dash i-frames");
            yield return WaitUntil(() => salvo.All(m => m == null || (bool)Get(m, "IsDone")), 5f, "missiles spent");
            Assert.AreEqual(before, ph.CurrentHealth, 0.001f, "a well-timed dash takes no missile damage");
            Assert.IsTrue(salvo.All(m => m == null || (string)Get(m, "EndReason") != "hit" || Get(m, "HitTarget") as Health != ph),
                "no missile connected with the player");
        }

        // ------------------------------------------------------------------ loot

        [UnityTest]
        public IEnumerator Death_Drops30RamAnd1Cpu()
        {
            var mech = StillMech(new Vector3(500f, 0f, 0f));
            var h = mech.GetComponent<Health>();
            Assert.IsTrue(h.TryDamage(9999f, DamageDomain.Physical));
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(mech == null, "the wreck is removed");
            var pickups = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(b => b.GetType().Name == "LootPickup").ToList();
            int ram = pickups.Where(p => Get(p, "Kind").ToString() == "Ram").Sum(p => GetInt(p, "Amount"));
            int cpu = pickups.Where(p => Get(p, "Kind").ToString() == "Cpu").Sum(p => GetInt(p, "Amount"));
            Assert.AreEqual(30, ram, "30 RAM");
            Assert.AreEqual(1, cpu, "1 CPU");
        }

        // ------------------------------------------------------------------ sliding barrier sweep

        [UnityTest]
        public IEnumerator SlidingBarrier_SweptCrush_CatchesPlayerEvenWhenAFrameStepsPastThem()
        {
            var (player, ph) = SpawnPlayer(new Vector3(600f, 0f, 0f));
            var barrier = Spawn(BarrierPath, new Vector3(600f, 0f, 0f));
            var c = barrier.GetComponent("SlidingHazardBarrier");
            ((Behaviour)c).enabled = false; // drive the gate by hand
            yield return null;
            Transform block = (Transform)Get(c, "Block");
            MethodInfo crush = c.GetType().GetMethod("Crush", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(crush, "Crush(lastGatePosition)");

            // A slow frame: the gate jumps from 4 m on one side of the player to 4 m on the other.
            Vector3 railDir = (barrier.transform.TransformPoint((Vector3)Get(c, "PointB")) - barrier.transform.TransformPoint((Vector3)Get(c, "PointA"))).normalized;
            Vector3 p = player.transform.position;
            Vector3 from = new Vector3(p.x, block.position.y, p.z) - railDir * 4f;
            Vector3 to = new Vector3(p.x, block.position.y, p.z) + railDir * 4f;
            block.position = to;
            Vector3 centreOffset = block.position - block.TransformPoint(new Vector3(((Vector2)Field(c, "blockCenter")).x, 0f, ((Vector2)Field(c, "blockCenter")).y));
            block.position = to + centreOffset;
            float before = ph.CurrentHealth;
            crush.Invoke(c, new object[] { from + centreOffset });
            Assert.AreEqual(1, GetInt(c, "SweptHits"), "the swept test finds the contact the end points miss");
            Assert.AreEqual(1, GetInt(c, "Hits"));
            Assert.Less(ph.CurrentHealth, before);

            // A sweep that passes beside the player does not hit.
            SetField(c, "_nextHit", 0f);
            Vector3 side = Vector3.Cross(Vector3.up, railDir) * 4f;
            block.position = to + centreOffset + side;
            crush.Invoke(c, new object[] { from + centreOffset + side });
            Assert.AreEqual(1, GetInt(c, "SweptHits"), "no false positive beside the rail");
        }
    }
}
