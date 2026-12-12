using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>Explosive energy canisters and the NULL-SOVEREIGN digital boss, in fresh empty scenes.</summary>
    public class CombatHazardPlayModeTests
    {
        Scene _scene;
        const string NodePath = "Assets/Prefabs/Combat/ExplosiveNode.prefab";
        const string En = "Assets/Prefabs/Enemies/";

        static object Get(Component c, string prop) => c.GetType().GetProperty(prop).GetValue(c);
        static object Call(Component c, string method, params object[] args) =>
            System.Array.Find(c.GetType().GetMethods(), m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(c, args);

        GameObject Spawn(string path, Vector3 position)
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            var go = Object.Instantiate(prefab, position, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        GameObject Actor(string name, Vector3 position, DamageDomain domain, float maxHealth = 100f)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.transform.position = position;
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f); col.height = 1.8f; col.radius = 0.4f;
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            typeof(Health).GetField("domain", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, domain);
            typeof(Health).GetField("maxHealth", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, maxHealth);
            go.SetActive(true);
            return go;
        }

        [UnitySetUp]
        public IEnumerator NewScene()
        {
            _scene = SceneManager.CreateScene("CombatHazard_" + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded && !sc.name.StartsWith("InitTestScene")) others.Add(sc); // the runner lives there
            }
            foreach (Scene sc in others) yield return SceneManager.UnloadSceneAsync(sc);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t != null && t.parent == null && (t.name.StartsWith("PRJ_") || t.name.StartsWith("FX_") || t.name.StartsWith("VFX_") || t.name.StartsWith("CombatSfx_")))
                    Object.Destroy(t.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExplosiveNode_OneShot_HitsPhysicalAndDigitalEnemies_SparesPartner_CapsPlayerSplash()
        {
            GameObject node = Spawn(NodePath, Vector3.zero);
            Health nodeHealth = node.GetComponent<Health>();
            Assert.AreEqual(DamageDomain.Physical, nodeHealth.Domain);
            Assert.AreEqual(20f, nodeHealth.MaxHealth, 0.01f);
            Bounds vis = new Bounds(node.transform.position + Vector3.up * 0.65f, Vector3.zero);
            foreach (var rend in node.transform.Find("Visual").GetComponentsInChildren<Renderer>()) vis.Encapsulate(rend.bounds);
            Assert.AreEqual(1.3f, vis.size.y, 0.05f, "canister mesh ~1.3 m tall");
            Assert.AreEqual(0.75f, vis.size.x, 0.05f, "canister mesh ~0.75 m wide");
            Bounds b = node.GetComponent<Collider>().bounds;
            Assert.AreEqual(0f, b.min.y, 0.05f, "pivot at ground center");
            Assert.AreEqual(1.3f, b.size.y, 0.05f, "body collider matches the canister");
            Bounds hv = node.transform.Find("HitVolume").GetComponent<Collider>().bounds;
            Assert.GreaterOrEqual(hv.max.y, 2f, "hit volume reaches above the shooting height");

            GameObject heavy = Spawn(En + "HeavyEnforcerEnemy.prefab", new Vector3(3f, 0f, 0f));   // 160 HP: survives
            GameObject digital = Spawn(En + "DigitalEnemy.prefab", new Vector3(-3f, 0f, 1f));       // 50 HP: dies
            GameObject digitalFar = Spawn(En + "DigitalEnemy.prefab", new Vector3(0f, 0f, -9f));    // outside 5 m
            GameObject partner = Spawn("Assets/Prefabs/Partner/DigitalPartner.prefab", new Vector3(0f, 0f, 3f));
            ((Behaviour)partner.GetComponent("PartnerAutoAttack")).enabled = false;
            GameObject player = Actor("Player", new Vector3(1.8f, 0f, -1f), DamageDomain.Physical);
            GameObject bystander = Actor("PhysicalBystander", new Vector3(-1.5f, 0f, -3.5f), DamageDomain.Physical);
            yield return null;

            int events = 0; Vector3 evPos = Vector3.one * 99f; float evRadius = 0f;
            var ev = System.Type.GetType("TheBond.Combat.ExplosiveNode, Assembly-CSharp").GetEvent("Detonated");
            System.Action<Vector3, float> handler = (p, r) => { events++; evPos = p; evRadius = r; };
            ev.AddEventHandler(null, handler);
            Vector3 heavyStart = heavy.transform.position;
            try
            {
                Assert.IsTrue(nodeHealth.TryDamage(20f, DamageDomain.Physical), "one shot detonates");
                yield return null;

                Health hh = heavy.GetComponent<Health>();
                Assert.AreEqual(70f, hh.CurrentHealth, 0.01f, "physical enemy takes 90");
                Assert.IsTrue(digital.GetComponent<Health>().IsDead, "digital enemy takes 90 in its own domain");
                Assert.AreEqual(50f, digitalFar.GetComponent<Health>().CurrentHealth, 0.01f, "outside the radius");
                Health ph = partner.GetComponent<Health>();
                Assert.AreEqual(ph.MaxHealth, ph.CurrentHealth, "never damages the partner");
                Assert.AreEqual(85f, player.GetComponent<Health>().CurrentHealth, 0.01f, "capped 15 splash near the player");
                Assert.AreEqual(100f, bystander.GetComponent<Health>().CurrentHealth, 0.01f, "no splash beyond 2.5 m");
                Assert.IsTrue((bool)Get(heavy.GetComponent("EnemyPursuer"), "IsSlowed"), "survivors are slowed");
                Assert.Greater(Vector3.Distance(heavyStart, heavy.transform.position), 0.3f, "survivors are pushed");
                Assert.AreEqual(1, events);
                Assert.AreEqual(5f, evRadius, 0.01f);
                Assert.Less(Vector3.Distance(evPos, Vector3.zero), 0.01f);
                Assert.IsNotNull(GameObject.Find("FX_ExpandingRing"), "blast ring visible");
                Assert.IsNotNull(GameObject.Find("CombatSfx_Explosion"), "explosion sound plays");
                Assert.IsTrue((bool)Get(node.GetComponent("ExplosiveNode"), "HasDetonated"));
            }
            finally { ev.RemoveEventHandler(null, handler); }

            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(node == null, "canister removed after the blast");
        }

        [UnityTest]
        public IEnumerator ExplosiveNode_ChainDetonatesNeighbours_AfterStagger()
        {
            GameObject a = Spawn(NodePath, Vector3.zero);
            GameObject b = Spawn(NodePath, new Vector3(4f, 0f, 0f));   // in range of A
            GameObject c = Spawn(NodePath, new Vector3(8.5f, 0f, 0f)); // in range of B only
            GameObject d = Spawn(NodePath, new Vector3(20f, 0f, 0f));  // out of everything
            GameObject digital = Spawn(En + "DigitalEnemy.prefab", new Vector3(8.5f, 0f, 2f)); // only C reaches it
            yield return null;

            int events = 0;
            var ev = System.Type.GetType("TheBond.Combat.ExplosiveNode, Assembly-CSharp").GetEvent("Detonated");
            System.Action<Vector3, float> handler = (p, r) => events++;
            ev.AddEventHandler(null, handler);
            try
            {
                a.GetComponent<Health>().TryDamage(25f, DamageDomain.Physical);
                float t0 = Time.time;
                Assert.IsTrue((bool)Get(a.GetComponent("ExplosiveNode"), "HasDetonated"));
                Assert.IsFalse((bool)Get(b.GetComponent("ExplosiveNode"), "HasDetonated"), "chain waits for the stagger");
                while (!(bool)Get(b.GetComponent("ExplosiveNode"), "HasDetonated") && Time.time - t0 < 1f) yield return null;
                Assert.AreEqual(0.15f, Time.time - t0, 0.08f, "~0.15 s stagger");
                while (!(bool)Get(c.GetComponent("ExplosiveNode"), "HasDetonated") && Time.time - t0 < 1f) yield return null;
                Assert.IsTrue((bool)Get(c.GetComponent("ExplosiveNode"), "HasDetonated"), "chain continues");
                Assert.IsTrue(digital.GetComponent<Health>().IsDead, "chained blast still hurts enemies");
                yield return new WaitForSeconds(0.3f);
                Assert.IsFalse((bool)Get(d.GetComponent("ExplosiveNode"), "HasDetonated"), "far canister untouched");
                Assert.AreEqual(3, events);
            }
            finally { ev.RemoveEventHandler(null, handler); }
        }

        [UnityTest]
        public IEnumerator DigitalBoss_IsBoss_Digital_BlinkPulseThenRadialBurst()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 9f), DamageDomain.Physical, 1000f);
            GameObject boss = Spawn(En + "DigitalBossEnemy.prefab", Vector3.zero);
            Call(boss.GetComponent("EnemyPursuer"), "SetTarget", player.transform);

            Component tag = boss.GetComponent("EnemyBoss");
            Assert.IsTrue((bool)Get(tag, "IsBoss"));
            Assert.AreEqual("NULL-SOVEREIGN", (string)Get(tag, "BossDisplayName"));
            Health h = boss.GetComponent<Health>();
            Assert.AreEqual(DamageDomain.Digital, h.Domain);
            Assert.AreEqual(300f, h.MaxHealth, 0.01f);
            Assert.AreEqual(1.55f, boss.transform.Find("Model").localScale.x, 0.01f);
            Assert.IsFalse(h.TryDamage(50f, DamageDomain.Physical), "player bullets cannot hurt the digital boss");

            Component dis = boss.GetComponent("EnemyDisruptor");
            Component burst = boss.GetComponent("EnemyRadialBurst");
            for (float t = 0f; t < 6f && (int)Get(dis, "Pulses") == 0; t += Time.deltaTime) yield return null;
            Assert.GreaterOrEqual((int)Get(dis, "Blinks"), 1, "boss blinks to a flank");
            Assert.AreEqual(1, (int)Get(dis, "Pulses"), "then pulses");
            Assert.AreEqual(0, (int)Get(burst, "Bursts"), "burst comes after the pulse, not with it");
            var ring = GameObject.Find("FX_ExpandingRing");
            Assert.IsNotNull(ring);
            Assert.AreEqual(5.5f, (float)Get(ring.GetComponent("ExpandingRing"), "MaxRadius"), 0.01f, "wide 5.5 m pulse");

            bool telegraphed = false;
            for (float t = 0f; t < 4f && (int)Get(burst, "Bursts") == 0; t += Time.deltaTime)
            {
                telegraphed |= (bool)Get(burst, "IsTelegraphing");
                yield return null;
            }
            Assert.IsTrue(telegraphed, "radial burst is telegraphed");
            Assert.AreEqual(1, (int)Get(burst, "Bursts"));
            Assert.AreEqual(12, (int)Get(burst, "ProjectilesFired"), "full ring of projectiles");
            var orbs = new List<GameObject>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.parent == null && t.name.StartsWith("PRJ_DigitalOrb")) orbs.Add(t.gameObject);
            Assert.GreaterOrEqual(orbs.Count, 10, "orbs in flight");
            Component proj = orbs[0].GetComponent("EnemyProjectile");
            float speed = (float)proj.GetType().GetField("speed", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(proj);
            Assert.LessOrEqual(speed, 6f, "slow, avoidable projectiles");
        }

        [Test]
        public void ExplosionSfx_IsDeepAndLoud()
        {
            var audioType = System.Type.GetType("TheBond.Combat.CombatAudio, Assembly-CSharp");
            var sfxType = System.Type.GetType("TheBond.Combat.CombatSfx, Assembly-CSharp");
            var clip = (AudioClip)audioType.GetMethod("GetClip").Invoke(null, new[] { System.Enum.Parse(sfxType, "Explosion") });
            Assert.Greater(clip.length, 1f);
            var data = new float[clip.samples];
            clip.GetData(data, 0);
            float peak = 0f, energy = 0f;
            foreach (float v in data) { peak = Mathf.Max(peak, Mathf.Abs(v)); energy += v * v; }
            Assert.That(peak, Is.InRange(0.6f, 1f));
            Assert.Greater(Mathf.Sqrt(energy / data.Length), 0.08f);
        }
    }
}
