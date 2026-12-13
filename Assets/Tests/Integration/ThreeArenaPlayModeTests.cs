using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TheBond.Integration.Tests
{
    /// <summary>All five sectors: load, wiring, Clear / Game Over, overlay and the sector chain.</summary>
    public class ThreeArenaPlayModeTests
    {
        public static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };

        // Mixed rosters: melee + ranged physical, slow + fast digital.
        // Sector 03 is physical-heavy (reactor deck), Sector 04 digital-heavy (data vault).
        // Physical counts include the optional elite guard of each side treasure room (S1-S3 one, S4 two, S5 none).
        static readonly int[] Physical = { 10, 11, 16, 8, 9 };   // S4 adds a Missile Mech to zone 2
        static readonly int[] Digital = { 7, 8, 5, 16, 10 };
        static int Index(string arena) => System.Array.IndexOf(Arenas, arena);
        static int ExpectedPhysical(string arena) => Physical[Index(arena)];
        static int ExpectedDigital(string arena) => Digital[Index(arena)];
        static string ExpectedNext(string arena) => Index(arena) == Arenas.Length - 1 ? "FirstArena" : Arenas[Index(arena) + 1];

        static IEnumerator Load(string arena)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{arena}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();   // before the HUD's first frame
            yield return null;
        }

        static Component Flow() => GameObject.Find("Arena Flow").GetComponent("ArenaFlow");
        static Component Hud() => GameObject.Find("Arena Flow").GetComponent("ArenaHud");
        static object Get(Component c, string property) => c.GetType().GetProperty(property).GetValue(c);
        static object Member(Component c, string name)
        {
            var property = c.GetType().GetProperty(name);
            if (property != null) return property.GetValue(c);
            return c.GetType().GetField(name).GetValue(c);
        }
        static void Call(Component c, string method) => c.GetType().GetMethod(method).Invoke(c, null);
        static object Field(Component c, string name) => new SerializedObject(c).FindProperty(name).objectReferenceValue;

        static Health[] Enemies() => GameObject.Find("Enemies").GetComponentsInChildren<Health>();

        [Test]
        public void BuildSettings_ListMainMenuThenArenasInOrder()
        {
            // MainMenu, then the StartCorridor (Awakening Chamber) PLAY enters first, then the five sectors.
            string[] expected = new[] { "MainMenu", "StartCorridor" }.Concat(Arenas).Select(a => $"Assets/Scenes/Game/{a}.unity").ToArray();
            var enabled = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            CollectionAssert.AreEqual(expected, enabled.Take(7).ToArray());
            for (int i = 0; i < 7; i++)
                Assert.AreEqual(expected[i], EditorBuildSettings.scenes[i].path, $"Build Settings index {i}");
        }

        [UnityTest]
        public IEnumerator Arena_LoadsAndWiresDistinctTargets([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Assert.AreEqual(arena, SceneManager.GetActiveScene().name);
            GameObject player = GameObject.Find("Player");
            GameObject partner = GameObject.Find("DigitalPartner");
            Assert.IsNotNull(player);
            Assert.IsNotNull(partner);
            Assert.AreSame(player.transform, Field(partner.GetComponent("PartnerFollower"), "followTarget"));
            Assert.IsNotNull(Camera.main);
            Assert.IsNotNull(Camera.main.GetComponent<AudioListener>());

            Health[] enemies = Enemies();
            Assert.AreEqual(ExpectedPhysical(arena), enemies.Count(e => e.Domain == DamageDomain.Physical));
            Assert.AreEqual(ExpectedDigital(arena), enemies.Count(e => e.Domain == DamageDomain.Digital));
            foreach (string prefab in new[] { "PhysicalEnemy", "RangedPhysicalEnemy", "DigitalEnemy", "FastDigitalEnemy" })
                Assert.IsTrue(enemies.Any(e => e.name == prefab), $"{arena} roster lacks {prefab}");
            foreach (Health enemy in enemies)
            {
                Transform expected = enemy.Domain == DamageDomain.Physical ? player.transform : partner.transform;
                Assert.AreSame(expected, Field(enemy.GetComponent("EnemyPursuer"), "target"), $"{enemy.name} targets the wrong actor");
            }

            Component flow = Flow();
            Assert.AreSame(player.GetComponent<Health>(), Get(flow, "Player"));
            Assert.AreEqual(ExpectedNext(arena), Get(flow, "NextScene"));
            Assert.AreEqual(arena == "FifthArena", Get(flow, "IsFinalSector"));
            StringAssert.StartsWith($"SECTOR 0{System.Array.IndexOf(Arenas, arena) + 1} //", (string)Get(flow, "SectorTitle"));
            Assert.IsFalse((bool)Get(Hud(), "OverlayVisible"));
        }

        [UnityTest]
        public IEnumerator Arena_CameraUsesSmaaHighAndOwnGradedVolume([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Component cameraData = Camera.main.GetComponent("UniversalAdditionalCameraData");
            Assert.IsNotNull(cameraData, "Main Camera lacks UniversalAdditionalCameraData");
            Assert.AreEqual(true, Get(cameraData, "renderPostProcessing"));
            Assert.AreEqual("SubpixelMorphologicalAntiAliasing", Get(cameraData, "antialiasing").ToString());
            Assert.AreEqual("High", Get(cameraData, "antialiasingQuality").ToString());

            Component volume = GameObject.Find("Global Volume").GetComponent("Volume");
            Assert.AreEqual(true, Member(volume, "isGlobal"));
            var profile = (Object)Member(volume, "sharedProfile");
            Assert.IsNotNull(profile);
            Assert.AreEqual($"Assets/Scenes/Game/{arena}VolumeProfile.asset", AssetDatabase.GetAssetPath(profile), "each sector has its own grade");
        }

        [UnityTest]
        public IEnumerator Arena_ClearsWhenAllEnemiesDie([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Component flow = Flow();
            Assert.IsFalse((bool)Get(flow, "IsClear"));
            foreach (Health enemy in Enemies())
                Assert.IsTrue(enemy.TryDamage(10000f, enemy.Domain));
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(flow, "IsClear"));
            Assert.IsFalse((bool)Get(flow, "IsGameOver"));
            Component hud = Hud();
            Assert.IsTrue((bool)Get(hud, "OverlayVisible"));
            if (arena == "FifthArena")
            {
                Assert.AreEqual("BODY SECURED", Get(hud, "OverlayTitle"));
                Assert.AreEqual("PLAY AGAIN", Get(hud, "PrimaryButtonLabel"));
            }
            else
            {
                Assert.AreEqual("ARENA CLEAR", Get(hud, "OverlayTitle"));
                Assert.AreEqual("NEXT SECTOR", Get(hud, "PrimaryButtonLabel"));
            }
        }

        [UnityTest]
        public IEnumerator Arena_PlayerDeathEndsGameWithoutClear([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Health player = GameObject.Find("Player").GetComponent<Health>();
            player.GetComponent<PlayerLastStand>().enabled = false;   // single-hit defeat: no Last Stand save
            Assert.IsTrue(player.TryDamage(10000f, DamageDomain.Physical));
            yield return null;
            yield return null;
            Component flow = Flow();
            Assert.IsTrue((bool)Get(flow, "IsGameOver"));
            Assert.IsFalse((bool)Get(flow, "IsClear"));
            Component hud = Hud();
            Assert.AreEqual("SIGNAL LOST", Get(hud, "OverlayTitle"));
            Assert.AreEqual("RESTART", Get(hud, "PrimaryButtonLabel"));
        }

        [UnityTest]
        public IEnumerator Arena_NextSectorLoadsFollowingScene([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            foreach (Health enemy in Enemies())
                enemy.TryDamage(10000f, enemy.Domain);
            yield return null;
            Call(Flow(), "LoadNextSector");
            for (int i = 0; i < 10 && SceneManager.GetActiveScene().name == arena; i++)
                yield return null;
            Assert.AreEqual(ExpectedNext(arena), SceneManager.GetActiveScene().name);
            Assert.IsNotNull(GameObject.Find("Arena Flow"));
        }
    }
}
