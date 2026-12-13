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
    /// Boss Phase 2: BossEvade (crowd / sustained-damage evasive dash that stays on the NavMesh and inside walls),
    /// BossPhaseShield (40 % Digital Phase Shield: invulnerable body, 4 s +25 % regen channel, broken by Digital /
    /// any-domain damage -> regen cancelled + STAGGERED), and the S5 replica's once-per-fight rebirth
    /// (first fatal hit cancelled -> 60 % HP, shockwave, i-frames, aura, shield; second kill is final).
    /// COMBAT scripts live in Assembly-CSharp, so they are reached by reflection.
    /// </summary>
    public class CombatBossPhase2PlayModeTests
    {
        const string En = "Assets/Prefabs/Enemies/";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";

        Scene _scene;
        NavMeshDataInstance _navMesh;
        static int s_rebirths;

        static Type T(string name) => Type.GetType(name + ", Assembly-CSharp");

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

        static object Get(object o, string prop)
        {
            var p = o.GetType().GetProperty(prop, BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(p, o.GetType().Name + "." + prop);
            return p.GetValue(o);
        }
        static bool B(object o, string prop) => (bool)Get(o, prop);
        static float F(object o, string prop) => Convert.ToSingle(Get(o, prop));
        static int I(object o, string prop) => (int)Get(o, prop);
        static object Call(object o, string method, params object[] args)
        {
            var m = o.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).First(x => x.Name == method && x.GetParameters().Length == args.Length);
            return m.Invoke(o, args);
        }
        static void SetField(object o, string field, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(field, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) { f.SetValue(o, value); return; }
            }
            Assert.Fail(o.GetType().Name + "." + field + " missing");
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

        (GameObject go, Health health) SpawnPlayer(Vector3 at, float extraHealth = 5000f)
        {
            var p = Spawn(PlayerPath, at);
            p.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            var h = p.GetComponent<Health>();
            h.IncreaseMaxHealth(extraHealth);
            return (p, h);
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

        /// <summary>Stops the stagger meter filling from test damage (ForceStagger still works).</summary>
        static void NoMeterStagger(GameObject boss) => SetField(boss.GetComponent("BossStagger"), "staggerDamage", 1e7f);

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("BossP2_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded && !sc.name.StartsWith("InitTestScene")) others.Add(sc);
            }
            foreach (Scene sc in others) yield return SceneManager.UnloadSceneAsync(sc);
            s_rebirths = 0;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Time.timeScale = 1f;
            if (_navMesh.valid) NavMesh.RemoveNavMeshData(_navMesh);
            _navMesh = default;
            foreach (var root in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t != null && t.parent == null).ToList())
            {
                string n = root.name;
                if (n.StartsWith("PRJ_") || n.StartsWith("PlayerProjectile") || n.StartsWith("FX_") || n.StartsWith("VFX_") || n.StartsWith("CombatSfx_") || n.StartsWith("Loot") || n.StartsWith("Telegraph") || n.StartsWith("ExpandingRing"))
                    Object.Destroy(root.gameObject);
            }
            yield return null;
        }

        void BigFloor() => Box("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(4000f, 0.2f, 4000f));

        // ------------------------------------------------------------------ prefabs

        [Test]
        public void BossPrefabs_CarryEvadeAndPhaseShield()
        {
            foreach (var name in new[] { "BossCyberSpider", "BossDuoPhysical", "BossDuoDigital", "BossReplica" })
            {
                var c = Load<GameObject>(En + name + ".prefab").GetComponent("BossEvade");
                Assert.IsNotNull(c, name + " has BossEvade");
                Assert.AreEqual(8.5f, F(c, "Cooldown"), 0.001f, name + " evade cooldown");
                Assert.AreEqual(3.5f, F(c, "CrowdDistance"), 0.001f);
                Assert.AreEqual(3.2f, F(c, "DashDistance"), 0.001f);
            }
            foreach (var name in new[] { "BossSandWorm", "BossMecha" })
                Assert.IsNull(Load<GameObject>(En + name + ".prefab").GetComponent("BossEvade"), name + " is not agile");

            foreach (var name in new[] { "BossSandWorm", "BossCyberSpider", "BossDuoPhysical", "BossMecha", "BossReplica" })
            {
                var c = Load<GameObject>(En + name + ".prefab").GetComponent("BossPhaseShield");
                Assert.IsNotNull(c, name + " has BossPhaseShield");
                Assert.AreEqual(name != "BossReplica", B(c, "TriggerAtThreshold"), name + ": S1-S4 raise at 40%, S5 on rebirth");
                Assert.AreEqual(0.4f, F(c, "HealthThreshold"), 0.001f);
                Assert.AreEqual(4f, F(c, "ChannelDuration"), 0.001f);
                Assert.AreEqual(0.25f, F(c, "RegenFraction"), 0.001f);
                var sh = (Health)Get(c, "ShieldHealthComponent");
                Assert.IsNotNull(sh, name + " shield Health");
                Assert.AreNotSame(sh.gameObject, c.gameObject, "shield Health is a child");
                Assert.AreEqual(DamageDomain.Digital, sh.Domain);
                Assert.AreEqual(80f, sh.MaxHealth, 0.001f);
                var col = sh.GetComponent<Collider>();
                Assert.IsNotNull(col, "shield is targetable");
                Assert.IsFalse(col.isTrigger, "solid, so player shots (which ignore triggers) hit it");
            }
            Assert.IsNull(Load<GameObject>(En + "BossDuoDigital.prefab").GetComponent("BossPhaseShield"));
            var replica = Load<GameObject>(En + "BossReplica.prefab").GetComponent("BossReplica");
            Assert.AreEqual(0.6f, F(replica, "RebirthHealFraction"), 0.001f);
            Assert.AreEqual(1.2f, F(replica, "RebirthInvulnerability"), 0.001f);
        }

        // ------------------------------------------------------------------ evade

        [UnityTest]
        public IEnumerator Evade_PlayerCrowdsBossAtArenaEdge_DashesAndStaysOnNavMesh()
        {
            // 10 x 10 m arena with a baked NavMesh; the boss stands near the +X edge, the player crowds it from inside,
            // so "straight back" would leave the arena.
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(10f, 1f, 10f));
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds(Vector3.zero, new Vector3(12f, 6f, 12f));
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            _navMesh = NavMesh.AddNavMeshData(NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources, bounds, Vector3.zero, Quaternion.identity));
            Physics.SyncTransforms();

            var (player, _) = SpawnPlayer(new Vector3(2.4f, 0f, 0f));
            var boss = Spawn(En + "BossCyberSpider.prefab", new Vector3(4.1f, 0f, 0f));
            var evade = boss.GetComponent("BossEvade");
            SetField(evade, "_nextAllowed", 0f); // skip the spawn grace delay
            Vector3 start = boss.transform.position;

            yield return WaitUntil(() => I(evade, "Evades") >= 1, 3f, "crowded evade");
            Assert.AreEqual("Crowded", (string)Get(evade, "LastReason"));
            Vector3 to = (Vector3)Get(evade, "LastEvadeTo");
            Assert.IsTrue(NavMesh.SamplePosition(to, out NavMeshHit hit, 0.3f, NavMesh.AllAreas), "evade ends on the NavMesh: " + to);
            Assert.LessOrEqual(Mathf.Abs(to.x), 5f, "inside the arena (x)");
            Assert.LessOrEqual(Mathf.Abs(to.z), 5f, "inside the arena (z)");
            Assert.LessOrEqual(Mathf.Abs(boss.transform.position.x), 5f, "boss itself is still inside the arena");
            Assert.GreaterOrEqual(Flat(start, to), 3.2f * 0.6f - 0.05f, "a real dash, not a nudge");
            Assert.Greater(F(evade, "CooldownRemaining"), 7f, "8.5 s cooldown");
            Assert.IsFalse(B(evade, "IsEvading"));
            Assert.IsTrue(((Behaviour)boss.GetComponent("BossCyberSpider")).enabled, "boss pattern resumes after the dash");
            Assert.IsNotNull(boss.transform.Find("EvadeTrail"), "dash leaves a trail cue");
            Object.Destroy(player);
        }

        [UnityTest]
        public IEnumerator Evade_NoNavMesh_WallBehind_NeverDashesThroughWall_AndSustainedDamageTriggers()
        {
            BigFloor();
            Box("Wall", new Vector3(5.6f, 1.5f, 0f), new Vector3(0.4f, 3f, 30f)); // solid wall right behind the boss
            Physics.SyncTransforms();
            var boss = Spawn(En + "BossDuoPhysical.prefab", new Vector3(4.6f, 0f, 0f));
            var (player, _) = SpawnPlayer(new Vector3(-8f, 0f, 0f)); // far: only damage can trigger it
            var h = boss.GetComponent<Health>();
            NoMeterStagger(boss);
            var evade = boss.GetComponent("BossEvade");
            SetField(evade, "_nextAllowed", 0f);
            yield return null;
            Assert.AreEqual(0, I(evade, "Evades"), "no reason to evade yet");

            h.TryDamage(h.MaxHealth * 0.05f, DamageDomain.Physical);
            yield return null;
            h.TryDamage(h.MaxHealth * 0.05f, DamageDomain.Physical); // 10% within the window = sustained damage
            yield return WaitUntil(() => I(evade, "Evades") >= 1, 3f, "damage evade");
            Assert.AreEqual("Damage", (string)Get(evade, "LastReason"));
            Vector3 to = (Vector3)Get(evade, "LastEvadeTo");
            Assert.Less(to.x, 5.6f - 0.2f, "never through the wall");
            Assert.Less(boss.transform.position.x, 5.6f - 0.2f);
            Object.Destroy(player);
        }

        // ------------------------------------------------------------------ phase shield

        [UnityTest]
        public IEnumerator PhaseShield_AtFortyPercent_BlocksBodyDamage_ChannelsAndRegenerates()
        {
            BigFloor();
            var (player, _) = SpawnPlayer(new Vector3(0f, 0f, -14f));
            var boss = Spawn(En + "BossMecha.prefab", new Vector3(0f, 0f, 0f));
            NoMeterStagger(boss);
            var h = boss.GetComponent<Health>();
            var shield = boss.GetComponent("BossPhaseShield");
            var stagger = boss.GetComponent("BossStagger");
            var mecha = (Behaviour)boss.GetComponent("BossMecha");
            yield return null;

            Assert.IsFalse(B(shield, "IsShieldActive"));
            Assert.AreEqual(0f, F(shield, "ShieldNormalized"), 0.001f);
            h.TryDamage(h.MaxHealth * 0.5f, DamageDomain.Physical);
            yield return null;
            Assert.IsFalse(B(shield, "IsShieldActive"), "not above 40%");

            h.TryDamage(h.CurrentHealth - h.MaxHealth * 0.38f, DamageDomain.Physical);
            yield return WaitUntil(() => B(shield, "IsShieldActive"), 2f, "shield at 40%");
            float hpAtShield = h.CurrentHealth;
            Assert.IsTrue(B(shield, "IsRegenerating"));
            Assert.AreEqual(1f, F(shield, "ShieldNormalized"), 0.001f, "full 80 shield HP");
            Assert.AreEqual(80f, F(shield, "ShieldCurrent"), 0.001f);
            Assert.IsTrue(h.IsInvulnerable, "body invulnerable while shielded");
            Assert.IsFalse(h.TryDamage(50f, DamageDomain.Physical), "body blocks damage");
            Assert.IsFalse(h.TryDamageAnyDomain(50f), "even any-domain hits on the body are blocked");
            Assert.AreEqual(hpAtShield, h.CurrentHealth, 0.001f);
            Assert.IsFalse(mecha.enabled, "boss braces / channels instead of attacking");
            var bubble = boss.transform.Find("Bubble").GetComponent<Renderer>();
            Assert.IsTrue(bubble.enabled, "visible bubble");
            Assert.IsFalse((bool)Call(shield, "Raise"), "once per fight");

            yield return WaitUntil(() => !B(shield, "IsShieldActive"), 5f, "channel ends");
            Assert.IsTrue(B(shield, "RegenCompleted"));
            Assert.IsFalse(B(shield, "ShieldBroken"));
            Assert.AreEqual(hpAtShield + h.MaxHealth * 0.25f, h.CurrentHealth, 0.5f, "+25% MaxHealth via TryHeal");
            Assert.IsFalse(h.IsInvulnerable);
            Assert.IsFalse(bubble.enabled);
            Assert.AreEqual(2, I(stagger, "CurrentPhase"), "enraged Phase 2");
            Assert.IsTrue(B(shield, "IsEnraged"));
            yield return null;
            Assert.IsTrue(mecha.enabled, "boss resumes");
            Assert.IsTrue(h.TryDamage(10f, DamageDomain.Physical), "body takes damage again");
            Object.Destroy(player);
        }

        [UnityTest]
        public IEnumerator PhaseShield_BrokenByDigitalAndAnyDomainDamage_CancelsRegen_AndStaggers()
        {
            BigFloor();
            var (player, _) = SpawnPlayer(new Vector3(0f, 0f, -14f));
            var boss = Spawn(En + "BossCyberSpider.prefab", new Vector3(0f, 0f, 0f));
            NoMeterStagger(boss);
            ((Behaviour)boss.GetComponent("BossEvade")).enabled = false;
            var h = boss.GetComponent<Health>();
            var shield = boss.GetComponent("BossPhaseShield");
            var stagger = boss.GetComponent("BossStagger");
            yield return null;

            h.TryDamage(h.MaxHealth * 0.65f, DamageDomain.Physical);
            yield return WaitUntil(() => B(shield, "IsShieldActive"), 2f, "shield at 40%");
            float hpAtShield = h.CurrentHealth;
            var sh = (Health)Get(shield, "ShieldHealthComponent");
            Assert.IsTrue(sh.gameObject.activeInHierarchy, "shield Health is live and targetable");

            Assert.IsFalse(sh.TryDamage(30f, DamageDomain.Physical), "physical shots do not shred the digital shield");
            Assert.IsTrue(sh.TryDamage(30f, DamageDomain.Digital), "partner / Resonance Surge damage shreds it");
            Assert.AreEqual(50f / 80f, F(shield, "ShieldNormalized"), 0.01f);
            Assert.IsTrue(sh.TryDamageAnyDomain(20f), "Soul Overcharge shreds it");
            Assert.AreEqual(30f / 80f, F(shield, "ShieldNormalized"), 0.01f);
            Assert.IsFalse(B(stagger, "IsStaggered"));

            Assert.IsTrue((bool)Call(shield, "DamageShield", 40f), "DamageShield breaks it");
            Assert.IsFalse(B(shield, "IsShieldActive"));
            Assert.IsFalse(B(shield, "IsRegenerating"), "regen cancelled");
            Assert.IsTrue(B(shield, "ShieldBroken"));
            Assert.IsTrue(B(stagger, "IsStaggered"), "shatter -> STAGGERED");
            Assert.AreEqual(2.5f, F(stagger, "MeleeDamageMultiplier"), 0.001f, "x2.5 melee window");
            Assert.IsFalse(h.IsInvulnerable);
            Assert.IsFalse(sh.gameObject.activeInHierarchy, "shattered shield is gone");
            Assert.IsFalse((bool)Call(shield, "DamageShield", 10f));
            Assert.IsFalse(((Behaviour)boss.GetComponent("BossCyberSpider")).enabled, "paused while staggered");

            yield return new WaitForSeconds(4.3f);
            Assert.IsFalse(B(shield, "RegenCompleted"), "no regen after a break");
            Assert.AreEqual(hpAtShield, h.CurrentHealth, 0.001f, "no heal");
            Assert.IsFalse(B(stagger, "IsStaggered"), "stagger recovers");
            Assert.IsTrue(((Behaviour)boss.GetComponent("BossCyberSpider")).enabled, "boss resumes after the stagger");
            Assert.IsTrue(h.TryDamage(10f, DamageDomain.Physical));
            Object.Destroy(player);
        }

        [UnityTest]
        public IEnumerator PhaseShield_PartnerAutoAttacksTargetAndShredTheShield()
        {
            BigFloor();
            var boss = Spawn(En + "BossDuoPhysical.prefab", new Vector3(300f, 0f, 0f));
            NoMeterStagger(boss);
            ((Behaviour)boss.GetComponent("BossEvade")).enabled = false;
            var h = boss.GetComponent<Health>();
            var shield = boss.GetComponent("BossPhaseShield");
            yield return null;
            h.TryDamage(h.MaxHealth * 0.65f, DamageDomain.Physical);
            yield return WaitUntil(() => B(shield, "IsShieldActive"), 2f, "shield");

            var partner = Spawn(PartnerPath, boss.transform.position + new Vector3(-3f, 0f, 0f));
            var auto = partner.GetComponent("PartnerAutoAttack");
            yield return WaitUntil(() => F(shield, "ShieldNormalized") < 1f || !B(shield, "IsShieldActive"), 3.5f, "partner hits the shield");
            var sh = (Health)Get(shield, "ShieldHealthComponent");
            Assert.IsTrue(B(shield, "ShieldBroken") || F(shield, "ShieldNormalized") < 1f, "partner damage lands on the shield");
            Assert.AreSame(sh, Get(auto, "CurrentTarget"), "the partner targets the boss's digital shield");
        }

        // ------------------------------------------------------------------ S5 rebirth

        static void CountRebirth(object _) => s_rebirths++;

        [UnityTest]
        public IEnumerator Replica_FirstFatalHit_RebirthsAtSixtyPercent_ThenDiesOnSecondKill()
        {
            BigFloor();
            var (player, _) = SpawnPlayer(new Vector3(503f, 0f, 0f));
            var boss = Spawn(En + "BossReplica.prefab", new Vector3(506f, 0f, 0f));
            ((Behaviour)boss.GetComponent("BossEvade")).enabled = false;
            NoMeterStagger(boss);
            var h = boss.GetComponent<Health>();
            var rep = boss.GetComponent("BossReplica");
            var shield = boss.GetComponent("BossPhaseShield");
            var stagger = boss.GetComponent("BossStagger");
            EventInfo ev = rep.GetType().GetEvent("RebirthTriggered");
            var handler = Delegate.CreateDelegate(ev.EventHandlerType, typeof(CombatBossPhase2PlayModeTests).GetMethod(nameof(CountRebirth), BindingFlags.NonPublic | BindingFlags.Static));
            ev.AddEventHandler(rep, handler);
            yield return null;

            h.TryDamage(h.MaxHealth * 0.5f, DamageDomain.Physical);
            yield return null;
            Assert.IsFalse(B(shield, "IsShieldActive"), "S5 shield is not threshold-triggered");
            float playerStart = Flat(player.transform.position, boss.transform.position);

            Assert.IsTrue(h.TryDamage(h.MaxHealth * 10f, DamageDomain.Physical), "fatal hit is accepted...");
            Assert.IsFalse(h.IsDead, "...but cancelled once");
            Assert.IsTrue(B(rep, "HasRebirthed"));
            Assert.AreEqual(1, s_rebirths, "RebirthTriggered raised");
            Assert.AreEqual(h.MaxHealth * 0.6f, h.CurrentHealth, 0.5f, "reborn at 60% MaxHealth");
            Assert.IsTrue(h.IsInvulnerable, "rebirth i-frames");
            Assert.IsFalse(h.TryDamage(100f, DamageDomain.Physical), "invulnerable during the shockwave");
            Assert.AreEqual(2, I(stagger, "CurrentPhase"), "Phase 2");
            var aura = boss.transform.Find("RebirthAura").GetComponent<Renderer>();
            Assert.IsTrue(aura.enabled, "crimson aura on");

            yield return new WaitForSeconds(0.6f);
            Assert.Greater(Flat(player.transform.position, boss.transform.position), playerStart + 1f, "shockwave pushes the player back");

            yield return WaitUntil(() => B(shield, "IsShieldActive"), 1.5f, "Phase Shield after the i-frames");
            Assert.IsTrue(h.IsInvulnerable, "shield keeps the body invulnerable");
            Assert.IsTrue((bool)Call(shield, "DamageShield", 1000f));
            Assert.IsTrue(B(stagger, "IsStaggered"), "broken shield staggers the replica");
            Assert.IsFalse(h.IsInvulnerable);

            Assert.IsTrue(h.TryDamage(h.MaxHealth * 10f, DamageDomain.Physical));
            Assert.IsTrue(h.IsDead, "second kill is final");
            Assert.AreEqual(1, s_rebirths, "rebirth happens once per fight");
            ev.RemoveEventHandler(rep, handler);
        }

        [UnityTest]
        public IEnumerator Replica_Reborn_ChainsDashRailIntoComboFaster()
        {
            BigFloor();
            var (player, _) = SpawnPlayer(new Vector3(700f, 0f, 0f));
            var boss = Spawn(En + "BossReplica.prefab", new Vector3(706f, 0f, 0f));
            ((Behaviour)boss.GetComponent("BossEvade")).enabled = false;
            NoMeterStagger(boss);
            var h = boss.GetComponent<Health>();
            var rep = boss.GetComponent("BossReplica");
            var shield = boss.GetComponent("BossPhaseShield");
            yield return null;
            h.TryDamage(h.MaxHealth * 10f, DamageDomain.Physical);
            Assert.IsTrue(B(rep, "HasRebirthed"));
            yield return WaitUntil(() => B(shield, "IsShieldActive"), 2f, "shield");
            Call(shield, "DamageShield", 1000f);
            yield return WaitUntil(() => I(rep, "RebirthChains") >= 1, 14f, "reborn dash -> rail chain flows into a combo");
            Assert.GreaterOrEqual(I(rep, "ChainedDashRails"), 3, "longer dash/rail chain after rebirth");
            Assert.IsFalse(h.IsDead);
            Object.Destroy(player);
        }
    }
}
