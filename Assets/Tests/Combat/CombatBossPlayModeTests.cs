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
    /// Bosses: BossStagger (meter, 2.8 s stun that pauses the boss, x2.5 melee window, Phase 2 at 50% HP),
    /// the five multi-phase boss prefabs and their attack patterns (phase 1 and phase 2), and the partner's
    /// Last Stand offline hook and Bond Mark. COMBAT scripts live in Assembly-CSharp, so they are reached
    /// by reflection.
    /// </summary>
    public class CombatBossPlayModeTests
    {
        const string En = "Assets/Prefabs/Enemies/";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";

        Scene _scene;

        static Type T(string name) => Type.GetType(name + ", Assembly-CSharp");
        static readonly Type StaggerType = T("TheBond.Enemies.BossStagger");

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
        static int GetInt(object o, string prop) => (int)Get(o, prop);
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

        (GameObject go, Health health) SpawnPlayer(Vector3 at, float extraHealth = 2000f)
        {
            var p = Spawn(PlayerPath, at);
            p.GetComponent<PlayerMotor>().MoveInputOverride = Vector2.zero;
            var h = p.GetComponent<Health>();
            h.IncreaseMaxHealth(extraHealth);
            return (p, h);
        }

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("Boss_" + Guid.NewGuid().ToString("N"));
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
            Time.timeScale = 1f;
            foreach (var root in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t != null && t.parent == null).ToList())
            {
                string n = root.name;
                if (n.StartsWith("PRJ_") || n.StartsWith("PlayerProjectile") || n.StartsWith("FX_") || n.StartsWith("VFX_") || n.StartsWith("CombatSfx_") || n.StartsWith("Loot") || n.StartsWith("Telegraph"))
                    Object.Destroy(root.gameObject);
            }
            yield return null;
        }

        // ------------------------------------------------------------------ prefabs

        [Test]
        public void BossPrefabs_HaveHealthDomainStaggerAndModel()
        {
            var specs = new (string file, float hp, DamageDomain domain, string behaviour, string display)[]
            {
                ("BossSandWorm", 540f, DamageDomain.Physical, "BossSandWorm", "DUNE-WORM"),
                ("BossCyberSpider", 600f, DamageDomain.Physical, "BossCyberSpider", "ARACHNE-02"),
                ("BossDuoPhysical", 390f, DamageDomain.Physical, "BossTwinVanguard", "TWIN VANGUARD"),
                ("BossDuoDigital", 390f, DamageDomain.Digital, "BossTwinVanguard", "TWIN VANGUARD"),
                ("BossMecha", 720f, DamageDomain.Physical, "BossMecha", "TITAN-MECH"),
                ("BossReplica", 780f, DamageDomain.Physical, "BossReplica", "MIRROR OPERATIVE"),
            };
            foreach (var s in specs)
            {
                var prefab = Load<GameObject>(En + s.file + ".prefab");
                var h = prefab.GetComponent<Health>();
                Assert.AreEqual(s.hp, h.MaxHealth, 0.01f, s.file + " HP");
                Assert.AreEqual(s.domain, h.Domain, s.file + " domain");
                Assert.IsNotNull(prefab.GetComponent("BossStagger"), s.file + " BossStagger");
                Assert.IsNotNull(prefab.GetComponent(s.behaviour), s.file + " " + s.behaviour);
                var boss = prefab.GetComponent("EnemyBoss");
                Assert.IsNotNull(boss, s.file + " EnemyBoss");
                Assert.AreEqual(s.display, Get(boss, "BossDisplayName"), s.file + " display name");
                Assert.IsNull(prefab.GetComponent("EnemyContactAttack"), s.file + " should attack with its own patterns");
                Transform model = prefab.transform.Find("Model");
                Assert.IsNotNull(model, s.file + " Model slot");
                Assert.Greater(model.GetComponentsInChildren<Renderer>(true).Length, 0, s.file + " model renderers");
            }
            var mecha = Load<GameObject>(En + "BossMecha.prefab").transform.Find("Model/CHR_HeavyMech");
            Assert.IsNotNull(mecha, "TITAN-MECH uses CHR_HeavyMech");
            Assert.AreEqual(1.45f, mecha.localScale.x, 0.01f);
            var replica = Load<GameObject>(En + "BossReplica.prefab").transform.Find("Model/CHR_Anim_Operative");
            Assert.IsNotNull(replica, "MIRROR OPERATIVE uses the operative model");
            Assert.IsNotNull(replica.GetComponent<Animator>().runtimeAnimatorController, "replica animator controller");
            foreach (var old in new[] { "SectorBossEnemy", "DigitalBossEnemy" })
                Assert.IsNotNull(Load<GameObject>(En + old + ".prefab").GetComponent("BossStagger"), old + " BossStagger");
        }

        // ------------------------------------------------------------------ stagger + phases

        [UnityTest]
        public IEnumerator Stagger_FillsFromHits_StunsPausesAndRecovers_ThenPhaseTwoAtHalfHealth()
        {
            var boss = Spawn(En + "BossSandWorm.prefab", new Vector3(50f, 0f, 50f));
            var h = boss.GetComponent<Health>();
            var stagger = boss.GetComponent("BossStagger");
            var worm = (Behaviour)boss.GetComponent("BossSandWorm");
            var phases = new List<int>();
            EventInfo ev = StaggerType.GetEvent("PhaseChanged");
            Action<Component, int> onPhase = (_, p) => phases.Add(p);
            var handler = Delegate.CreateDelegate(ev.EventHandlerType, onPhase.Target, onPhase.Method);
            ev.AddEventHandler(stagger, handler);
            yield return null;

            Assert.AreEqual(1, GetInt(stagger, "CurrentPhase"));
            Assert.AreEqual(0f, (float)Get(stagger, "Stagger01"), 0.001f);
            Assert.AreEqual(1f, (float)Get(stagger, "MeleeDamageMultiplier"), 0.001f);

            h.TryDamage(30f, DamageDomain.Physical);
            yield return null;
            float partial = (float)Get(stagger, "Stagger01");
            Assert.That(partial, Is.GreaterThan(0.2f).And.LessThan(1f), "ranged hits build the meter");
            Assert.IsFalse((bool)Get(stagger, "IsStaggered"));

            h.TryDamage(75f, DamageDomain.Physical);
            yield return null;
            Assert.IsTrue((bool)Get(stagger, "IsStaggered"), "meter full -> staggered");
            Assert.AreEqual(2.5f, (float)Get(stagger, "MeleeDamageMultiplier"), 0.001f);
            Assert.AreEqual(2.8f, (float)Get(stagger, "StaggerDuration"), 0.001f);
            Assert.IsFalse(worm.enabled, "the boss pattern pauses while staggered");
            Assert.IsFalse(((Behaviour)boss.GetComponent("EnemyPursuer")).enabled, "movement pauses while staggered");
            Assert.AreEqual(1, GetInt(stagger, "StaggerCount"));

            yield return new WaitForSeconds(3f);
            Assert.IsFalse((bool)Get(stagger, "IsStaggered"), "recovers after 2.8 s");
            Assert.IsTrue(worm.enabled, "the boss pattern resumes");
            Assert.AreEqual(1f, (float)Get(stagger, "MeleeDamageMultiplier"), 0.001f);
            Assert.AreEqual(1, GetInt(stagger, "CurrentPhase"), "still phase 1 above 50%");

            h.TryDamage(h.CurrentHealth - h.MaxHealth * 0.45f, DamageDomain.Physical);
            yield return null;
            Assert.AreEqual(2, GetInt(stagger, "CurrentPhase"), "phase 2 at 50% HP");
            CollectionAssert.AreEqual(new[] { 2 }, phases);
            ev.RemoveEventHandler(stagger, handler);
        }

        // ------------------------------------------------------------------ DUNE-WORM

        [UnityTest]
        public IEnumerator SandWorm_Burrows_Untargetable_TelegraphsAndEruptsUnderPlayer_PhaseTwoDoubles()
        {
            var (player, ph) = SpawnPlayer(new Vector3(100f, 0f, 0f));
            var boss = Spawn(En + "BossSandWorm.prefab", new Vector3(106f, 0f, 0f));
            var worm = boss.GetComponent("BossSandWorm");
            var bh = boss.GetComponent<Health>();
            SetField(worm, "chaseTime", 0.3f);
            SetField(worm, "recoverTime", 0.2f);

            yield return WaitUntil(() => (bool)Get(worm, "IsBurrowed"), 3f, "burrow");
            Assert.IsTrue(bh.IsInvulnerable, "burrowed worm is untargetable");
            Assert.IsFalse(bh.TryDamage(10f, DamageDomain.Physical), "shots do nothing while burrowed");
            yield return WaitUntil(() => Get(worm, "State").ToString() == "Telegraph", 2f, "telegraph");
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.GetComponent("TelegraphMarker") != null), "amber eruption ring telegraphed");

            float before = ph.CurrentHealth;
            yield return WaitUntil(() => GetInt(worm, "Eruptions") >= 1, 3f, "eruption");
            Assert.Less(Flat((Vector3)Get(worm, "LastEruptionPoint"), player.transform.position), 1.5f, "erupts under the player");
            Assert.GreaterOrEqual(GetInt(worm, "EruptionHits"), 1);
            Assert.Less(ph.CurrentHealth, before, "eruption damages the player");
            Assert.GreaterOrEqual(GetInt(worm, "ProjectilesFired"), 8, "radial bolt burst");
            yield return null;
            Assert.IsFalse(bh.IsInvulnerable, "surfaced worm can be hit again");
            Assert.AreEqual(0, GetInt(worm, "DoubleEruptions"), "phase 1 erupts once per cycle");

            Call(boss.GetComponent("BossStagger"), "EnterPhase", 2);
            int eruptions = GetInt(worm, "Eruptions");
            yield return WaitUntil(() => GetInt(worm, "DoubleEruptions") >= 1, 14f, "phase-2 double eruption");
            yield return WaitUntil(() => GetInt(worm, "Eruptions") >= eruptions + 2, 3f, "second eruption");
        }

        // ------------------------------------------------------------------ ARACHNE-02

        [UnityTest]
        public IEnumerator CyberSpider_Strafes_WebsSlowPlayer_LeapSlams_PhaseTwoTripleWebFasterLeaps()
        {
            var (player, ph) = SpawnPlayer(new Vector3(200f, 0f, 0f));
            var stats = player.GetComponent<PlayerStats>();
            var boss = Spawn(En + "BossCyberSpider.prefab", new Vector3(207f, 0f, 0f));
            var spider = boss.GetComponent("BossCyberSpider");
            SetField(spider, "attackInterval", 0.5f);
            SetField(spider, "recoverTime", 0.2f);
            Vector3 start = boss.transform.position;

            yield return WaitUntil(() => GetInt(spider, "WebShots") >= 1, 4f, "web shot");
            Assert.Greater(Flat(boss.transform.position, start), 0.2f, "scurries while strafing");
            Assert.AreEqual(1, GetInt(spider, "WebPoolsSpawned"));
            var poolType = T("TheBond.Enemies.BossWebPool");
            Assert.AreEqual(1, Object.FindObjectsByType(poolType, FindObjectsSortMode.None).Length, "web pool spawned");
            yield return WaitUntil(() => stats.HasStatus("boss_web_slow"), 1f, "web slow on the player");
            Assert.Less(stats.MoveSpeedMultiplier, 0.9f, "player is slowed inside the web");

            float before = ph.CurrentHealth;
            yield return WaitUntil(() => GetInt(spider, "Leaps") >= 1, 4f, "leap slam");
            Assert.GreaterOrEqual(GetInt(spider, "SlamHits"), 1, "slam lands on the standing player");
            Assert.Less(ph.CurrentHealth, before);
            float p1Leap = (float)Get(spider, "CurrentLeapTelegraph");

            Call(boss.GetComponent("BossStagger"), "EnterPhase", 2);
            Assert.Less((float)Get(spider, "CurrentLeapTelegraph"), p1Leap, "phase 2 leaps faster");
            yield return WaitUntil(() => GetInt(spider, "TripleWebs") >= 1, 5f, "triple web");
            Assert.GreaterOrEqual(Object.FindObjectsByType(poolType, FindObjectsSortMode.None).Length, 3, "three pools");
        }

        // ------------------------------------------------------------------ TWIN VANGUARD

        [UnityTest]
        public IEnumerator TwinVanguard_FlanksOppositeSides_SurvivorEnragesWhenTwinDies()
        {
            var (player, _) = SpawnPlayer(new Vector3(300f, 0f, 0f));
            var phys = Spawn(En + "BossDuoPhysical.prefab", new Vector3(304f, 0f, 1f));
            var digi = Spawn(En + "BossDuoDigital.prefab", new Vector3(300f, 0f, 5f));
            var pt = phys.GetComponent("BossTwinVanguard");
            var dt = digi.GetComponent("BossTwinVanguard");
            yield return null;
            yield return null;
            Assert.AreSame(dt, Get(pt, "Twin"), "twins link up");
            Assert.AreSame(pt, Get(dt, "Twin"));

            yield return new WaitForSeconds(0.3f);
            Vector3 target = player.transform.position;
            Vector3 goal = (Vector3)Get(pt, "FlankGoal");
            Vector3 toGoal = goal - target; toGoal.y = 0f;
            Vector3 toTwin = digi.transform.position - target; toTwin.y = 0f;
            Assert.Less(Vector3.Dot(toGoal.normalized, toTwin.normalized), -0.3f, "flanks the far side from its twin");
            yield return WaitUntil(() => GetInt(pt, "ProjectilesFired") >= 1, 4f, "twin fires bursts");

            float baseSpeed = (float)Get(dt, "CurrentMoveSpeed");
            float baseInterval = (float)Get(dt, "CurrentBurstInterval");
            Assert.IsFalse((bool)Get(dt, "IsEnraged"));
            phys.GetComponent<Health>().TryDamage(9999f, DamageDomain.Physical);
            yield return null;
            Assert.IsTrue((bool)Get(dt, "IsEnraged"), "survivor enrages");
            Assert.AreEqual(1.35f, (float)Get(dt, "SpeedMultiplier"), 0.001f);
            Assert.AreEqual(1.35f, (float)Get(dt, "FireRateMultiplier"), 0.001f);
            Assert.AreEqual(baseSpeed * 1.35f, (float)Get(dt, "CurrentMoveSpeed"), 0.01f);
            Assert.AreEqual(baseInterval / 1.35f, (float)Get(dt, "CurrentBurstInterval"), 0.01f);
            Assert.AreEqual(2, GetInt(digi.GetComponent("BossStagger"), "CurrentPhase"), "enrage is phase 2");
            var aura = digi.transform.Find("AuraLight").GetComponent<Light>();
            Assert.IsTrue(aura.enabled, "enrage aura");
            Assert.Greater(aura.color.b, aura.color.g, "violet aura on the digital twin");
        }

        // ------------------------------------------------------------------ TITAN-MECH

        [UnityTest]
        public IEnumerator Mecha_TelegraphedSweepingLaser_DodgeableByIFrames_CannonSpread_PhaseTwoDoubleSweep()
        {
            var (player, ph) = SpawnPlayer(new Vector3(400f, 0f, 0f));
            var boss = Spawn(En + "BossMecha.prefab", new Vector3(407f, 0f, 0f));
            var mecha = boss.GetComponent("BossMecha");
            SetField(mecha, "chaseTime", 0.3f);
            SetField(mecha, "recoverTime", 0.2f);

            // First sweep with the player holding i-frames (as during a dash): the beam passes through.
            ph.IsInvulnerable = true;
            float before = ph.CurrentHealth;
            yield return WaitUntil(() => Get(mecha, "State").ToString() == "LaserTelegraph", 3f, "laser telegraph");
            yield return WaitUntil(() => (bool)Get(mecha, "IsLaserActive"), 2f, "laser sweep");
            yield return WaitUntil(() => !(bool)Get(mecha, "IsLaserActive"), 3f, "sweep end");
            Assert.AreEqual(1, GetInt(mecha, "Sweeps"));
            Assert.AreEqual(0, GetInt(mecha, "LaserHits"), "i-frames dodge the laser");
            Assert.AreEqual(before, ph.CurrentHealth, 0.001f);
            ph.IsInvulnerable = false;

            int fired = GetInt(mecha, "ProjectilesFired");
            yield return WaitUntil(() => GetInt(mecha, "CannonVolleys") >= 1, 4f, "cannon spread");
            Assert.AreEqual(fired + 5, GetInt(mecha, "ProjectilesFired"), "5-pellet cannon spread");

            yield return WaitUntil(() => GetInt(mecha, "Sweeps") >= 2 && !(bool)Get(mecha, "IsLaserActive"), 6f, "second sweep");
            Assert.GreaterOrEqual(GetInt(mecha, "LaserHits"), 1, "the sweep hits a player without i-frames");
            Assert.Less(ph.CurrentHealth, before);
            Assert.AreEqual(0, GetInt(mecha, "DoubleSweeps"));

            Call(boss.GetComponent("BossStagger"), "EnterPhase", 2);
            yield return WaitUntil(() => GetInt(mecha, "DoubleSweeps") >= 1, 12f, "phase-2 double sweep");
        }

        // ------------------------------------------------------------------ MIRROR OPERATIVE

        [UnityTest]
        public IEnumerator Replica_DashRailShotgunAndSlash_PhaseTwoChainsDashIntoRail()
        {
            var (player, ph) = SpawnPlayer(new Vector3(500f, 0f, 0f));
            var boss = Spawn(En + "BossReplica.prefab", new Vector3(506f, 0f, 0f));
            var rep = boss.GetComponent("BossReplica");
            SetField(rep, "decideInterval", 0.3f);
            SetField(rep, "recoverTime", 0.15f);
            var anim = boss.GetComponentInChildren<Animator>();
            Assert.IsNotNull(anim.runtimeAnimatorController);

            yield return WaitUntil(() => GetInt(rep, "Dashes") >= 1 && GetInt(rep, "RailShots") >= 1 && GetInt(rep, "ShotgunVolleys") >= 1, 8f, "dash, rail and shotgun");
            Assert.GreaterOrEqual(GetInt(rep, "RailHits"), 1, "telegraphed rail hits a standing player");
            Assert.Less(ph.CurrentHealth, ph.MaxHealth);
            Assert.AreEqual(0, GetInt(rep, "ChainedDashRails"), "phase 1 does not chain");

            // Close range: slash.
            player.GetComponent<CharacterController>().enabled = false;
            player.transform.position = boss.transform.position + boss.transform.forward * 1.2f;
            player.GetComponent<CharacterController>().enabled = true;
            yield return WaitUntil(() => GetInt(rep, "Slashes") >= 1, 4f, "close slash");
            Assert.GreaterOrEqual(GetInt(rep, "SlashHits"), 1);

            player.GetComponent<CharacterController>().enabled = false;
            player.transform.position = boss.transform.position + Vector3.left * 6f;
            player.GetComponent<CharacterController>().enabled = true;
            Call(boss.GetComponent("BossStagger"), "EnterPhase", 2);
            yield return WaitUntil(() => GetInt(rep, "ChainedDashRails") >= 2, 10f, "phase-2 chained dash + rail");
        }

        // ------------------------------------------------------------------ difficulty + new patterns

        static float Field(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) return Convert.ToSingle(f.GetValue(o));
            }
            Assert.Fail(name + " missing"); return 0f;
        }

        [Test]
        public void Bosses_HitHarderAndAttackSooner()
        {
            // ~+30% damage, ~-25% cooldowns versus the first boss pass.
            var expect = new (string prefab, string comp, string field, float value)[]
            {
                ("BossSandWorm", "BossSandWorm", "eruptionDamage", 34f), ("BossSandWorm", "BossSandWorm", "chaseTime", 1.95f), ("BossSandWorm", "BossSandWorm", "recoverTime", 0.68f),
                ("BossCyberSpider", "BossCyberSpider", "slamDamage", 31f), ("BossCyberSpider", "BossCyberSpider", "attackInterval", 1.35f),
                ("BossDuoPhysical", "BossTwinVanguard", "burstInterval", 1.28f), ("BossDuoDigital", "BossTwinVanguard", "burstInterval", 1.28f),
                ("BossMecha", "BossMecha", "laserDamage", 39f), ("BossMecha", "BossMecha", "chaseTime", 1.65f),
                ("BossReplica", "BossReplica", "railDamage", 36f), ("BossReplica", "BossReplica", "slashDamage", 29f), ("BossReplica", "BossReplica", "decideInterval", 1.12f),
            };
            foreach (var e in expect)
                Assert.AreEqual(e.value, Field(Load<GameObject>(En + e.prefab + ".prefab").GetComponent(e.comp), e.field), 0.001f, e.prefab + "." + e.field);
            foreach (var b in new[] { "BossSandWorm", "BossCyberSpider", "BossDuoPhysical", "BossDuoDigital", "BossMecha", "BossReplica" })
                Assert.GreaterOrEqual(Field(Load<GameObject>(En + b + ".prefab").GetComponent("BossBehaviour"), "boltDamage"), 12f * 1.3f, b + " bolts hit ~30% harder");
        }

        [UnityTest]
        public IEnumerator SandWorm_SeismicLineSurge_ThreeTremorsChaseAlongHeading_DodgeableByIFrames()
        {
            var (player, ph) = SpawnPlayer(new Vector3(1100f, 0f, 0f));
            var cc = player.GetComponent<CharacterController>();
            var boss = Spawn(En + "BossSandWorm.prefab", new Vector3(1100f, 0f, -7f));
            var worm = boss.GetComponent("BossSandWorm");
            SetField(worm, "chaseTime", 0.3f);
            SetField(worm, "_cycles", 1); // next cycle = surge
            ph.IsInvulnerable = true;     // dash i-frames
            float before = ph.CurrentHealth;
            bool sawTelegraph = false;
            float end = Time.time + 5f;
            while (GetInt(worm, "SurgeTremorsErupted") < 3 && Time.time < end)
            {
                cc.Move(Vector3.right * 3f * Time.deltaTime); // the player runs along +X
                if ((bool)Get(worm, "IsSurging") && Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.GetComponent("TelegraphMarker") != null)) sawTelegraph = true;
                yield return null;
            }
            Assert.AreEqual(1, GetInt(worm, "SurgeLines"));
            Assert.AreEqual(3, GetInt(worm, "SurgeTremorsErupted"), "three sequential tremors");
            Assert.IsTrue(sawTelegraph, "each tremor is telegraphed by a floor ring");
            var pts = (List<Vector3>)Get(worm, "LastSurgePoints");
            Assert.AreEqual(3, pts.Count);
            Assert.Less(pts[0].x, pts[1].x); Assert.Less(pts[1].x, pts[2].x);
            Assert.Greater(pts[2].x - pts[0].x, 1.5f, "tremors chase along the player's heading");
            Assert.AreEqual(0, GetInt(worm, "SurgeHits"), "i-frames dodge the tremors");
            Assert.AreEqual(before, ph.CurrentHealth, 0.001f);

            // A standing, vulnerable player is caught by the line.
            ph.IsInvulnerable = false;
            SetField(worm, "_cycles", 1);
            int lines = GetInt(worm, "SurgeLines");
            yield return WaitUntil(() => GetInt(worm, "SurgeLines") > lines && !(bool)Get(worm, "IsSurging"), 8f, "second surge");
            Assert.GreaterOrEqual(GetInt(worm, "SurgeHits"), 1);
            Assert.Less(ph.CurrentHealth, before);
        }

        [UnityTest]
        public IEnumerator CyberSpider_VenomBoltRing_CrouchTelegraph_Rotating10Bolts_PhaseTwoDoubleRing()
        {
            var (player, _) = SpawnPlayer(new Vector3(1200f, 0f, 0f));
            var boss = Spawn(En + "BossCyberSpider.prefab", new Vector3(1207f, 0f, 0f));
            var spider = boss.GetComponent("BossCyberSpider");
            SetField(spider, "attackInterval", 0.3f);
            SetField(spider, "_ringNext", true);
            yield return WaitUntil(() => (bool)Get(spider, "IsCrouching"), 3f, "crouch telegraph");
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.GetComponent("TelegraphMarker") != null), "warning ring while crouched");
            int fired = GetInt(spider, "ProjectilesFired");
            yield return WaitUntil(() => GetInt(spider, "VenomRings") >= 1, 3f, "venom ring");
            Assert.AreEqual(10, GetInt(spider, "VenomBolts"), "10-bolt ring");
            Assert.AreEqual(fired + 10, GetInt(spider, "ProjectilesFired"));
            var bolts = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.parent == null && t.name.StartsWith("PRJ_")).ToList();
            Assert.GreaterOrEqual(bolts.Count, 8, "bolts in flight");
            var angles = bolts.Select(b => Mathf.Atan2(b.position.x - boss.transform.position.x, b.position.z - boss.transform.position.z) * Mathf.Rad2Deg).ToList();
            Assert.Greater(angles.Max() - angles.Min(), 270f, "bolts cover 360 degrees");

            Call(boss.GetComponent("BossStagger"), "EnterPhase", 2);
            SetField(spider, "_ringNext", true);
            int rings = GetInt(spider, "VenomRings");
            yield return WaitUntil(() => GetInt(spider, "VenomRings") >= rings + 2, 6f, "phase-2 double ring");
            Assert.GreaterOrEqual(GetInt(spider, "VenomBolts"), 30);
        }

        [UnityTest]
        public IEnumerator TwinVanguard_CrossfireSyncBarrage_BothFireTogether_StopsWhenOneDies()
        {
            var (player, _) = SpawnPlayer(new Vector3(1300f, 0f, 0f));
            var phys = Spawn(En + "BossDuoPhysical.prefab", new Vector3(1305f, 0f, 0f));
            var digi = Spawn(En + "BossDuoDigital.prefab", new Vector3(1295f, 0f, 0f));
            var pt = phys.GetComponent("BossTwinVanguard");
            var dt = digi.GetComponent("BossTwinVanguard");
            yield return null;
            yield return null;
            foreach (var t in new[] { pt, dt }) { SetField(t, "crossfireInterval", 2f); SetField(t, "_nextCrossfire", Time.time + 0.4f); }
            int fired = GetInt(pt, "ProjectilesFired");
            yield return WaitUntil(() => GetInt(pt, "CrossfireBarrages") >= 1 && GetInt(dt, "CrossfireBarrages") >= 1, 3f, "crossfire");
            Assert.AreEqual((float)Get(pt, "LastCrossfireStart"), (float)Get(dt, "LastCrossfireStart"), 0.0001f, "both twins start together");
            Assert.IsTrue((bool)Get(pt, "IsCrossfiring") && (bool)Get(dt, "IsCrossfiring"));
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.GetComponent("TelegraphMarker") != null), "aim line telegraph");
            yield return WaitUntil(() => !(bool)Get(pt, "IsCrossfiring"), 3f, "barrage end");
            Assert.AreEqual(2, GetInt(pt, "CrossfireWavesFired"), "two alternating waves");
            Assert.GreaterOrEqual(GetInt(pt, "ProjectilesFired") - fired, 10, "converging fans of bolts");

            digi.GetComponent<Health>().TryDamage(9999f, DamageDomain.Digital);
            yield return null;
            int barrages = GetInt(pt, "CrossfireBarrages");
            yield return new WaitForSeconds(2.5f);
            Assert.AreEqual(barrages, GetInt(pt, "CrossfireBarrages"), "no crossfire once a twin is down");
            Assert.IsTrue((bool)Get(pt, "IsEnraged"));
        }

        [UnityTest]
        public IEnumerator Mecha_BarrageSalvo_TelegraphRings_TwoAlternatingWaves()
        {
            var (player, ph) = SpawnPlayer(new Vector3(1400f, 0f, 0f));
            var boss = Spawn(En + "BossMecha.prefab", new Vector3(1407f, 0f, 0f));
            var mecha = boss.GetComponent("BossMecha");
            SetField(mecha, "chaseTime", 0.3f);
            SetField(mecha, "_nextIsCannon", true);
            SetField(mecha, "_nextIsSalvo", true);
            yield return WaitUntil(() => GetInt(mecha, "Salvos") >= 1, 3f, "salvo");
            Assert.AreEqual("SalvoTelegraph", Get(mecha, "State").ToString());
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.GetComponent("TelegraphMarker") != null), "telegraph ring on the target");
            int fired = GetInt(mecha, "ProjectilesFired");
            yield return WaitUntil(() => GetInt(mecha, "SalvoWavesFired") >= 2, 3f, "two waves");
            Assert.AreEqual(fired + 12, GetInt(mecha, "ProjectilesFired"), "2 waves x 6 bolts");
            Assert.AreEqual(0, GetInt(mecha, "Sweeps"), "the salvo ran instead of the laser");
            // The cycle returns to the laser afterwards.
            yield return WaitUntil(() => GetInt(mecha, "Sweeps") >= 1, 5f, "laser after salvo");
        }

        [UnityTest]
        public IEnumerator Replica_TripleDashSlashCombo_ArcTelegraphs_HitsUnlessDodged()
        {
            var (player, ph) = SpawnPlayer(new Vector3(1500f, 0f, 0f));
            var boss = Spawn(En + "BossReplica.prefab", new Vector3(1506f, 0f, 0f));
            var rep = boss.GetComponent("BossReplica");
            SetField(rep, "decideInterval", 0.3f);
            SetField(rep, "_choice", 3);
            bool sawArc = false;
            float end = Time.time + 4f;
            while (GetInt(rep, "ComboSlashes") < 3 && Time.time < end)
            {
                if (GameObject.Find("Telegraph_ReplicaArc") != null) sawArc = true;
                yield return null;
            }
            Assert.AreEqual(1, GetInt(rep, "ComboSequences"));
            Assert.AreEqual(3, GetInt(rep, "ComboSlashes"), "three chained lunge slashes");
            Assert.IsTrue(sawArc, "red arc telegraph before each slash");
            Assert.GreaterOrEqual(GetInt(rep, "ComboHits"), 1, "the combo catches a standing player");
            Assert.Less(ph.CurrentHealth, ph.MaxHealth);
            Assert.Less(FlatMotion(boss.transform.position, player.transform.position), 3f, "lunged in to the player");

            // Dodged with i-frames: no further hits.
            yield return WaitUntil(() => !(bool)Get(rep, "IsComboing"), 2f, "combo end");
            ph.IsInvulnerable = true;
            int hits = GetInt(rep, "ComboHits");
            SetField(rep, "_choice", 3);
            Place(player, boss.transform.position + Vector3.left * 5f);
            yield return WaitUntil(() => GetInt(rep, "ComboSequences") >= 2 && !(bool)Get(rep, "IsComboing"), 6f, "second combo");
            Assert.AreEqual(hits, GetInt(rep, "ComboHits"), "i-frames dodge every slash");
        }

        static float FlatMotion(Vector3 a, Vector3 b) => Flat(a, b);

        static void Place(GameObject player, Vector3 at)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = at;
            cc.enabled = true;
        }

        // ------------------------------------------------------------------ partner hooks

        [UnityTest]
        public IEnumerator Partner_SetOffline_DimsCoreAndTether_PausesAttacks_ThenRecovers()
        {
            var partner = Spawn(PartnerPath, new Vector3(600f, 0f, 0f));
            var auto = partner.GetComponent("PartnerAutoAttack");
            var core = partner.GetComponentInChildren(T("TheBond.Partner.PartnerSurrealCoreMotion"), true);
            var tether = partner.GetComponentInChildren(T("TheBond.Partner.PartnerBondTether"), true);
            Assert.IsNotNull(core); Assert.IsNotNull(tether);
            int attacks = 0;
            EventInfo ev = auto.GetType().GetEvent("Attacked");
            Action<Health> onAttack = _ => attacks++;
            ev.AddEventHandler(auto, onAttack);

            Assert.IsFalse((bool)Get(auto, "IsOffline"));
            Call(auto, "SetOffline", 12f);
            Assert.IsTrue((bool)Get(auto, "IsOffline"));
            Assert.That((float)Get(auto, "OfflineRemaining"), Is.EqualTo(12f).Within(0.1f));
            Assert.IsTrue((bool)Get(core, "IsDimmed"), "core dims");
            Assert.IsTrue((bool)Get(tether, "IsDimmed"), "tether dims");

            var digital = Spawn(En + "DigitalEnemy.prefab", new Vector3(602.5f, 0f, 0f));
            var dh = digital.GetComponent<Health>();
            yield return new WaitForSeconds(1.2f);
            Assert.AreEqual(0, attacks, "no partner attacks while offline");
            Assert.AreEqual(dh.MaxHealth, dh.CurrentHealth, 0.001f);

            Call(auto, "SetOffline", 0f);
            yield return null;
            Assert.IsFalse((bool)Get(auto, "IsOffline"));
            Assert.IsFalse((bool)Get(core, "IsDimmed"));
            Assert.IsFalse((bool)Get(tether, "IsDimmed"));
            yield return WaitUntil(() => attacks > 0, 4f, "attacks resume");
            ev.RemoveEventHandler(auto, onAttack);
        }

        [UnityTest]
        public IEnumerator Partner_BondMarker_MarksPhysicalEnemy_ConsumeAndExpire_RaisesHitEvent_PausedOffline()
        {
            var partner = Spawn(PartnerPath, new Vector3(700f, 0f, 0f));
            var marker = partner.GetComponent("PartnerBondMarker");
            Assert.IsNotNull(marker, "DigitalPartner carries PartnerBondMarker");
            Assert.AreEqual(4f, (float)Get(marker, "Interval"), 0.001f);
            Assert.AreEqual(3.5f, (float)Get(marker, "MarkDuration"), 0.001f);
            var enemy = Spawn(En + "PhysicalEnemy.prefab", new Vector3(703f, 0f, 0f));
            var eh = enemy.GetComponent<Health>();
            var digital = Spawn(En + "DigitalEnemy.prefab", new Vector3(698f, 0f, 3f));
            var digitalHealth = digital.GetComponent<Health>(); // the partner may kill it during the test

            var hits = new List<Health>();
            EventInfo ev = marker.GetType().GetEvent("PartnerHitTarget", BindingFlags.Public | BindingFlags.Static);
            Action<Health, Vector3> onHit = (h, _) => hits.Add(h);
            ev.AddEventHandler(null, onHit);
            try
            {
                yield return null;
                var marked = (Health)Call(marker, "MarkNow");
                Assert.AreSame(eh, marked, "marks the nearby physical enemy, never a digital one");
                Assert.IsTrue((bool)Call(marker, "IsMarked", eh));
                Assert.IsFalse((bool)Call(marker, "IsMarked", digitalHealth));
                Assert.IsNotNull(enemy.transform.Find("FX_BondMark"), "cyan BondMark ring");
                Assert.Contains(eh, hits, "PartnerHitTarget raised for the mark");
                Assert.IsTrue((bool)Call(marker, "ConsumeMark", eh), "Operative hit consumes the mark (Bond Combo)");
                Assert.IsFalse((bool)Call(marker, "ConsumeMark", eh), "only once");
                Assert.IsFalse((bool)Call(marker, "IsMarked", eh));

                // Automatic cadence and expiry (sped up).
                SetField(marker, "interval", 0.4f);
                SetField(marker, "markDuration", 0.5f);
                SetField(marker, "_nextMark", Time.time + 0.4f);
                int placed = GetInt(marker, "MarksPlaced");
                yield return WaitUntil(() => GetInt(marker, "MarksPlaced") > placed, 2f, "automatic mark");
                Assert.IsTrue((bool)Call(marker, "IsMarked", eh));
                yield return new WaitForSeconds(0.65f);
                Assert.IsFalse((bool)Call(marker, "IsMarked", eh), "mark expires");

                // Partner hits on digital enemies are forwarded too.
                yield return WaitUntil(() => hits.Any(x => ReferenceEquals(x, digitalHealth)), 5f, "partner hit event");

                // Offline: no new marks.
                Call(partner.GetComponent("PartnerAutoAttack"), "SetOffline", 5f);
                placed = GetInt(marker, "MarksPlaced");
                yield return new WaitForSeconds(1.2f);
                Assert.AreEqual(placed, GetInt(marker, "MarksPlaced"), "marking pauses while offline");
            }
            finally { ev.RemoveEventHandler(null, onHit); }
        }
    }
}
