using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Final polish wiring: COMBAT's homing Missile Mech in the zone 2 / zone 3 pockets of Sectors 02-05, ART PR #75's
    /// sector decor, and PR #74's floating combat text and boss music driven by the fight.
    /// </summary>
    public class PolishWirePlayModeTests
    {
        static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        static readonly string[] Decor = { "ENV_S1_BrokenArch_8x4", "ENV_S2_NeonSignHanging_4x2", "ENV_S3_OverheadPipeRack_6x2", "ENV_S4_FloatingDataRings_3x3", "ENV_S5_RainCanopyGlass_6x3" };
        static readonly bool[] DecorSolid = { true, false, false, true, false };

        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            yield return null;
        }

        [TearDown]
        public void TearDown() => Time.timeScale = 1f;

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();   // before the HUD's first frame
            yield return null;
            yield return null;
        }

        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static Component Director() => OnFlow("ZoneDirector");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static GameObject Player() => GameObject.Find("Player");
        static Health[] Enemies() => GameObject.Find("Enemies").GetComponentsInChildren<Health>();
        static Health[] Bosses() => Enemies().Where(e => e.GetComponent("EnemyBoss") != null).ToArray();
        static object[] Zones() => ((IEnumerable)Get(Director(), "Zones")).Cast<object>().ToArray();
        static Health[] ZoneEnemies(int zone) => (Health[])Zones()[zone].GetType().GetField("enemies").GetValue(Zones()[zone]);

        static void Teleport(Vector3 position)
        {
            GameObject player = Player();
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator KillZone(int zone)
        {
            foreach (Health e in ZoneEnemies(zone))
                if (e != null && !e.IsDead) e.TryDamage(100000f, e.Domain);
            yield return null;
            yield return null;
        }

        static IEnumerator WakeBoss(string arena)
        {
            yield return KillZone(0);
            yield return KillZone(1);
            Teleport(new Vector3(arena == "FifthArena" ? 60.5f : 66.5f, 0f, 0f));
            for (int f = 0; f < 4; f++) yield return null;
        }

        // ---------------------------------------------------------------- Missile Mech
        [UnityTest]
        public IEnumerator MissileMech_HoldsTheZoneTwoAndThreePocketsOfSectorsTwoToFive([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Health[] mechs = Enemies().Where(e => e.name == "MissileMechEnemy").ToArray();
            if (arena == "FirstArena")
            {
                Assert.AreEqual(0, mechs.Length, "Sector 01 stays a missile-free introduction");
                yield break;
            }
            Assert.AreEqual(2, mechs.Length, "one Missile Mech in zone 2 and one in zone 3");
            Assert.AreEqual(1, mechs.Count(m => ZoneEnemies(1).Contains(m)), "zone 2 pocket");
            Assert.AreEqual(1, mechs.Count(m => ZoneEnemies(2).Contains(m)), "zone 3 (boss climax) pocket");
            foreach (Health mech in mechs)
            {
                Assert.AreEqual(DamageDomain.Physical, mech.Domain);
                var launcher = (Behaviour)mech.GetComponent("MissileLauncherAttack");
                Assert.IsNotNull(launcher);
                Assert.IsFalse(launcher.enabled, "the launcher sleeps until its pocket triggers");
                Assert.IsFalse(((Behaviour)mech.GetComponent("EnemyPursuer")).enabled);
                Assert.IsTrue((bool)Call(OnFlow("SectorLayout"), "Contains", mech.transform.position.x, mech.transform.position.z));
                Assert.IsTrue(NavMesh.SamplePosition(mech.transform.position, out _, 0.8f, NavMesh.AllAreas), $"{arena}: {mech.name} stands on the NavMesh");
                Assert.Greater(mech.transform.position.x, 26f, "never in the opening zone");
            }
        }

        [UnityTest]
        public IEnumerator MissileMech_WakesWithItsPocket()
        {
            yield return Load("SecondArena");
            Health mech = Enemies().First(e => e.name == "MissileMechEnemy" && ZoneEnemies(1).Contains(e));
            yield return KillZone(0);
            Teleport(new Vector3(mech.transform.position.x - 6f, 0f, mech.transform.position.z));
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsTrue(((Behaviour)mech.GetComponent("MissileLauncherAttack")).enabled, "the launcher wakes with its pocket");
        }

        // ---------------------------------------------------------------- Sector decor
        [UnityTest]
        public IEnumerator Decor_EachSectorFramesItsArchitectureWithoutBlockingTheWay([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Transform[] pieces = GameObject.Find("Sector Decor").transform.Cast<Transform>().ToArray();
            Assert.GreaterOrEqual(pieces.Length, 2, "the sector's decor piece is placed");
            foreach (Transform piece in pieces)
            {
                Assert.AreEqual(Decor[i], piece.name, "only this sector's decor");
                Assert.IsTrue((bool)Call(OnFlow("SectorLayout"), "Contains", piece.position.x, piece.position.z));
                Assert.AreEqual(DecorSolid[i], piece.GetComponent<Collider>() != null, DecorSolid[i] ? "floor pieces are solid" : "overhead / walk-under pieces never block");
                Bounds b = piece.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
                if (arena == "SecondArena" || arena == "ThirdArena")
                    Assert.GreaterOrEqual(b.min.y, 2f, "hanging pieces clear the operative's head");
                foreach (Renderer r in piece.GetComponentsInChildren<Renderer>())
                    foreach (Material m in r.sharedMaterials) StringAssert.StartsWith("M_Decor_", m.name, "PR #75 materials");
            }
            // With both gates open every boss is still reachable from the spawn.
            Call(Director(), "OpenGate", 0);
            Call(Director(), "OpenGate", 1);
            yield return null;
            yield return null;
            NavMesh.SamplePosition(new Vector3(-6f, 0f, 0f), out NavMeshHit from, 1f, NavMesh.AllAreas);
            foreach (Health boss in Bosses())
            {
                Assert.IsTrue(NavMesh.SamplePosition(boss.transform.position, out NavMeshHit to, 1.5f, NavMesh.AllAreas));
                var path = new NavMeshPath();
                NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path);
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, $"{arena}: route to {boss.name}");
            }
        }

        // ---------------------------------------------------------------- Floating combat text
        [UnityTest]
        public IEnumerator DamageNumbers_PlayerHitsFloatAndStaggeredMeleeCritsGoGold()
        {
            yield return Load("FirstArena");
            Assert.IsNotNull(OnFlow("FloatingDamageNumbers"), "the scene carries the combat text pool");
            var events = Player().GetComponent<PlayerCombatEvents>();
            Component synergy = OnFlow("BondSynergy");
            Health grunt = Enemies().First(e => e.GetComponent("EnemyBoss") == null && e.Domain == DamageDomain.Physical);

            events.ReportHit(grunt, 12f, grunt.transform.position, PlayerDamageSource.Bolt, false);
            Assert.AreEqual(1, (int)Get(synergy, "DamageNumbersShown"));
            Assert.AreEqual(0, (int)Get(synergy, "CritNumbersShown"));
            Assert.AreEqual("12", Get(synergy, "LastCombatText"));
            Transform text = GameObject.Find("Combat text").transform;
            Assert.Greater(text.Cast<Transform>().Count(t => t.gameObject.activeSelf), 0, "a number is on screen");

            yield return WakeBoss("FirstArena");
            Health boss = Bosses().Single();
            events.ReportHit(boss, 30f, boss.transform.position, PlayerDamageSource.Melee, false);
            Assert.AreEqual(0, (int)Get(synergy, "CritNumbersShown"), "no crit on an unstaggered boss");
            int callouts = (int)Get(Director(), "StaggerCallouts");
            Call(boss.GetComponent("BossStagger"), "AddStagger", 1f);
            Assert.AreEqual(callouts + 1, (int)Get(Director(), "StaggerCallouts"), "BossStagger.Staggered floats STAGGERED!");
            events.ReportHit(boss, 75f, boss.transform.position, PlayerDamageSource.Melee, false);
            Assert.AreEqual(1, (int)Get(synergy, "CritNumbersShown"), "Melee x2.5 on a staggered boss is a gold crit");
            events.ReportHit(boss, 10f, boss.transform.position, PlayerDamageSource.Bolt, false);
            Assert.AreEqual(1, (int)Get(synergy, "CritNumbersShown"), "only Melee crits");
        }

        [UnityTest]
        public IEnumerator DamageNumbers_BondComboFloatsItsCallout()
        {
            yield return Load("FirstArena");
            Component synergy = OnFlow("BondSynergy");
            Health physical = Enemies().First(e => e.Domain == DamageDomain.Physical && e.GetComponent("EnemyBoss") == null);
            Assert.IsTrue(PlayerCombatEvents.TriggerBondCombo(physical, physical.transform.position));
            Assert.AreEqual("BOND COMBO +45!", Get(synergy, "LastCombatText"));
            yield return null;
        }

        // ---------------------------------------------------------------- Boss music
        [UnityTest]
        public IEnumerator BossMusic_FollowsWakePhaseTwoAndDeath([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Component music = OnFlow("BossMusicController");
            Assert.IsNotNull(music, "the boss stem sits beside the arena score");
            Assert.AreSame(music, Get(Director(), "BossMusic"));
            Assert.IsFalse((bool)Get(Director(), "MusicBossActive"));
            Assert.IsFalse(Engaged(music), "silent before the boss");

            yield return WakeBoss(arena);
            Assert.IsTrue((bool)Get(Director(), "MusicBossActive"), "the boss woke");
            Assert.IsTrue(Engaged(music));
            Assert.IsFalse((bool)Get(Director(), "MusicPhaseTwo"));

            Health first = Bosses()[0];
            Call(first.GetComponent("BossStagger"), "EnterPhase", 2);
            yield return null;
            Assert.IsTrue((bool)Get(Director(), "MusicPhaseTwo"), "phase 2 surges the music");
            Assert.IsTrue(Intense(music));

            foreach (Health boss in Bosses()) boss.TryDamage(10000000f, boss.Domain);
            yield return null;
            yield return null;
            Assert.IsFalse((bool)Get(Director(), "MusicBossActive"), "the music fades out when the boss dies");
            Assert.IsFalse(Engaged(music));
        }

        static bool Engaged(Component music) => (bool)music.GetType().GetField("engaged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(music);
        static bool Intense(Component music) => (bool)music.GetType().GetField("intense", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(music);
    }
}
