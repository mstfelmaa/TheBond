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
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Final glue: the five unique multi-phase bosses and four interactive hazards in their sectors, and the
    /// CORE &lt;-&gt; COMBAT synergy hooks (Last Stand -> partner offline, staggered boss Melee x2.5, Bond Combo,
    /// partner binding) with their HUD read-outs.
    /// </summary>
    public class FinalGluePlayModeTests
    {
        static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        static readonly string[][] BossPrefabs =
        {
            new[] { "BossSandWorm" }, new[] { "BossCyberSpider" }, new[] { "BossDuoPhysical", "BossDuoDigital" },
            new[] { "BossMecha" }, new[] { "BossReplica" },
        };
        static readonly string[] BossNames = { "DUNE-WORM", "ARACHNE-02", "TWIN VANGUARD", "TITAN-MECH", "MIRROR OPERATIVE" };
        static readonly string[] BossBrains = { "BossSandWorm", "BossCyberSpider", "BossTwinVanguard", "BossMecha", "BossReplica" };

        const string Cover = "TheBond.Combat.Hazards.DestructibleCover";
        const string Pad = "TheBond.Combat.Hazards.FloorHazardPad";
        const string Laser = "TheBond.Combat.Hazards.SweepingLaserHazard";
        const string Slider = "TheBond.Combat.Hazards.SlidingHazardBarrier";
        // Per sector: { cover, pad, laser, slider } counts.
        static readonly int[][] HazardCounts = { new[] { 2, 3, 0, 0 }, new[] { 2, 0, 1, 0 }, new[] { 0, 2, 0, 2 }, new[] { 0, 0, 1, 1 }, new[] { 0, 2, 1, 0 } };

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
            yield return null;
            yield return null;
        }

        static Type T(string fullName) => Type.GetType(fullName + ", Assembly-CSharp", true);
        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static Component Hud() => OnFlow("ArenaHud");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static GameObject Player() => GameObject.Find("Player");
        static Component Partner(string type) => GameObject.Find("DigitalPartner").GetComponent(type);
        static string[] Cues() => (string[])Get(Hud(), "ActiveCues");
        static Health[] Enemies() => GameObject.Find("Enemies").GetComponentsInChildren<Health>();
        static Health[] Bosses() => Enemies().Where(e => e.GetComponent("EnemyBoss") != null).ToArray();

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
            object z = ((IEnumerable)Get(OnFlow("ZoneDirector"), "Zones")).Cast<object>().ToArray()[zone];
            foreach (Health e in (Health[])z.GetType().GetField("enemies").GetValue(z))
                if (e != null && !e.IsDead) e.TryDamage(100000f, e.Domain);
            yield return null;
            yield return null;
        }

        // ---------------------------------------------------------------- Bosses
        [UnityTest]
        public IEnumerator Bosses_EachSectorHasItsUniqueMultiPhaseBoss([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            Health[] bosses = Bosses();
            CollectionAssert.AreEquivalent(BossPrefabs[i], bosses.Select(b => b.name).ToArray(), "the sector's unique boss prefab(s)");
            foreach (Health boss in bosses)
            {
                Assert.AreEqual(BossNames[i], Get(boss.GetComponent("EnemyBoss"), "BossDisplayName"));
                Assert.IsNotNull(boss.GetComponent("BossStagger"), "every boss can be staggered");
                var brain = (Behaviour)boss.GetComponent(BossBrains[i]);
                Assert.IsNotNull(brain, BossBrains[i]);
                Assert.IsFalse(brain.enabled, "the boss brain sleeps until its pocket triggers");
                Assert.IsTrue((bool)Call(OnFlow("SectorLayout"), "Contains", boss.transform.position.x, boss.transform.position.z));
            }
            Assert.IsFalse(Bosses().Any(b => b.name == "SectorBossEnemy" || b.name == "DigitalBossEnemy"), "the generic bosses are retired");
            if (arena == "ThirdArena")
            {
                Component a = bosses[0].GetComponent("BossTwinVanguard"), b = bosses[1].GetComponent("BossTwinVanguard");
                Assert.AreSame(b, Get(a, "Twin"));
                Assert.AreSame(a, Get(b, "Twin"));
                Assert.AreEqual(1, bosses.Count(x => x.Domain == DamageDomain.Physical));
                Assert.AreEqual(1, bosses.Count(x => x.Domain == DamageDomain.Digital));
                Assert.IsTrue((bool)Get(OnFlow("ZoneDirector"), "IsTwinFight"));
            }
            if (arena == "FifthArena")
            {
                Vector3 capsule = GameObject.Find("Containment Capsule (Rescue Objective)").transform.position;
                Assert.Less(Vector3.Distance(Vector3.Scale(bosses[0].transform.position, new Vector3(1f, 0f, 1f)), Vector3.Scale(capsule, new Vector3(1f, 0f, 1f))), 8f,
                    "MIRROR OPERATIVE guards the capsule");
            }
        }

        [UnityTest]
        public IEnumerator Bosses_WakeAtTheClimaxAndTheHudKeepsTheBarWhileTheyMove([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            yield return KillZone(0);
            yield return KillZone(1);
            float climax = arena == "FifthArena" ? 60f : 66f;
            Teleport(new Vector3(climax + 0.5f, 0f, 0f));
            for (int f = 0; f < 4; f++) yield return null;
            foreach (Health boss in Bosses())
                Assert.IsTrue(((Behaviour)boss.GetComponent(BossBrains[i])).enabled, "the boss brain woke with its pocket");
            Assert.IsTrue((bool)Get(Hud(), "BossBarVisible"));
            // A boss that burrows, leaps or teleports pauses its pursuer; the bar stays up.
            foreach (Health boss in Bosses()) ((Behaviour)boss.GetComponent("EnemyPursuer")).enabled = false;
            yield return null;
            Assert.IsTrue((bool)Get(Hud(), "BossBarVisible"));
            Assert.AreEqual(arena == "ThirdArena", (bool)Get(Hud(), "TwinBarsVisible"), "dual bars only for TWIN VANGUARD");
        }

        // ---------------------------------------------------------------- Hazards
        [UnityTest]
        public IEnumerator Hazards_EachSectorPlacesItsInteractiveHazardsOnTheFloorPlan([ValueSource(nameof(Arenas))] string arena)
        {
            int i = Array.IndexOf(Arenas, arena);
            yield return Load(arena);
            string[] types = { Cover, Pad, Laser, Slider };
            Transform root = GameObject.Find("Interactive Hazards").transform;
            for (int k = 0; k < types.Length; k++)
            {
                Component[] found = root.GetComponentsInChildren(T(types[k]));
                Assert.AreEqual(HazardCounts[i][k], found.Length, $"{arena}: {types[k]}");
                foreach (Component c in found)
                    Assert.IsTrue((bool)Call(OnFlow("SectorLayout"), "Contains", c.transform.position.x, c.transform.position.z), $"{c.name} is on the floor plan");
            }
            if (arena == "SecondArena" || arena == "FifthArena")
            {
                Component laser = root.GetComponentInChildren(T(Laser));
                Assert.AreEqual("Timed", new UnityEditor.SerializedObject(laser).FindProperty("mode").enumNames[new UnityEditor.SerializedObject(laser).FindProperty("mode").enumValueIndex],
                    "the lane fence is a timed, dash-through beam");
            }
        }

        [UnityTest]
        public IEnumerator Hazards_FloorPadShocksAndCoverShattersOpeningTheTreasureDoor()
        {
            yield return Load("FirstArena");
            Health player = Player().GetComponent<Health>();
            Component pad = GameObject.Find("Interactive Hazards").GetComponentsInChildren(T(Pad)).First();
            Teleport(pad.transform.position);
            Call(pad, "Trigger");
            float until = Time.time + (float)Get(pad, "TelegraphTime") + 0.5f;
            while (Time.time < until && (int)Get(pad, "Hits") == 0) yield return null;
            Assert.AreEqual(1, (int)Get(pad, "Hits"), "the shock pad hits the operative standing on it");
            Assert.Less(player.CurrentHealth, player.MaxHealth);

            // The treasure door is sealed by cover until it is shot open.
            Teleport(new Vector3(36f, 0f, 0f));
            yield return null;
            Component[] covers = GameObject.Find("Interactive Hazards").GetComponentsInChildren(T(Cover));
            var path = new NavMeshPath();
            NavMesh.CalculatePath(new Vector3(36f, 0f, 2f), new Vector3(36f, 0f, 12f), NavMesh.AllAreas, path);
            Assert.AreNotEqual(NavMeshPathStatus.PathComplete, path.status, "cover blocks the treasure door");
            foreach (Component cover in covers) Assert.IsTrue(cover.GetComponent<Health>().TryDamage(1000f, DamageDomain.Physical));
            for (int f = 0; f < 4; f++) yield return null;
            foreach (Component cover in covers) Assert.IsTrue((bool)Get(cover, "IsDestroyed"));
            NavMesh.CalculatePath(new Vector3(36f, 0f, 2f), new Vector3(36f, 0f, 12f), NavMesh.AllAreas, path);
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "the door opens once the cover shatters");
        }

        [UnityTest]
        public IEnumerator Hazards_LaserAndSlidingBarrierHurtTheOperative()
        {
            yield return Load("SecondArena");
            Component laser = GameObject.Find("Interactive Hazards").GetComponentInChildren(T(Laser));
            Teleport(laser.transform.position + new Vector3(0f, 0f, 2f));
            float until = Time.time + 6f;
            while (Time.time < until && (int)Get(laser, "Hits") == 0) yield return null;
            Assert.GreaterOrEqual((int)Get(laser, "Hits"), 1, "the lane laser fence burns an operative in its path");

            yield return Load("FourthArena");
            // Clear the hub and east-arm pockets (their Missile Mech would shove the operative off the rail).
            yield return KillZone(0);
            yield return KillZone(1);
            Component slider = GameObject.Find("Interactive Hazards").GetComponentInChildren(T(Slider));
            // Stand in the block's path (COMBAT's swept crush test catches it at any frame rate); hold the spot until hit.
            Vector3 mid = slider.transform.TransformPoint(((Vector3)Get(slider, "PointA") + (Vector3)Get(slider, "PointB")) * 0.5f);
            until = Time.time + 8f;
            while (Time.time < until && (int)Get(slider, "Hits") == 0)
            {
                // Hold the mid-rail spot while the block is away, so it runs into a standing operative.
                Vector3 block = (Vector3)Get(slider, "BlockPosition");
                if (Vector3.Distance(new Vector3(block.x, 0f, block.z), new Vector3(mid.x, 0f, mid.z)) > 1.6f)
                    Teleport(new Vector3(mid.x, 0f, mid.z));
                yield return null;
            }
            Vector3 end = mid;
            Assert.GreaterOrEqual((int)Get(slider, "Hits"), 1, $"the crusher hits an operative on its rail (swept {Get(slider, "SweptHits")}, player {Player().transform.position}, end {end}, hp {Player().GetComponent<Health>().CurrentHealth}, A {Get(slider, "PointA")}, B {Get(slider, "PointB")}, blk {Get(slider, "BlockPosition")}, en {((Behaviour)slider).isActiveAndEnabled}, v {Get(slider, "Velocity")})");
        }

        // ---------------------------------------------------------------- Synergy hooks
        [UnityTest]
        public IEnumerator Synergy_BindsTheScenePartnerToSoulLinkAndEnergyAmmo()
        {
            yield return Load("FirstArena");
            var soul = Player().GetComponent<PlayerSoulLink>();
            var ammo = Player().GetComponent<PlayerEnergyAmmo>();
            Transform partner = GameObject.Find("DigitalPartner").transform;
            Assert.AreSame(partner, soul.Partner);
            Teleport(partner.position + new Vector3(1f, 0f, 0f));
            yield return null;
            Assert.IsTrue(ammo.IsNearPartner, "Soul Energy regenerates faster next to the partner");
            Assert.AreSame(ammo, Get(OnFlow("BondSynergy"), "EnergyAmmo"));
            ammo.SetAmmo(ammo.MaxAmmo * 0.25f);
            yield return null;
            Assert.AreEqual(ammo.AmmoNormalized, (float)Get(Hud(), "EnergyFill01"), 0.05f);
            Assert.IsTrue((bool)Get(Hud(), "EnergyBright"), "the bar is bright cyan near the partner");
            StringAssert.StartsWith("SOUL ENERGY", (string)Get(Hud(), "EnergyText"));
        }

        [UnityTest]
        public IEnumerator LastStand_SavesTheOperativeTakesThePartnerOfflineAndShowsTheCue()
        {
            yield return Load("FirstArena");
            var stand = Player().GetComponent<PlayerLastStand>();
            Health player = Player().GetComponent<Health>();
            Assert.IsTrue(stand.LastStandAvailable, "ArenaFlow / BondSynergy reset Last Stand at sector start");
            Assert.AreEqual("LAST CHANCE READY", Get(Hud(), "LastStandText"));

            player.TryDamage(10000f, DamageDomain.Physical);
            yield return null;
            Assert.IsFalse(player.IsDead, "Last Stand cancels the fatal hit");
            Assert.IsFalse((bool)Get(OnFlow("ArenaFlow"), "IsGameOver"));
            Component attack = Partner("PartnerAutoAttack");
            Assert.IsTrue((bool)Get(attack, "IsOffline"), "the partner goes offline");
            Assert.AreEqual(stand.PartnerOfflineSeconds, (float)Get(attack, "OfflineRemaining"), 0.3f);
            Assert.AreEqual(1, (int)Get(OnFlow("BondSynergy"), "PartnerOfflineCount"));
            Assert.Contains($"LAST CHANCE — PARTNER OFFLINE {Mathf.CeilToInt(stand.PartnerOfflineSeconds)}s", Cues());
            StringAssert.StartsWith("PARTNER OFFLINE", (string)Get(Hud(), "LastStandText"));

            // Once spent, the next fatal hit (after the i-frames) ends the run.
            yield return new WaitForSeconds(stand.InvulnerableSeconds + 0.2f);
            Assert.IsTrue(player.TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            Assert.IsTrue(player.IsDead);
            Assert.IsTrue((bool)Get(OnFlow("ArenaFlow"), "IsGameOver"));
        }

        [UnityTest]
        public IEnumerator Stagger_StaggeredBossesTakeMeleeTimesTwoPointFiveAndTheHudFlashes()
        {
            yield return Load("FirstArena");
            Health boss = Bosses().Single();
            Health grunt = Enemies().First(e => e.GetComponent("EnemyBoss") == null);
            Assert.AreEqual(1f, PlayerCombatEvents.MeleeBonusFor(boss), 1e-4f);
            Assert.AreEqual(1f, PlayerCombatEvents.MeleeBonusFor(grunt), 1e-4f);

            yield return KillZone(0);
            yield return KillZone(1);
            Teleport(new Vector3(66.5f, 0f, 0f));
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsTrue((bool)Get(Hud(), "StaggerBarVisible"), "a stagger sub-bar sits under the boss health");

            Component stagger = boss.GetComponent("BossStagger");
            Call(stagger, "AddStagger", 1f);
            Assert.IsTrue((bool)Get(stagger, "IsStaggered"));
            Assert.AreEqual(2.5f, PlayerCombatEvents.MeleeBonusFor(boss), 1e-4f, "staggered bosses take x2.5 Melee");
            yield return null;
            Assert.AreEqual("STAGGERED — MELEE x2.5!", Get(Hud(), "BossNameText"));
        }

        [UnityTest]
        public IEnumerator BondCombo_FiresOnMarkedTargetsAndOnDigitalHitsWhileOvercharged()
        {
            yield return Load("FirstArena");
            var events = Player().GetComponent<PlayerCombatEvents>();
            Component synergy = OnFlow("BondSynergy");
            int before = PlayerCombatEvents.BondComboCount;

            // Partner Bond Mark: the next Operative hit on the marked enemy fires the combo and consumes the mark.
            Health physical = Enemies().First(e => e.Domain == DamageDomain.Physical && e.GetComponent("EnemyBoss") == null);
            Teleport(physical.transform.position + new Vector3(-2f, 0f, 0f));
            yield return null;
            Component marker = Partner("PartnerBondMarker");
            Health marked = (Health)Call(marker, "MarkNow");
            Assert.IsNotNull(marked);
            float hp = marked.CurrentHealth;
            events.ReportHit(marked, 1f, marked.transform.position, PlayerDamageSource.Bolt, false);
            Assert.AreEqual(before + 1, PlayerCombatEvents.BondComboCount);
            Assert.AreEqual(1, (int)Get(synergy, "BondCombos"));
            Assert.IsFalse((bool)Call(marker, "IsMarked", marked), "the mark is consumed");
            Assert.Less(marked.CurrentHealth, hp, "the combo deals its bonus damage");
            yield return null;
            Assert.Contains("BOND COMBO!", Cues());

            // Unmarked physical hit: nothing.
            events.ReportHit(marked, 1f, marked.transform.position, PlayerDamageSource.Bolt, false);
            Assert.AreEqual(1, (int)Get(synergy, "BondCombos"));

            // Soul Overcharge: hits on Digital enemies combo, Physical ones do not.
            var soul = Player().GetComponent<PlayerSoulLink>();
            soul.GrantSoulOvercharge(5f);
            yield return null;
            Assert.IsTrue((bool)Get(Hud(), "OverchargeVisible"));
            StringAssert.StartsWith("SOUL OVERCHARGE", (string)Get(Hud(), "OverchargeText"));
            Health digital = Enemies().First(e => e.Domain == DamageDomain.Digital && !e.IsDead);
            events.ReportHit(digital, 1f, digital.transform.position, PlayerDamageSource.Bolt, false);
            Assert.AreEqual(2, (int)Get(synergy, "BondCombos"));
            events.ReportHit(marked, 1f, marked.transform.position, PlayerDamageSource.Bolt, false);
            Assert.AreEqual(2, (int)Get(synergy, "BondCombos"), "overcharge combos only Digital targets");
        }

        [UnityTest]
        public IEnumerator SingleHitDefeat_WithLastStandDisabledEndsTheRunImmediately()
        {
            yield return Load("FirstArena");
            Player().GetComponent<PlayerLastStand>().enabled = false;
            Assert.IsTrue(Player().GetComponent<Health>().TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            Assert.IsTrue((bool)Get(OnFlow("ArenaFlow"), "IsGameOver"));
            Assert.IsFalse((bool)Get(Partner("PartnerAutoAttack"), "IsOffline"));
        }
    }
}
