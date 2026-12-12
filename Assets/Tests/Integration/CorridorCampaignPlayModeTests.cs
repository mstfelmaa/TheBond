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
    /// Corridor campaign: baked NavMesh, corridor shell and encounter pockets, upgrade cards, buff / debuff badges,
    /// Bond synergy, the dark-synth score and the main menu.
    /// </summary>
    public class CorridorCampaignPlayModeTests
    {
        // Managers, Bond, Enemies and Partner compile into Assembly-CSharp, so the tests reach them by reflection.
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);

        public static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena" };

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            yield return null;
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
        }

        static IEnumerator WaitForScene(string scene)
        {
            for (int i = 0; i < 30 && SceneManager.GetActiveScene().name != scene; i++)
                yield return null;
            yield return null;
            Assert.AreEqual(scene, SceneManager.GetActiveScene().name);
        }

        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static void Set(object o, string property, object value) => o.GetType().GetProperty(property).SetValue(o, value);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static object Bond() => Run.GetProperty("Bond").GetValue(null);
        static int BondValue() => (int)Get(Bond(), "Value");
        static void ModifyBond(int delta) => Call(Bond(), "Modify", delta);
        static Health[] Enemies() => GameObject.Find("Enemies").GetComponentsInChildren<Health>();
        static PlayerStats Stats() => GameObject.Find("Player").GetComponent<PlayerStats>();
        static Component PartnerAttack() => GameObject.Find("DigitalPartner").GetComponent("PartnerAutoAttack");
        static string[] Badges() => (string[])Get(OnFlow("ArenaHud"), "BadgeLabels");

        static IEnumerator ClearSector()
        {
            foreach (Health enemy in Enemies())
                Assert.IsTrue(enemy.TryDamage(10000f, enemy.Domain));
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(OnFlow("ArenaFlow"), "IsClear"));
        }

        // ---------------------------------------------------------------- Corridor shell and NavMesh
        [UnityTest]
        public IEnumerator Corridor_IsLongWindowedWalkwayWithBakedNavMesh([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            GameObject floor = GameObject.Find("Corridor Floor");
            Assert.IsNotNull(floor.GetComponent("NavMeshSurface"), "corridor floor carries a NavMeshSurface");
            Bounds walkway = floor.GetComponentInChildren<BoxCollider>().bounds;
            Assert.That(walkway.size.x, Is.InRange(54f, 60f), "corridor length along +X");
            Assert.That(walkway.size.z, Is.InRange(12f, 14f), "corridor width");

            Transform shell = GameObject.Find("Corridor Shell").transform;
            Transform[] windows = shell.Cast<Transform>().Where(t => t.name == "Window Bay").ToArray();
            Assert.GreaterOrEqual(windows.Length, 13, "window bays line the whole north side");
            Assert.IsTrue(windows.All(w => Mathf.Approximately(w.position.z, 6f)));
            Transform[] parapets = shell.Cast<Transform>().Where(t => t.name == "Glass Parapet").ToArray();
            Assert.GreaterOrEqual(parapets.Length, 27, "a low glass parapet lines the south edge");
            foreach (Renderer r in parapets.SelectMany(p => p.GetComponentsInChildren<Renderer>()))
                Assert.LessOrEqual(r.bounds.max.y, 1f, "the camera-side parapet stays low");
            Assert.IsNotNull(GameObject.Find("South Barrier").GetComponent<BoxCollider>());
            Assert.Greater(GameObject.Find("Megacity Backdrop").transform.childCount, 20, "city backdrop outside the glass");

            Vector3 spawn = GameObject.Find("Player").transform.position;
            Assert.IsTrue(NavMesh.SamplePosition(spawn, out NavMeshHit start, 1f, NavMesh.AllAreas), "NavMesh under the spawn");
            Assert.IsTrue(NavMesh.SamplePosition(new Vector3(42f, 0f, -4f), out NavMeshHit end, 1f, NavMesh.AllAreas), "NavMesh at the far end");
            var path = new NavMeshPath();
            Assert.IsTrue(NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path));
            Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status, "the whole corridor is walkable end to end");
            Assert.IsFalse(NavMesh.SamplePosition(new Vector3(18f, 0f, 9f), out _, 1f, NavMesh.AllAreas), "no NavMesh beyond the glass");

            // Woken enemies path on the NavMesh.
            Call(OnFlow("EncounterDirector"), "WakeAll");
            yield return null;
            foreach (Health enemy in Enemies())
                Assert.IsTrue((bool)Get(enemy.GetComponent("EnemyPursuer"), "UsingNavMesh"), $"{enemy.name} at {enemy.transform.position} is not on the NavMesh");
        }

        [UnityTest]
        public IEnumerator Encounter_LaterPocketsWakeAsThePlayerAdvances()
        {
            yield return Load("FirstArena");
            yield return null;
            Component director = OnFlow("EncounterDirector");
            var pockets = ((IEnumerable)Get(director, "Pockets")).Cast<object>().ToArray();
            Assert.AreEqual(3, pockets.Length);
            Behaviour Pursuer(object pocket) => ((Health[])pocket.GetType().GetField("enemies").GetValue(pocket))[0].GetComponent("EnemyPursuer") as Behaviour;
            Assert.IsTrue(Pursuer(pockets[0]).enabled, "the opening pocket fights at once");
            Assert.IsFalse(Pursuer(pockets[1]).enabled, "pocket B waits");
            Assert.IsFalse(Pursuer(pockets[2]).enabled, "pocket C waits");

            GameObject player = GameObject.Find("Player");
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;   // a CharacterController would undo the teleport
            player.transform.position = new Vector3(12f, 0f, 0f);
            if (controller != null) controller.enabled = true;
            yield return null;
            yield return null;
            Assert.IsTrue(Pursuer(pockets[1]).enabled, "pocket B wakes when the player crosses its line");
            Assert.IsFalse(Pursuer(pockets[2]).enabled);

            // A hurt enemy wakes its pocket even before the player arrives.
            Health far = ((Health[])pockets[2].GetType().GetField("enemies").GetValue(pockets[2]))[0];
            Assert.IsTrue(far.TryDamage(1f, far.Domain));
            yield return null;
            Assert.IsTrue(Pursuer(pockets[2]).enabled);
        }

        // ---------------------------------------------------------------- Upgrades
        [UnityTest]
        public IEnumerator Upgrade_CardIsAppliedOnceAndCarriesIntoNextSector()
        {
            yield return Load("FirstArena");
            yield return ClearSector();
            Component flow = OnFlow("ArenaFlow"), hud = OnFlow("ArenaHud");
            Assert.IsTrue((bool)Get(flow, "UpgradeOffered"));
            Assert.IsFalse((bool)Call(flow, "CanChooseUpgrade", 0), "the reply comes first");
            Call(hud, "ChooseReply", 0);
            Assert.IsTrue((bool)Get(hud, "UpgradeCardsVisible"));
            Assert.IsFalse((bool)Get(hud, "PrimaryButtonEnabled"));

            Call(hud, "ChooseUpgrade", 0);   // OVERCLOCKED ROUNDS
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.DamageUp25.Id));
            Assert.AreEqual(1.25f, Stats().DamageMultiplier, 0.001f);
            Assert.IsTrue((bool)Get(hud, "PrimaryButtonEnabled"), "NEXT SECTOR after reply + upgrade");
            Assert.Contains("+25% DMG", Badges());
            Call(hud, "ChooseUpgrade", 1);   // a second pick on the same clear is ignored
            Assert.IsFalse(Stats().HasStatus(PlayerStatusPresets.RapidDash.Id));
            Assert.AreEqual(1, PlayerUpgradeRun.Count);

            Call(flow, "LoadNextSector");
            yield return WaitForScene("SecondArena");
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.DamageUp25.Id), "run upgrade carries into Sector 02");
            Assert.Contains("+25% DMG", Badges());
            yield return ClearSector();
            flow = OnFlow("ArenaFlow");
            hud = OnFlow("ArenaHud");
            Call(hud, "ChooseReply", 1);   // 60 - 10 = 50: Mid Bond, so only the overdrive scales the partner
            Assert.IsFalse((bool)Call(flow, "CanChooseUpgrade", 0), "an installed player card is not offered again");
            float before = (float)Get(PartnerAttack(), "DamageMultiplier");
            Call(hud, "ChooseUpgrade", 2);   // NEURAL OVERDRIVE
            Assert.AreEqual(1, (int)Run.GetProperty("PartnerOverdrive").GetValue(null));
            Assert.AreEqual(before * 1.25f, (float)Get(PartnerAttack(), "DamageMultiplier"), 0.001f);
            Assert.IsTrue(Badges().Any(b => b.StartsWith("NEURAL OVERDRIVE")));

            Call(flow, "LoadNextSector");
            yield return WaitForScene("ThirdArena");
            Assert.IsFalse((bool)Get(OnFlow("ArenaFlow"), "UpgradeOffered"), "no upgrade after the final sector");
            Assert.AreEqual(1.25f, (float)Get(PartnerAttack(), "DamageMultiplier"), 0.001f, "overdrive persists (Mid Bond)");
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.DamageUp25.Id));

            yield return ClearSector();
            Call(OnFlow("ArenaFlow"), "LoadNextSector");   // PLAY AGAIN: fresh run
            yield return WaitForScene("FirstArena");
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
            Assert.AreEqual(0, (int)Run.GetProperty("PartnerOverdrive").GetValue(null));
            Assert.IsFalse(Stats().HasStatus(PlayerStatusPresets.DamageUp25.Id));
            Assert.AreEqual(1f, (float)Get(PartnerAttack(), "DamageMultiplier"), 0.001f);
        }

        [UnityTest]
        public IEnumerator Upgrade_RapidDashShortensDashCooldown()
        {
            yield return Load("FirstArena");
            yield return ClearSector();
            Component hud = OnFlow("ArenaHud");
            Call(hud, "ChooseReply", 1);
            Call(hud, "ChooseUpgrade", 1);   // PHASE THRUSTERS
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.RapidDash.Id));
            Assert.Less(Stats().DashCooldownMultiplier, 1f);
            Assert.Contains("RAPID DASH", Badges());
        }

        // ---------------------------------------------------------------- Badges
        [UnityTest]
        public IEnumerator Badges_ShowTimedDebuffAndDropItWhenItExpires()
        {
            yield return Load("FirstArena");
            Assert.AreEqual(0, Badges().Length, "Mid Bond, no statuses: no badges");
            Stats().AddStatus(new StatusEffect("test_slow", "SLOWED", true, Color.red, moveSpeed: 0.8f, duration: 0.6f));
            yield return null;
            string badge = Badges().Single();
            StringAssert.StartsWith("SLOWED", badge);
            StringAssert.EndsWith("s", badge, "timed statuses show their seconds left");
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(0, Badges().Length);
        }

        // ---------------------------------------------------------------- Bond synergy
        [UnityTest]
        public IEnumerator BondSynergy_HighBondBoostsPartnerAndPlayer()
        {
            yield return Load("FirstArena");
            Component partner = PartnerAttack();
            Assert.AreEqual(1f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.IsFalse((bool)Get(partner, "IsBoosted"));

            ModifyBond(20);   // 70: High
            yield return null;
            Assert.AreEqual("Synced", Get(OnFlow("BondSynergy"), "Link").ToString());
            Assert.AreEqual(1.25f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.AreEqual(1.25f, (float)Get(partner, "FireRateMultiplier"), 0.001f);
            Assert.IsTrue((bool)Get(partner, "IsBoosted"));
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.SyncBoost.Id));
            Assert.Contains("PARTNER SYNC +25%", Badges());

            ModifyBond(-20);   // back to Mid: effects removed
            yield return null;
            Assert.AreEqual(1f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.IsFalse(Stats().HasStatus(PlayerStatusPresets.SyncBoost.Id));
            Assert.IsFalse(Badges().Any(b => b.StartsWith("PARTNER")));
        }

        [UnityTest]
        public IEnumerator BondSynergy_LowBondGlitchesPartner()
        {
            yield return Load("FirstArena");
            ModifyBond(-20);   // 30: Low
            yield return null;
            Component partner = PartnerAttack();
            Assert.AreEqual("Static", Get(OnFlow("BondSynergy"), "Link").ToString());
            Assert.AreEqual(0.85f, (float)Get(partner, "FireRateMultiplier"), 0.001f);
            Assert.AreEqual(1f, (float)Get(partner, "DamageMultiplier"), 0.001f);
            Assert.IsTrue((bool)Get(partner, "IsDebuffed"));
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.StaticDrift.Id));
            Assert.Contains("PARTNER STATIC -15%", Badges());
            Assert.IsTrue(Badges().Any(badge => badge.StartsWith(PlayerStatusPresets.StaticDrift.Label)), "player debuff badge");
        }

        [UnityTest]
        public IEnumerator BondSynergy_AppliesOnArrivalFromCarriedBond()
        {
            ModifyBond(20);   // High before the sector loads
            yield return Load("SecondArena");
            yield return null;
            Assert.IsTrue((bool)Get(PartnerAttack(), "IsBoosted"));
            Assert.IsTrue(Stats().HasStatus(PlayerStatusPresets.SyncBoost.Id));
        }

        // ---------------------------------------------------------------- Music
        [UnityTest]
        public IEnumerator Music_LoopsAndPulseFollowsCombat()
        {
            yield return Load("FirstArena");
            Component audio = OnFlow("ArenaAudio");
            var pad = (AudioClip)Get(audio, "AmbienceClip");
            var pulse = (AudioClip)Get(audio, "PulseClip");
            Assert.AreEqual(32f, pad.length, 0.01f);
            Assert.AreEqual(pad.samples, pulse.samples, "layers share one loop length");
            Assert.IsTrue((bool)Get(audio, "CombatActive"));
            Assert.Greater((float)Get(audio, "PulseLevel"), 0.9f, "pulse plays while the sector is fought");

            var data = new float[pad.samples];
            pad.GetData(data, 0);
            Assert.Less(Mathf.Abs(data[0] - data[data.Length - 1]), 0.05f, "seamless loop point");
            Assert.LessOrEqual(data.Max(Mathf.Abs), 0.81f, "normalized below clipping");

            yield return ClearSector();
            Assert.IsFalse((bool)Get(audio, "CombatActive"));
            yield return new WaitForSeconds(0.5f);
            Assert.Less((float)Get(audio, "PulseLevel"), 0.95f, "pulse fades out once the sector is clear");
        }

        // ---------------------------------------------------------------- Main menu
        [UnityTest]
        public IEnumerator MainMenu_ControlsToggleAndPlayStartsFreshRun()
        {
            yield return Load("MainMenu");
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            Assert.IsNotNull(menu);
            Assert.IsNotNull(GameObject.Find("Main Menu").GetComponent("ArenaAudio"), "menu music");
            Assert.IsFalse((bool)Get(menu, "ControlsVisible"));
            Assert.IsNotNull(Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>());

            var controls = (UnityEngine.UI.Button)Get(menu, "ControlsButton");
            controls.onClick.Invoke();
            Assert.IsTrue((bool)Get(menu, "ControlsVisible"));
            string overlayText = string.Join(" ", GameObject.Find("Controls Overlay").GetComponentsInChildren<UnityEngine.UI.Text>().Select(t => t.text));
            foreach (string key in new[] { "WASD", "MOUSE", "LEFT CLICK", "SPACE", "1 / 2 / 3", "R" })
                StringAssert.Contains(key, overlayText);
            Call(menu, "ToggleControls");
            Assert.IsFalse((bool)Get(menu, "ControlsVisible"));
            Assert.IsNotNull(Get(menu, "QuitButton"));

            // A previous run's state is cleared by PLAY.
            ModifyBond(20);
            PlayerUpgradeRun.Add(PlayerStatusPresets.DamageUp25);
            ((UnityEngine.UI.Button)Get(menu, "PlayButton")).onClick.Invoke();
            yield return WaitForScene("FirstArena");
            Assert.AreEqual(50, BondValue());
            Assert.AreEqual(0, PlayerUpgradeRun.Count);
            Assert.IsFalse(Stats().HasStatus(PlayerStatusPresets.DamageUp25.Id));
        }
    }
}
