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
    /// <summary>
    /// Heavy enforcer, sector boss, digital disruptor, ranged burst, partner Resonance Surge,
    /// twin beam, kill reward, Bond tether and the synthesized SFX set. Each test runs in a fresh,
    /// empty scene with small fixtures. Gameplay types live in Assembly-CSharp (reflection).
    /// </summary>
    public class CombatEscalationPlayModeTests
    {
        Scene _scene;

        const string En = "Assets/Prefabs/Enemies/";
        const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";

        static object Get(Component c, string prop) => c.GetType().GetProperty(prop).GetValue(c);
        static void SetP(Component c, string prop, object v) => c.GetType().GetProperty(prop).SetValue(c, v);
        static object Call(Component c, string method, params object[] args) =>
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

        GameObject Actor(string name, Vector3 position, DamageDomain domain, float maxHealth = 1000f)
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

        static void Target(GameObject enemy, Transform t) => Call(enemy.GetComponent("EnemyPursuer"), "SetTarget", t);

        [UnitySetUp]
        public IEnumerator NewScene()
        {
            _scene = SceneManager.CreateScene("CombatEscalation_" + System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator HeavyEnforcer_Armored_Fires3WayShotgunAfterTelegraph()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 7f), DamageDomain.Physical);
            GameObject heavy = Spawn(En + "HeavyEnforcerEnemy.prefab", Vector3.zero);
            Target(heavy, player.transform);
            Health h = heavy.GetComponent<Health>();
            Assert.AreEqual(DamageDomain.Physical, h.Domain);
            Assert.AreEqual(160f, h.MaxHealth, 0.01f);
            // Imposing silhouette: the CHR_HeavyMech model (authored at 2.2 m) instead of the 1.35x robot.
            Bounds mech = heavy.transform.Find("Model").GetComponentInChildren<Renderer>().bounds;
            Assert.That(mech.size.y, Is.InRange(2.0f, 2.6f), "heavy mech height");
            Component atk = heavy.GetComponent("EnemyRangedAttack");
            bool telegraphed = false;
            for (float t = 0f; t < 6f && (int)Get(atk, "ShotsFired") == 0; t += Time.deltaTime)
            {
                telegraphed |= (bool)Get(atk, "IsTelegraphing");
                yield return null;
            }
            Assert.IsTrue(telegraphed, "shotgun must be telegraphed");
            Assert.AreEqual(1, (int)Get(atk, "ShotsFired"));
            Assert.AreEqual(3, (int)Get(atk, "ProjectilesFired"), "3-way spread");
        }

        [UnityTest]
        public IEnumerator SectorBoss_IsBoss_AlternatesFiveShotFanAndAimedBurst()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 10f), DamageDomain.Physical);
            GameObject boss = Spawn(En + "SectorBossEnemy.prefab", Vector3.zero);
            Target(boss, player.transform);
            Component tag = boss.GetComponent("EnemyBoss");
            Assert.IsNotNull(tag);
            Assert.IsTrue((bool)Get(tag, "IsBoss"));
            Assert.IsFalse(string.IsNullOrEmpty((string)Get(tag, "BossDisplayName")));
            Health h = boss.GetComponent<Health>();
            Assert.AreEqual(320f, h.MaxHealth, 0.01f);
            Assert.AreEqual(1.6f, boss.transform.Find("Model").localScale.x, 0.01f);
            Assert.AreEqual(DamageDomain.Physical, h.Domain);

            Component atk = boss.GetComponent("EnemyRangedAttack");
            for (float t = 0f; t < 6f && (int)Get(atk, "VolleysFired") < 1; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(5, (int)Get(atk, "ProjectilesFired"), "first volley: 5-shot fan");
            Assert.IsFalse((bool)Get(atk, "LastVolleyWasAlternate"));
            for (float t = 0f; t < 6f && (int)Get(atk, "VolleysFired") < 2; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue((bool)Get(atk, "LastVolleyWasAlternate"));
            Assert.AreEqual(9, (int)Get(atk, "ProjectilesFired"), "second volley: 4-shot aimed burst");
        }

        [UnityTest]
        public IEnumerator Ranged_ShortTelegraph_ThenThreeShotBurst()
        {
            GameObject player = Actor("Player", new Vector3(0f, 0f, 9f), DamageDomain.Physical);
            GameObject ranged = Spawn(En + "RangedPhysicalEnemy.prefab", Vector3.zero);
            Target(ranged, player.transform);
            Component atk = ranged.GetComponent("EnemyRangedAttack");
            Assert.AreEqual(0.35f, (float)Get(atk, "TelegraphTime"), 0.001f);
            for (float t = 0f; t < 6f && (int)Get(atk, "ShotsFired") == 0; t += Time.deltaTime) yield return null;
            float first = Time.time;
            for (float t = 0f; t < 1f && (int)Get(atk, "ShotsFired") < 3; t += Time.deltaTime) yield return null;
            Assert.AreEqual(3, (int)Get(atk, "ShotsFired"), "burst of 3");
            Assert.Less(Time.time - first, 0.5f, "burst shots come quickly");
            Assert.AreEqual(1, (int)Get(atk, "VolleysFired"));
        }

        [UnityTest]
        public IEnumerator Disruptor_BlinksToFlank_PulseDisruptsPartner_WithoutDamage()
        {
            GameObject partner = Actor("PartnerFixture", new Vector3(0f, 0f, 6f), DamageDomain.Digital);
            Component partnerAttack = partner.AddComponent(System.Type.GetType("TheBond.Partner.PartnerAutoAttack, Assembly-CSharp"));
            GameObject d = Spawn(En + "DigitalDisruptorEnemy.prefab", Vector3.zero);
            Target(d, partner.transform);
            Health h = d.GetComponent<Health>();
            Assert.AreEqual(DamageDomain.Digital, h.Domain);
            Assert.AreEqual(110f, h.MaxHealth, 0.01f);
            Component dis = d.GetComponent("EnemyDisruptor");
            for (float t = 0f; t < 5f && (int)Get(dis, "Blinks") == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, (int)Get(dis, "Blinks"), "disruptor should blink");
            Vector3 from = (Vector3)Get(dis, "LastBlinkFrom"), to = (Vector3)Get(dis, "LastBlinkTo");
            Assert.Greater(Vector3.Distance(from, to), 1.5f, "blink is a real jump");
            Vector3 toEnemy = to - partner.transform.position; toEnemy.y = 0f;
            Assert.Less(toEnemy.magnitude, 4f, "lands beside its target");
            for (float t = 0f; t < 1f && (int)Get(dis, "Pulses") == 0; t += Time.deltaTime) yield return null;
            Assert.AreEqual(1, (int)Get(dis, "Pulses"));
            Assert.IsTrue((bool)Get(partnerAttack, "IsDisrupted"), "pulse disrupts the partner briefly");
            Assert.AreEqual(partner.GetComponent<Health>().MaxHealth, partner.GetComponent<Health>().CurrentHealth, "pulse never damages the partner");
            Assert.IsNotNull(GameObject.Find("FX_ExpandingRing"), "pulse ring visible");
            Assert.IsFalse(h.TryDamage(10f, DamageDomain.Physical));
        }

        GameObject Partner(Vector3 at)
        {
            GameObject p = Spawn(PartnerPath, at);
            return p;
        }

        [UnityTest]
        public IEnumerator ResonanceSurge_DamagesDigital_SlowsPhysical_RewardsKills_Flares()
        {
            GameObject partner = Partner(Vector3.zero);
            Component atk = partner.GetComponent("PartnerAutoAttack");
            ((Behaviour)atk).enabled = false; // only the surge acts
            GameObject sturdy = Actor("DigitalSturdy", new Vector3(2f, 0f, 0f), DamageDomain.Digital, 100f);
            GameObject weak = Actor("DigitalWeak", new Vector3(-2f, 0f, 1f), DamageDomain.Digital, 10f);
            GameObject far = Actor("DigitalFar", new Vector3(12f, 0f, 0f), DamageDomain.Digital, 100f);
            GameObject robot = Spawn(En + "PhysicalEnemy.prefab", new Vector3(0f, 0f, 2.5f));
            ((Behaviour)robot.GetComponent("EnemyPursuer")).enabled = true;
            int kills = 0;
            var ev = atk.GetType().GetEvent("PartnerKillReward");
            System.Action<Health> handler = _ => kills++;
            ev.AddEventHandler(atk, handler);
            Component motion = partner.GetComponentInChildren(System.Type.GetType("TheBond.Partner.PartnerSurrealCoreMotion, Assembly-CSharp"));
            yield return null;

            int hits = (int)Call(atk, "TriggerResonanceSurge", 5f, 30f);
            Assert.AreEqual(2, hits, "both digital enemies in radius are hit");
            Assert.AreEqual(70f, sturdy.GetComponent<Health>().CurrentHealth, 0.01f);
            Assert.IsTrue(weak.GetComponent<Health>().IsDead);
            Assert.AreEqual(100f, far.GetComponent<Health>().CurrentHealth, 0.01f, "outside the radius");
            Health rh = robot.GetComponent<Health>();
            Assert.AreEqual(rh.MaxHealth, rh.CurrentHealth, "physical enemies are never damaged by the surge");
            Assert.IsTrue((bool)Get(robot.GetComponent("EnemyPursuer"), "IsSlowed"), "physical enemies are slowed");
            Assert.Less((float)Get(robot.GetComponent("EnemyPursuer"), "CurrentSpeed"), (float)Get(robot.GetComponent("EnemyPursuer"), "MoveSpeed"));
            Assert.AreEqual(1, kills, "kill reward raised for the surge kill");
            Assert.IsNotNull(GameObject.Find("FX_ExpandingRing"), "shockwave ring visible");
            yield return null;
            Assert.IsTrue((bool)Get(motion, "IsFlaring"), "core flares on surge");
            ev.RemoveEventHandler(atk, handler);
        }

        [UnityTest]
        public IEnumerator TwinBeam_HitsTwoDigitalTargets_AndRewardsKill()
        {
            GameObject partner = Partner(Vector3.zero);
            Component atk = partner.GetComponent("PartnerAutoAttack");
            Assert.IsFalse((bool)Get(atk, "TwinBeamEnabled"), "off by default");
            SetP(atk, "TwinBeamEnabled", true);
            GameObject a = Actor("DigitalA", new Vector3(2f, 0f, 0f), DamageDomain.Digital, 100f);
            GameObject b = Actor("DigitalB", new Vector3(-3f, 0f, 0f), DamageDomain.Digital, 1f);
            int kills = 0;
            var ev = atk.GetType().GetEvent("PartnerKillReward");
            System.Action<Health> handler = _ => kills++;
            ev.AddEventHandler(atk, handler);
            for (float t = 0f; t < 3f && (int)Get(atk, "SuccessfulAttacks") == 0; t += Time.deltaTime) yield return null;
            Assert.Greater((int)Get(atk, "SuccessfulAttacks"), 0);
            Health ha = a.GetComponent<Health>(), hb = b.GetComponent<Health>();
            Assert.Less(ha.CurrentHealth, ha.MaxHealth, "nearest target hit");
            Assert.IsTrue(hb.IsDead, "second target hit by the twin beam");
            Assert.IsTrue((bool)Get(atk, "IsTwinBeamVisible"));
            Assert.AreEqual(1, kills);
            ev.RemoveEventHandler(atk, handler);
        }

        [UnityTest]
        public IEnumerator BondTether_TiersAndDistanceChangeTheLine()
        {
            GameObject partner = Partner(Vector3.zero);
            ((Behaviour)partner.GetComponent("PartnerAutoAttack")).enabled = false;
            var op = new GameObject("Operative");
            SceneManager.MoveGameObjectToScene(op, _scene);
            op.transform.position = new Vector3(1.5f, 0f, 1f);
            Call(partner.GetComponent("PartnerFollower"), "SetFollowTarget", op.transform);
            Component tether = partner.transform.Find("BondTether").GetComponent("PartnerBondTether");
            LineRenderer line = partner.transform.Find("BondTether").GetComponent<LineRenderer>();
            yield return null;
            yield return null;
            Assert.IsTrue(line.enabled, "tether drawn while the operative exists");
            Assert.AreEqual("Balanced", Get(tether, "CurrentTier").ToString(), "start at 50 = Balanced");
            float balanced = (float)Get(tether, "CurrentWidth");

            Call(tether, "SetBondTier", 80);
            yield return null;
            Assert.AreEqual("High", Get(tether, "CurrentTier").ToString());
            Assert.Greater((float)Get(tether, "CurrentWidth"), balanced, "High is brighter/wider");

            Call(tether, "SetBondTier", 20);
            yield return null;
            Assert.AreEqual("Low", Get(tether, "CurrentTier").ToString());
            Assert.Less((float)Get(tether, "CurrentWidth"), balanced, "Low is thin");

            Call(tether, "SetBondTier", 70); yield return null;
            Assert.AreEqual("High", Get(tether, "CurrentTier").ToString(), ">= 70 is High");
            Call(tether, "SetBondTier", 35); yield return null;
            Assert.AreEqual("Low", Get(tether, "CurrentTier").ToString(), "<= 35 is Low");

            Call(tether, "SetBondTier", 50); yield return null;
            float near = (float)Get(tether, "CurrentWidth");
            ((Behaviour)partner.GetComponent("PartnerFollower")).enabled = false;
            op.transform.position = new Vector3(7f, 0f, 0f);
            yield return null;
            Assert.Less((float)Get(tether, "CurrentWidth"), near, "tether thins with distance");
        }

        /// <summary>Director balance pass: enemies at 0.75x to match the 4.5 m/s operative, partner 4.8 m/s.</summary>
        [Test]
        public void SpeedBalance_EnemiesAtThreeQuarters_PartnerJustAboveOperative()
        {
#if UNITY_EDITOR
            var expected = new System.Collections.Generic.Dictionary<string, float>
            {
                { "PhysicalEnemy", 2.8f }, { "RangedPhysicalEnemy", 2.3f }, { "DigitalEnemy", 2.25f }, { "FastDigitalEnemy", 4.5f },
                { "HeavyEnforcerEnemy", 1.95f }, { "DigitalDisruptorEnemy", 2.4f }, { "SectorBossEnemy", 1.8f }, { "DigitalBossEnemy", 1.95f },
            };
            foreach (var kv in expected)
            {
                GameObject prefab = LoadPrefab(En + kv.Key + ".prefab");
                Assert.AreEqual(kv.Value, (float)Get(prefab.GetComponent("EnemyPursuer"), "MoveSpeed"), 0.001f, kv.Key);
            }
            Assert.AreEqual(2.8f, LoadPrefab(En + "PhysicalEnemy.prefab").GetComponent<UnityEngine.AI.NavMeshAgent>().speed, 0.001f);
            Assert.AreEqual(2.25f, LoadPrefab(En + "DigitalEnemy.prefab").GetComponent<UnityEngine.AI.NavMeshAgent>().speed, 0.001f);
            Component follower = LoadPrefab(PartnerPath).GetComponent("PartnerFollower");
            float partnerSpeed = (float)follower.GetType().GetField("moveSpeed", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(follower);
            Assert.AreEqual(4.8f, partnerSpeed, 0.001f, "partner catches up to the 4.5 m/s operative");
#else
            Assert.Ignore("editor only");
#endif
        }

        [Test]
        public void CombatSfx_AllSoundsSynthesize_WithBodyAndPunch()
        {
            var audioType = System.Type.GetType("TheBond.Combat.CombatAudio, Assembly-CSharp");
            var sfxType = System.Type.GetType("TheBond.Combat.CombatSfx, Assembly-CSharp");
            var getClip = audioType.GetMethod("GetClip");
            foreach (string name in new[] { "DigitalZap", "MetalHit", "MetalShatter", "GlitchHit", "GlitchDissolve", "ShotgunBoom", "RangedCrack", "DisruptorBlink", "DisruptorPulse", "ResonanceSurge" })
            {
                var clip = (AudioClip)getClip.Invoke(null, new[] { System.Enum.Parse(sfxType, name) });
                Assert.IsNotNull(clip, name);
                Assert.Greater(clip.length, 0.1f, $"{name} too short");
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = 0f, energy = 0f;
                foreach (float v in data) { peak = Mathf.Max(peak, Mathf.Abs(v)); energy += v * v; }
                float rms = Mathf.Sqrt(energy / data.Length);
                Assert.That(peak, Is.InRange(0.5f, 1f), $"{name} peak");
                Assert.Greater(rms, 0.06f, $"{name} should have body, not a thin tone");
            }
        }
    }
}
