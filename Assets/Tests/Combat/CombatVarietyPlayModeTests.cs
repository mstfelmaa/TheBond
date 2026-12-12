using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Ranged physical unit + projectile, fast digital hunter, NavMeshAgent use/fallback (built in a
    /// fresh scene), and the partner's buff multipliers/visual (CombatTest scene).
    /// Gameplay types live in Assembly-CSharp, so they are reached by name and reflection.
    /// </summary>
    public class CombatVarietyPlayModeTests
    {
        Scene _scene;
        NavMeshDataInstance _navMesh;

        static object Get(Component c, string prop) => c.GetType().GetProperty(prop).GetValue(c);
        static void Call(Component c, string method, params object[] args) =>
            System.Array.Find(c.GetType().GetMethods(), m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(c, args);

        static GameObject LoadPrefab(string path)
        {
#if UNITY_EDITOR
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(p, path);
            return p;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        GameObject Spawn(string path, Vector3 position)
        {
            var go = Object.Instantiate(LoadPrefab(path), position, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        GameObject Actor(string name, Vector3 position, DamageDomain domain)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.transform.position = position;
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f); col.height = 1.8f; col.radius = 0.4f;
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            typeof(Health).GetField("domain", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, domain);
            go.SetActive(true);
            return go;
        }

        GameObject Wall(Vector3 center, Vector3 size)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(w, _scene);
            w.name = "Wall"; w.transform.position = center; w.transform.localScale = size;
            return w;
        }

        static void Target(GameObject enemy, Transform t) => Call(enemy.GetComponent("EnemyPursuer"), "SetTarget", t);

        [UnitySetUp]
        public IEnumerator NewScene()
        {
            _scene = SceneManager.CreateScene("CombatVariety_" + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            // Unload whatever earlier tests left loaded (e.g. CombatTest with its damage fixtures),
            // so these tests run in an isolated, empty world.
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded) others.Add(sc);
            }
            foreach (Scene sc in others)
                yield return SceneManager.UnloadSceneAsync(sc);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (_navMesh.valid) NavMesh.RemoveNavMeshData(_navMesh);
            foreach (var p in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (p != null && p.parent == null && p.name.StartsWith("PRJ_")) Object.Destroy(p.gameObject);
            if (_scene.IsValid() && _scene.isLoaded && SceneManager.sceneCount > 1)
                yield return SceneManager.UnloadSceneAsync(_scene);
            yield return null;
        }

        const string Ranged = "Assets/Prefabs/Enemies/RangedPhysicalEnemy.prefab";
        const string Fast = "Assets/Prefabs/Enemies/FastDigitalEnemy.prefab";
        const string Physical = "Assets/Prefabs/Enemies/PhysicalEnemy.prefab";
        const string Bolt = "Assets/Prefabs/Combat/PRJ_PhysicalBolt.prefab";

        [UnityTest]
        public IEnumerator Ranged_HoldsStandoff_Telegraphs_ThenShotDamagesPhysicalPlayer()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 12f), DamageDomain.Physical);
            GameObject enemy = Spawn(Ranged, Vector3.zero);
            Target(enemy, player.transform);
            Health own = enemy.GetComponent<Health>();
            Assert.AreEqual(DamageDomain.Physical, own.Domain);
            Assert.IsNull(enemy.GetComponent("EnemyContactAttack"), "ranged unit should not melee");
            Component attack = enemy.GetComponent("EnemyRangedAttack");
            Assert.IsNotNull(attack);

            float telegraphStart = -1f;
            for (float t = 0f; t < 6f && (int)Get(attack, "ShotsFired") == 0; t += Time.deltaTime)
            {
                if (telegraphStart < 0f && (bool)Get(attack, "IsTelegraphing")) telegraphStart = Time.time;
                yield return null;
            }
            Assert.AreEqual(1, (int)Get(attack, "ShotsFired"), "ranged unit never fired");
            Assert.Greater(telegraphStart, 0f, "shot must be telegraphed");
            Assert.AreEqual(0.35f, Time.time - telegraphStart, 0.08f, "telegraph should last ~0.35 s");
            float standoff = Vector3.Distance(new Vector3(enemy.transform.position.x, 0f, enemy.transform.position.z), player.transform.position);
            Assert.That(standoff, Is.InRange(7f, 9.2f), "should hold ~8 m standoff");

            Health ph = player.GetComponent<Health>();
            for (float t = 0f; t < 2f && ph.CurrentHealth >= ph.MaxHealth; t += Time.deltaTime) yield return null;
            Assert.Less(ph.CurrentHealth, ph.MaxHealth, "bolt should damage the physical player");
        }

        [UnityTest]
        public IEnumerator Ranged_NoLineOfSight_DoesNotFire()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 8f), DamageDomain.Physical);
            Wall(new Vector3(0f, 1.5f, 4f), new Vector3(6f, 3f, 0.4f));
            GameObject enemy = Spawn(Ranged, Vector3.zero);
            Target(enemy, player.transform);
            ((Behaviour)enemy.GetComponent("EnemyPursuer")).enabled = false; // stay behind the wall
            Component attack = enemy.GetComponent("EnemyRangedAttack");
            yield return new WaitForSeconds(3f);
            Assert.AreEqual(0, (int)Get(attack, "ShotsFired"), "must not shoot through cover");
        }

        [UnityTest]
        public IEnumerator Bolt_BlockedByWall_PassesDigitalAndAllies_HitsPhysicalPlayer()
        {
            // Wall case.
            GameObject player = Actor("Player", new Vector3(0f, 0f, 8f), DamageDomain.Physical);
            Wall(new Vector3(0f, 1.5f, 4f), new Vector3(4f, 3f, 0.3f));
            var shot = Object.Instantiate(LoadPrefab(Bolt), new Vector3(0f, 1f, 0f), Quaternion.identity);
            Component p = shot.GetComponent("EnemyProjectile");
            Assert.AreEqual(DamageDomain.Physical, (DamageDomain)Get(p, "Domain"));
            Call(p, "Launch", Vector3.forward, null);
            yield return new WaitForSeconds(1.2f);
            Assert.IsTrue(shot == null, "bolt should be destroyed by the wall");
            Assert.AreEqual(player.GetComponent<Health>().MaxHealth, player.GetComponent<Health>().CurrentHealth, "wall must block the bolt");

            // Digital actor and an allied physical enemy in the way, physical player behind them.
            Object.Destroy(GameObject.Find("Wall"));
            yield return null;
            GameObject digital = Actor("DigitalPartnerFixture", new Vector3(0f, 0f, 3f), DamageDomain.Digital);
            GameObject ally = Spawn(Physical, new Vector3(0f, 0f, 5.5f));
            ((Behaviour)ally.GetComponent("EnemyPursuer")).enabled = false;
            shot = Object.Instantiate(LoadPrefab(Bolt), new Vector3(0f, 1f, 0f), Quaternion.identity);
            p = shot.GetComponent("EnemyProjectile");
            Call(p, "Launch", Vector3.forward, null);
            Health ph = player.GetComponent<Health>();
            for (float t = 0f; t < 2f && shot != null; t += Time.deltaTime) yield return null;
            Assert.IsTrue(shot == null);
            Assert.AreEqual(digital.GetComponent<Health>().MaxHealth, digital.GetComponent<Health>().CurrentHealth, "digital targets are ignored");
            Assert.AreEqual(ally.GetComponent<Health>().MaxHealth, ally.GetComponent<Health>().CurrentHealth, "bolts never hurt other enemies");
            Assert.Less(ph.CurrentHealth, ph.MaxHealth, "physical player behind them is hit");
        }

        [UnityTest]
        public IEnumerator FastDigital_IsDigital_Fast_Fragile_AndHarmless()
        {
            GameObject partner = Actor("PartnerFixture", new Vector3(0f, 0f, 14f), DamageDomain.Digital);
            GameObject enemy = Spawn(Fast, Vector3.zero);
            Target(enemy, partner.transform);
            Health h = enemy.GetComponent<Health>();
            Assert.AreEqual(DamageDomain.Digital, h.Domain);
            Assert.AreEqual(45f, h.MaxHealth, 0.01f);
            Assert.AreEqual(4.5f, (float)Get(enemy.GetComponent("EnemyPursuer"), "MoveSpeed"), 0.01f, "matches the 4.5 m/s operative");
            Assert.IsFalse(h.TryDamage(10f, DamageDomain.Physical), "physical damage must not hurt a digital enemy");
            yield return null;
            Vector3 start = enemy.transform.position;
            yield return new WaitForSeconds(1f);
            float moved = Vector3.Distance(start, enemy.transform.position);
            Assert.Greater(moved, 3.5f, "fast hunter should close ~4.5 m/s");
            yield return new WaitForSeconds(2.5f);
            Assert.AreEqual(partner.GetComponent<Health>().MaxHealth, partner.GetComponent<Health>().CurrentHealth, "digital hunters do not damage the partner in this demo");
            Assert.IsTrue(h.TryDamage(45f, DamageDomain.Digital));
            Assert.IsTrue(h.IsDead);
        }

        [UnityTest]
        public IEnumerator NoNavMesh_FallsBackToSteering_WithoutErrors()
        {
            GameObject target = new GameObject("Target");
            SceneManager.MoveGameObjectToScene(target, _scene);
            target.transform.position = new Vector3(0f, 0f, 6f);
            GameObject enemy = Spawn(Physical, Vector3.zero);
            Target(enemy, target.transform);
            var agent = enemy.GetComponent<NavMeshAgent>();
            Assert.IsNotNull(agent, "enemy prefabs carry a NavMeshAgent");
            yield return new WaitForSeconds(1f);
            Assert.IsFalse((bool)Get(enemy.GetComponent("EnemyPursuer"), "UsingNavMesh"));
            Assert.IsFalse(agent.enabled, "agent must stay off without a NavMesh");
            Assert.Less(Vector3.Distance(enemy.transform.position, target.transform.position), 4.5f, "fallback steering still pursues");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator BakedNavMesh_AgentPathsAroundWall_AndStopsOnDeath()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(floor, _scene);
            floor.transform.position = new Vector3(0f, -0.5f, 0f); floor.transform.localScale = new Vector3(20f, 1f, 20f);
            Wall(new Vector3(0f, 1.5f, 3f), new Vector3(7f, 3f, 0.4f)); // wide wall straight between
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds(Vector3.zero, new Vector3(22f, 6f, 22f));
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero, Quaternion.identity);
            _navMesh = NavMesh.AddNavMeshData(data);

            GameObject target = new GameObject("Target");
            SceneManager.MoveGameObjectToScene(target, _scene);
            target.transform.position = new Vector3(0f, 0f, 7f);
            GameObject enemy = Spawn(Physical, new Vector3(0f, 0f, -1f));
            Target(enemy, target.transform);
            Component pursuer = enemy.GetComponent("EnemyPursuer");
            yield return null;
            Assert.IsTrue((bool)Get(pursuer, "UsingNavMesh"), "agent should drive movement on a baked NavMesh");

            float stop = (float)Get(pursuer, "StoppingDistance");
            for (float t = 0f; t < 8f && Vector3.Distance(enemy.transform.position, target.transform.position) > stop + 0.4f; t += Time.deltaTime)
                yield return null;
            Assert.LessOrEqual(Vector3.Distance(enemy.transform.position, target.transform.position), stop + 0.4f, "agent should path around the wall to the target");

            var agent = enemy.GetComponent<NavMeshAgent>();
            Assert.IsTrue(enemy.GetComponent<Health>().TryDamage(1000f, DamageDomain.Physical));
            yield return null;
            Assert.IsFalse(agent.enabled, "agent stops cleanly on death");
        }

        static bool InState(Animator a, string state)
        {
            int h = Animator.StringToHash(state);
            return a.GetCurrentAnimatorStateInfo(0).shortNameHash == h
                || (a.IsInTransition(0) && a.GetNextAnimatorStateInfo(0).shortNameHash == h);
        }

        [UnityTest]
        public IEnumerator RangedModel_Humanoid_ShootsHitsAndDiesWithAnimations()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 9f), DamageDomain.Physical);
            GameObject enemy = Spawn(Ranged, Vector3.zero);
            Target(enemy, player.transform);
            Transform model = enemy.transform.Find("Model");
            Assert.AreEqual(1, model.childCount, "only the ranged model should sit under Model");
            Animator a = model.GetComponentInChildren<Animator>();
            Assert.IsNotNull(a);
            Assert.AreEqual("CHR_Anim_RangedEnemy", a.gameObject.name);
            Assert.AreEqual("AC_RangedEnemy", a.runtimeAnimatorController.name);
            Assert.IsTrue(a.isHuman);
            Assert.IsFalse(a.applyRootMotion);
            foreach (string st in new[] { "Idle", "Walk", "Run", "Shoot", "Hit", "Death" })
                Assert.IsTrue(a.HasState(0, Animator.StringToHash(st)), $"AC_RangedEnemy lacks {st}");
            Transform muzzle = enemy.transform.Find("Muzzle");
            Assert.That(muzzle.localPosition.y, Is.InRange(1.15f, 1.55f), "muzzle at chest/weapon height");
            Assert.Greater(muzzle.localPosition.z, 0.3f, "muzzle in front (+Z)");
            Assert.AreEqual(Vector3.forward, muzzle.localRotation * Vector3.forward);

            Component attack = enemy.GetComponent("EnemyRangedAttack");
            bool sawShoot = false;
            for (float t = 0f; t < 6f && !sawShoot; t += Time.deltaTime)
            {
                yield return null;
                if ((int)Get(attack, "ShotsFired") > 0) sawShoot |= InState(a, "Shoot");
            }
            Assert.IsTrue(sawShoot, "Shoot should play when the unit fires");

            Health h = enemy.GetComponent<Health>();
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(h.TryDamage(5f, DamageDomain.Physical));
            bool sawHit = false;
            for (float t = 0f; t < 0.3f && !sawHit; t += Time.deltaTime) { yield return null; sawHit = InState(a, "Hit"); }
            Assert.IsTrue(sawHit, "Hit should play on damage");
            Assert.IsTrue(h.TryDamage(1000f, DamageDomain.Physical));
            bool sawDeath = false;
            for (float t = 0f; t < 0.3f && !sawDeath; t += Time.deltaTime) { yield return null; sawDeath = InState(a, "Death"); }
            Assert.IsTrue(sawDeath, "Death should play on death");
        }

        [UnityTest]
        public IEnumerator FastDigitalModel_IsTheDart_WithHoverAndMagentaGlow()
        {
            GameObject enemy = Spawn(Fast, Vector3.zero);
            Transform model = enemy.transform.Find("Model");
            Assert.AreEqual(Vector3.one, model.localScale);
            Assert.IsNull(model.GetComponent<MeshRenderer>(), "old placeholder mesh removed");
            Assert.AreEqual(1, model.childCount);
            Assert.AreEqual("CHR_EnemyDigital_Fast", model.GetChild(0).name);
            Assert.IsNotNull(model.GetComponent("ProceduralModelMotion"), "keeps hover/bank motion");
            var renderers = model.GetComponentsInChildren<Renderer>();
            Assert.AreEqual(1, renderers.Length);
            float maxEmission = 0f;
            foreach (var m in renderers[0].sharedMaterials)
            {
                StringAssert.StartsWith("M_Chr_DigitalFast_", m.name);
                if (m.IsKeywordEnabled("_EMISSION")) maxEmission = Mathf.Max(maxEmission, m.GetColor("_EmissionColor").maxColorComponent);
            }
            Assert.Greater(maxEmission, 1f, "dart should keep its HDR glow");
            Vector3 start = model.localPosition;
            yield return new WaitForSeconds(0.5f);
            Assert.AreNotEqual(start, model.localPosition, "model should hover");
            Assert.IsTrue(enemy.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            yield return null;
            Assert.IsTrue((bool)Get(enemy.GetComponent("EnemyHitFlash"), "IsFlashing"), "hit flash works on the dart");
        }

        [UnityTest]
        public IEnumerator Partner_Multipliers_And_BuffVisual()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Development/CombatTest.unity", new LoadSceneParameters(LoadSceneMode.Single));
#endif
            yield return null;
            GameObject partner = GameObject.Find("DigitalPartner");
            Component a = partner.GetComponent("PartnerAutoAttack");
            float baseDamage = (float)Get(a, "EffectiveDamage");
            float baseInterval = (float)Get(a, "EffectiveInterval");
            float baseRange = (float)Get(a, "EffectiveRange");
            Assert.AreEqual(1f, (float)Get(a, "DamageMultiplier"));
            Assert.AreEqual(1f, (float)Get(a, "FireRateMultiplier"));
            Assert.AreEqual(1f, (float)Get(a, "RangeMultiplier"));

            a.GetType().GetProperty("DamageMultiplier").SetValue(a, 0.5f);
            a.GetType().GetProperty("FireRateMultiplier").SetValue(a, 2f);
            a.GetType().GetProperty("RangeMultiplier").SetValue(a, 1.5f);
            Assert.AreEqual(baseDamage * 0.5f, (float)Get(a, "EffectiveDamage"), 0.001f);
            Assert.AreEqual(baseInterval / 2f, (float)Get(a, "EffectiveInterval"), 0.001f);
            Assert.AreEqual(baseRange * 1.5f, (float)Get(a, "EffectiveRange"), 0.001f);

            // A real hit deals the scaled damage.
            int before = (int)Get(a, "SuccessfulAttacks");
            var enemies = Object.FindObjectsByType<Health>(FindObjectsSortMode.None);
            var hp = new Dictionary<Health, float>();
            foreach (var e in enemies) if (e.Domain == DamageDomain.Digital && e.gameObject != partner) hp[e] = e.CurrentHealth;
            for (float t = 0f; t < 10f && (int)Get(a, "SuccessfulAttacks") == before; t += Time.deltaTime) yield return null;
            Assert.Greater((int)Get(a, "SuccessfulAttacks"), before, "partner never attacked");
            float maxDrop = 0f;
            foreach (var kv in hp) if (kv.Key != null) maxDrop = Mathf.Max(maxDrop, kv.Value - kv.Key.CurrentHealth);
            Assert.AreEqual(baseDamage * 0.5f, maxDrop, 0.01f, "hit should use the damage multiplier");

            Light glow = partner.transform.Find("GlowLight").GetComponent<Light>();
            Color baseColor = glow.color; float baseIntensity = glow.intensity;
            Call(a, "SetBuffVisual", true, false);
            Assert.IsTrue((bool)Get(a, "IsBoosted"));
            Assert.Greater(glow.intensity, baseIntensity, "boost brightens the partner");
            Call(a, "SetBuffVisual", false, true);
            Assert.IsTrue((bool)Get(a, "IsDebuffed"));
            Assert.Less(glow.intensity, baseIntensity, "debuff dims the partner");
            Assert.Greater(glow.color.r, glow.color.b, "debuff shifts the glow to red");
            Call(a, "SetBuffVisual", false, false);
            Assert.AreEqual(baseColor, glow.color);
            Assert.AreEqual(baseIntensity, glow.intensity, 0.001f);
        }
    }
}
