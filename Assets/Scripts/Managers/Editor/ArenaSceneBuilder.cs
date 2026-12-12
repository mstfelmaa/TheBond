using System.Collections.Generic;
using TheBond.Enemies;
using TheBond.Managers;
using TheBond.Partner;
using TheBond.Player;
using TheBond.Shared;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TheBond.Managers.EditorTools
{
    /// <summary>
    /// Builds the main menu and the three corridor sectors. Each sector is a 100 m walkway high on a megastructure
    /// running along +X (X -10..90, Z -6..6) in three zones (Breach, Escalation, Boss climax) split by laser gates: monumental window bays on the north (+Z) side look down onto a hazy
    /// megacity, a low glass parapet lines the camera-side south edge so nothing tall ever hides the player, and
    /// a baked NavMeshSurface lets NavMeshAgent enemies path around cover. Enemies sit in pockets that wake up as
    /// the player advances (EncounterDirector).
    /// </summary>
    public static class ArenaSceneBuilder
    {
        const string GameSceneFolder = "Assets/Scenes/Game/";
        const string MaterialFolder = "Assets/Scenes/Game/Materials";
        const string Env = "Assets/Models/Environment/";
        const string EnemyFolder = "Assets/Prefabs/Enemies/";

        // Corridor footprint.
        const float X0 = -10f, X1 = 90f, ZSouth = -6f, ZNorth = 6f;
        // Laser gates closing zone 1 and zone 2, and the buff terminals just before them (north side, facing the camera).
        const float Gate1X = 26f, Gate2X = 60f;
        static readonly float[] GateXs = { Gate1X, Gate2X };
        static readonly Vector3[] TerminalPositions = { new Vector3(22.5f, 0f, 4.55f), new Vector3(56.5f, 0f, 4.55f) };
        /// <summary>Build Settings order: 0 MainMenu, 1-5 the sectors.</summary>
        public static readonly string[] SceneOrder = { "MainMenu", "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        // Zone 2 "Hold the Ring" Sync Breach: ring around a data node on the north wall.
        static readonly Vector3 HackRingCentre = new Vector3(43f, 0f, 3f);
        const float HackRingRadius = 3f;
        const string BreachPocket = "Breach Reinforcements";
        static readonly Vector3 CapsulePosition = new Vector3(86.5f, 0f, 0.3f);
        // Ceiling light bars every 11 m along the north edge, with downward fill spots over the walkway.
        const float LightBarSpacing = 11f;
        static readonly Vector3 PlayerSpawn = new Vector3(-6f, 0f, 0f);

        static readonly Color Cyan = new Color(0.2f, 0.9f, 1f);
        static readonly Color SoftCyan = new Color(0.3f, 0.85f, 1f);
        static readonly Color Amber = new Color(1f, 0.6f, 0.2f);
        static readonly Color HazeGold = new Color(0.941f, 0.608f, 0.165f);    // #F09B2A
        static readonly Color BurntAmber = new Color(0.784f, 0.392f, 0.063f);  // #C86410
        static readonly Color NeonMagenta = new Color(1f, 0.071f, 0.408f);     // #FF1268
        static readonly Color NeonCyan = new Color(0f, 0.847f, 1f);            // #00D8FF
        static readonly Color DeepTeal = new Color(0.071f, 0.478f, 0.58f);     // #127A94
        static readonly Color Warning = new Color(1f, 0.16f, 0.1f);
        static readonly Color VaultSilver = new Color(0.55f, 0.6f, 1f);

        // Data pillar accents: cyan strips sit on the Unity +/-Z faces, purple on +/-X. The 45 degree camera
        // looks along +X+Z, so yaw 45 turns a cyan face toward it and yaw -45 a purple one.
        const float CyanPillarYaw = 45f;
        const float PurplePillarYaw = -45f;

        /// <summary>Builds the main menu and all three sectors and registers them, in order, in Build Settings.</summary>
        [MenuItem("TheBond/Integration/Build All Arenas")]
        public static void Build()
        {
            BuildMainMenu();
            BuildFirstArena();
            BuildSecondArena();
            BuildThirdArena();
            BuildFourthArena();
            BuildFifthArena();
            RegisterBuildScenes();
            Debug.Log("[ArenaSceneBuilder] Built MainMenu and the five sectors and registered them in Build Settings.");
        }

        static void RegisterBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            foreach (string name in SceneOrder)
                scenes.Add(new EditorBuildSettingsScene(GameSceneFolder + name + ".unity", true));
            // Keep any other scene that was already listed, after the game scenes and disabled.
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
                if (!existing.path.StartsWith(GameSceneFolder))
                    scenes.Add(new EditorBuildSettingsScene(existing.path, false));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ---------------------------------------------------------------- Sector looks
        static readonly SectorLook GoldenHaze = new SectorLook
        {
            // Golden-amber dust haze, deep brown-slate shadows (#1E0F06), warm low sun through the window bays.
            ProfilePath = GameSceneFolder + "FirstArenaVolumeProfile.asset",
            Ambient = new Color(0.3f, 0.19f, 0.11f), Exposure = 0.6f, Lift = 0.03f, BarFill = 7f,
            KeyColor = new Color(1f, 0.66f, 0.3f), KeyIntensity = 1.9f, KeyRotation = Quaternion.Euler(30f, 205f, 0f),
            FillColor = new Color(0.35f, 0.62f, 0.75f), FillIntensity = 0.4f,
            Fog = new Color(0.47f, 0.27f, 0.08f), FogStart = 40f, FogEnd = 230f,
            ColorFilter = new Color(1f, 0.92f, 0.8f), BloomTint = new Color(1f, 0.75f, 0.42f), Saturation = 14f,
            Shadow = new Color(0.118f, 0.059f, 0.024f),
        };

        static readonly SectorLook NeonPassage = new SectorLook
        {
            // Deep indigo-violet night, vivid magenta / electric cyan neon pools on the wet floor.
            ProfilePath = GameSceneFolder + "SecondArenaVolumeProfile.asset",
            Ambient = new Color(0.16f, 0.12f, 0.3f), Exposure = 0.6f, Lift = 0.035f, BarFill = 9f,
            KeyColor = new Color(0.6f, 0.48f, 1f), KeyIntensity = 0.85f, KeyRotation = Quaternion.Euler(55f, 215f, 0f),
            FillColor = new Color(0.2f, 0.75f, 1f), FillIntensity = 0.45f,
            Fog = new Color(0.075f, 0.035f, 0.15f), FogStart = 55f, FogEnd = 300f,
            ColorFilter = new Color(0.95f, 0.9f, 1f), BloomTint = new Color(1f, 0.55f, 0.85f), Saturation = 15f,
            Shadow = new Color(0.03f, 0.015f, 0.07f),
        };

        static readonly SectorLook RainyTeal = new SectorLook
        {
            // Rainy teal / midnight-blue skyline (#071E2B, #127A94), cold cyan hero light on the capsule.
            ProfilePath = GameSceneFolder + "FifthArenaVolumeProfile.asset",
            Ambient = new Color(0.1f, 0.2f, 0.25f), Exposure = 0.6f, Lift = 0.035f, BarFill = 9f,
            KeyColor = new Color(0.55f, 0.82f, 1f), KeyIntensity = 0.95f, KeyRotation = Quaternion.Euler(58f, 210f, 0f),
            FillColor = new Color(0.07f, 0.48f, 0.58f), FillIntensity = 0.5f,
            Fog = new Color(0.027f, 0.118f, 0.169f), FogStart = 50f, FogEnd = 260f,
            ColorFilter = new Color(0.88f, 0.98f, 1f), BloomTint = new Color(0.6f, 0.95f, 1f), Saturation = 12f,
            Shadow = new Color(0.01f, 0.04f, 0.06f),
        };

        static readonly SectorLook CrimsonReactor = new SectorLook
        {
            // Red-amber industrial alarm deck: hot sodium key, oxblood shadows, ember bloom.
            ProfilePath = GameSceneFolder + "ThirdArenaVolumeProfile.asset",
            Ambient = new Color(0.26f, 0.12f, 0.08f), Exposure = 0.6f, Lift = 0.03f, BarFill = 8f,
            KeyColor = new Color(1f, 0.5f, 0.28f), KeyIntensity = 1.5f, KeyRotation = Quaternion.Euler(40f, 210f, 0f),
            FillColor = new Color(1f, 0.62f, 0.3f), FillIntensity = 0.4f,
            Fog = new Color(0.2f, 0.06f, 0.035f), FogStart = 50f, FogEnd = 260f,
            ColorFilter = new Color(1f, 0.9f, 0.84f), BloomTint = new Color(1f, 0.5f, 0.3f), Saturation = 14f,
            Shadow = new Color(0.1f, 0.02f, 0.012f),
        };

        static readonly SectorLook ObsidianVault = new SectorLook
        {
            // Deep indigo-silver server gallery: cool silver key, violet fill, near-black indigo shadows.
            ProfilePath = GameSceneFolder + "FourthArenaVolumeProfile.asset",
            Ambient = new Color(0.14f, 0.14f, 0.26f), Exposure = 0.6f, Lift = 0.035f, BarFill = 9f,
            KeyColor = new Color(0.78f, 0.8f, 1f), KeyIntensity = 0.95f, KeyRotation = Quaternion.Euler(52f, 215f, 0f),
            FillColor = new Color(0.45f, 0.35f, 1f), FillIntensity = 0.45f,
            Fog = new Color(0.045f, 0.045f, 0.11f), FogStart = 55f, FogEnd = 300f,
            ColorFilter = new Color(0.92f, 0.94f, 1f), BloomTint = new Color(0.7f, 0.75f, 1f), Saturation = 10f,
            Shadow = new Color(0.03f, 0.03f, 0.08f),
        };

        static readonly SectorLook MenuLook = new SectorLook
        {
            ProfilePath = GameSceneFolder + "MainMenuVolumeProfile.asset",
            Ambient = new Color(0.32f, 0.2f, 0.11f), Exposure = 0.55f, Lift = 0.03f, BarFill = 6f,
            KeyColor = new Color(1f, 0.64f, 0.28f), KeyIntensity = 1.8f, KeyRotation = Quaternion.Euler(14f, 195f, 0f),
            FillColor = new Color(0.3f, 0.55f, 0.7f), FillIntensity = 0.2f,
            Fog = new Color(0.55f, 0.32f, 0.1f), FogStart = 30f, FogEnd = 420f,
            ColorFilter = new Color(1f, 0.92f, 0.8f), BloomTint = new Color(1f, 0.75f, 0.42f), Saturation = 14f,
            Shadow = new Color(0.118f, 0.059f, 0.024f),
        };

        enum Kind { Physical, Ranged, Digital, Fast, Heavy, Disruptor, Boss, DigitalBoss }

        readonly struct Spawn
        {
            public readonly Kind Kind;
            public readonly Vector3 Position;
            public Spawn(Kind kind, float x, float z) { Kind = kind; Position = new Vector3(x, 0f, z); }
        }

        sealed class PocketSpec
        {
            public readonly string Name;
            public readonly float TriggerX;
            public readonly int Zone;
            public readonly Spawn[] Spawns;
            public PocketSpec(string name, float triggerX, int zone, params Spawn[] spawns) { Name = name; TriggerX = triggerX; Zone = zone; Spawns = spawns; }
        }

        static Spawn P(float x, float z) => new Spawn(Kind.Physical, x, z);
        static Spawn R(float x, float z) => new Spawn(Kind.Ranged, x, z);
        static Spawn D(float x, float z) => new Spawn(Kind.Digital, x, z);
        static Spawn F(float x, float z) => new Spawn(Kind.Fast, x, z);
        static Spawn H(float x, float z) => new Spawn(Kind.Heavy, x, z);
        static Spawn X(float x, float z) => new Spawn(Kind.Disruptor, x, z);
        static Spawn B(float x, float z) => new Spawn(Kind.Boss, x, z);
        static Spawn N(float x, float z) => new Spawn(Kind.DigitalBoss, x, z);

        // Floor-detail tiles: roots on the 2 m grid (x -8..90, z -4..6); a root covers X/Z [root-2, root].
        static IEnumerable<Vector2Int> Row(int z, int fromX, int toX, int step)
        {
            for (int x = fromX; x <= toX; x += step) yield return new Vector2Int(x, z);
        }

        static Vector2Int[] Tiles(params IEnumerable<Vector2Int>[] groups)
        {
            var all = new HashSet<Vector2Int>();
            foreach (var g in groups) all.UnionWith(g);
            return new List<Vector2Int>(all).ToArray();
        }

        // Height that puts something at depth z (metres north of the walkway centre) into the window band of the
        // 45 degree orthographic camera for a player level with it: screen-up = z + 0.707 * y.
        static float WindowBandY(float z, float screenUp) => (screenUp - z) / 0.707f;

        // ---------------------------------------------------------------- Sector 01: Golden haze corridor
        [MenuItem("TheBond/Integration/Build Arena/01 First Arena")]
        public static void BuildFirstArena()
        {
            // A dashed guide line down the centre lane, with cross-hatches at each encounter pocket.
            var arena = new ArenaBuild("SECTOR 01 // GOLDEN HAZE CORRIDOR", "SecondArena", false, GoldenHaze, BurntAmber, HazeGold,
                Tiles(Row(2, -6, 88, 4), Row(0, 6, 6, 1), Row(4, 6, 6, 1), Row(0, 18, 18, 1), Row(4, 18, 18, 1), Row(0, 44, 44, 1), Row(4, 44, 44, 1), Row(0, 78, 78, 1), Row(4, 78, 78, 1)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (-1.5f, 1.5f, 70f), (10f, -2f, 15f), (13f, 3f, -20f), (21f, -1f, 25f),
                         (33f, -1f, 25f), (38f, 3.4f, -10f), (48f, -2.6f, 80f), (53f, 2.2f, -25f),
                         (68f, -3f, 15f), (70f, 2.6f, -20f), (84f, -1.5f, 75f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 24f), (-7.4f, 5.15f, -12f), (8f, 5f, 30f), (15f, -5f, 18f), (16.2f, -4.85f, -22f),
                         (31f, -5f, 15f), (42f, 5f, 33f), (51f, -5f, 28f), (64f, -5f, 15f), (73f, 5f, -18f), (88f, -5f, 28f), (88.4f, 4.6f, -16f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (float x in new[] { 7f, 34f, 50f, 67f, 81f })
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, CyanPillarYaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(88.6f, 0f, -3f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(88.6f, 0f, -4.05f), d, 90f);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(89.3f, 0f, 3.4f), d, -90f);

            for (float x = -6f; x <= 86f; x += 8f)
                PointLight(l, "Window Sun Pool", new Vector3(x, 3f, 5f), HazeGold, 2.6f, 7.5f);
            for (float x = -4f; x <= 88f; x += 8f)
                PointLight(l, "Guide Line Accent", new Vector3(x, 0.35f, 1f), Cyan, 0.8f, 2.4f);
            for (float x = -4f; x <= 88f; x += 12f)
                PointLight(l, "Parapet Rim Glow", new Vector3(x, 0.6f, -5.5f), BurntAmber, 1.3f, 4f);
            PointLight(l, "Terminal Glow", new Vector3(88.8f, 1.3f, 3.4f), SoftCyan, 1.4f, 3f);

            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            Towers(b, towerA, 32f, 11, new[] { 22f, 34f, 48f, 64f }, -6f, 170f, 11f, 1.3f, 2.1f, 5f);
            Overpass(b, 19f, WindowBandY(19f, 5.2f), -10f, 180f, 3.5f);
            Overpass(b, 40f, WindowBandY(40f, 4.2f), -4f, 190f, 4.5f);

            arena.AddExplosives((12f, -4.6f), (13f, -4.2f), (31f, 4.5f), (46f, -4.6f), (47f, -4.2f), (70f, 4.5f));
            arena.AddMemory(24f, -4.4f);
            arena.AddMemory(64f, -3.9f);
            arena.Finish("FirstArena", 1, "WARDEN-01", new[]
            {
                // Zone 1 (Breach): exactly 3 PhysicalEnemy + 3 DigitalEnemy across the sector (COMBAT's FirstArena test).
                new PocketSpec("Breach A", float.NegativeInfinity, 0, D(2f, 3f), D(3f, -2.5f), D(5f, 1f), P(6.5f, -3.6f)),
                new PocketSpec("Breach B", 10f, 0, P(16f, 2.8f), F(18.5f, 0f), R(21f, -3.2f)),
                new PocketSpec("Escalation", Gate1X + 2f, 1, P(36f, -2f), R(40f, 3f), H(44f, 0f), X(46f, -3f), F(50f, 2f)),
                new PocketSpec("Boss Climax", Gate2X + 4f, 2, B(78f, 0f), R(74f, -4f), F(76f, 4f), R(82f, 3f)),
            });
        }

        // ---------------------------------------------------------------- Sector 02: Neon magenta passage
        [MenuItem("TheBond/Integration/Build Arena/02 Second Arena")]
        public static void BuildSecondArena()
        {
            var arena = new ArenaBuild("SECTOR 02 // NEON MAGENTA PASSAGE", "ThirdArena", false, NeonPassage, NeonMagenta, new Color(1f, 0.82f, 0.95f),
                Tiles(Row(0, -6, 88, 8), Row(2, -2, 88, 8), Row(4, 2, 88, 8)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (0f, -0.5f, 80f), (11f, 2f, -15f), (12f, -3f, 20f), (20f, -0.5f, 85f),
                         (31f, 1.5f, -15f), (37f, -3.4f, 10f), (49f, 2.4f, -25f), (52f, -2f, 85f),
                         (67f, 2.6f, -15f), (69f, -2.8f, 20f), (85f, 1f, 80f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (var (x, z) in new[] { (14.5f, 5.05f), (15.55f, 5.05f), (39f, -5.05f), (62.5f, 5.05f), (63.55f, 5.05f), (80f, -5.05f) })
                PlaceProp(rack, "Server Rack", new Vector3(x, 0f, z), d);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            int n = 0;
            foreach (float x in new[] { 6f, 33f, 70f, 84f })
            {
                bool cyan = n++ % 2 == 0;
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, cyan ? CyanPillarYaw : PurplePillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, 4.1f), cyan ? NeonCyan : NeonMagenta, 1.6f, 3.5f);
            }
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, -4.8f, 21f), (-7.3f, -5.1f, -14f), (19f, -5f, 27f), (49f, 5f, 34f), (57f, -5f, -20f), (88f, -4.7f, -20f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(89.3f, 0f, 3.4f), d, -90f);

            n = 0;
            for (float x = -6f; x <= 86f; x += 6f)
            {
                bool magenta = n++ % 2 == 0;
                PointLight(l, magenta ? "Magenta Pool" : "Cyan Pool", new Vector3(x, 1.3f, magenta ? 3.6f : -3.6f), magenta ? NeonMagenta : NeonCyan, 3.4f, 6f);
            }
            for (float x = -2f; x <= 86f; x += 11f)
                PointLight(l, "Window Neon Spill", new Vector3(x, 3.2f, 5.2f), new Color(0.55f, 0.3f, 1f), 1.8f, 6f);

            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 22, new[] { 24f, 36f, 50f, 66f }, -6f, 170f, 10f, 1.2f, 1.9f, 0f);
            Material magentaAd = BillboardMaterial("M_Billboard_Magenta", NeonMagenta);
            Material cyanAd = BillboardMaterial("M_Billboard_Cyan", NeonCyan);
            n = 0;
            for (float x = 4f; x <= 160f; x += 13f)
            {
                bool magenta = n++ % 2 == 0;
                float z = magenta ? 11f : 15f;
                Billboard(b, new Vector3(x, WindowBandY(z, 3.2f), z), 205f, magenta ? 2.4f : 2.8f, magenta ? magentaAd : cyanAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(z, 4.6f), z - 2f), magenta ? NeonMagenta : NeonCyan, 6f, 14f);
            }
            Overpass(b, 9.5f, WindowBandY(9.5f, 3.6f), -12f, 180f, 1.6f);
            Overpass(b, 27f, WindowBandY(27f, 5f), -8f, 190f, 3f);

            arena.AddExplosives((10f, -4.6f), (11f, -4.2f), (18f, 4.4f), (35f, -4.6f), (50f, 4.5f), (51.2f, 4.2f), (72f, -4.6f), (80f, 4.5f));
            arena.AddHackZone();
            arena.AddMemory(24f, -4.4f);
            arena.AddMemory(65f, -3.9f);
            arena.Finish("SecondArena", 2, "VEX-09 ENFORCER", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, P(4f, -3f), D(3f, 3f), R(8.5f, 1.8f)),
                new PocketSpec("Breach B", 8f, 0, P(15f, 2f), D(17f, -0.5f), F(21f, 3f)),
                new PocketSpec("Escalation", Gate1X + 2f, 1, R(34f, -3f), H(38f, -1f), X(48f, -2f), P(50f, 0f), F(52f, 3f)),
                new PocketSpec(BreachPocket, float.PositiveInfinity, 1, P(55f, -3f), F(56f, 3f), R(57f, 0f)),
                new PocketSpec("Boss Climax", Gate2X + 4f, 2, B(78f, 0f), H(74f, 3.5f), D(75f, -3.5f), F(83f, -2f)),
            });
        }

        // ---------------------------------------------------------------- Sector 03: Crimson reactor deck
        [MenuItem("TheBond/Integration/Build Arena/03 Third Arena")]
        public static void BuildThirdArena()
        {
            // Hazard-striped reactor deck: red-amber alarm light and dense explosive node traps.
            var arena = new ArenaBuild("SECTOR 03 // CRIMSON REACTOR DECK", "FourthArena", false, CrimsonReactor, Warning, new Color(1f, 0.82f, 0.7f),
                Tiles(Row(-2, -6, 88, 6), Row(2, -4, 88, 6), Row(4, 8, 80, 12)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (0f, 1f, 70f), (12f, -1.5f, 20f), (17f, 3f, -15f), (21f, -2.5f, 10f),
                         (31f, 1f, 15f), (36f, -2f, 80f), (49f, -1f, 25f), (53f, 3.2f, -20f),
                         (68f, 2.6f, -20f), (70f, -3f, 15f), (86f, 0.5f, 80f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 20f), (-7.4f, -5f, -15f), (8f, 5f, 25f), (27.5f, 5.1f, 10f), (38f, 5f, -20f),
                         (58f, -5f, 30f), (64f, 5f, -12f), (88f, 4.6f, 18f), (88.3f, -4.8f, -25f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (var (x, z) in new[] { (11.5f, 5.05f), (12.55f, 5.05f), (75f, 5.05f), (76.05f, 5.05f) })
                PlaceProp(rack, "Reactor Control Rack", new Vector3(x, 0f, z), d);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (float x in new[] { 5f, 33f, 49f, 69f, 82f })
            {
                PlaceProp(pillar, "Coolant Pillar", new Vector3(x, 0f, 4.9f), d, CyanPillarYaw);
                PointLight(l, "Coolant Glow", new Vector3(x, 2.2f, 4.1f), Amber, 1.4f, 3.2f);
            }
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(89.3f, 0f, 3.4f), d, -90f);

            // Rotating-alarm feel: alternating red / amber pools along the window line and the parapet.
            int n = 0;
            for (float x = -6f; x <= 86f; x += 7f)
            {
                bool red = n++ % 2 == 0;
                PointLight(l, red ? "Alarm Light (Red)" : "Alarm Light (Amber)", new Vector3(x, 2.9f, 5.2f), red ? Warning : Amber, 2.2f, 5.5f);
            }
            for (float x = -4f; x <= 88f; x += 10f)
                PointLight(l, "Reactor Floor Glow", new Vector3(x, 0.5f, -5.4f), new Color(1f, 0.35f, 0.12f), 1.6f, 4.2f);

            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            Towers(b, towerA, 32f, 44, new[] { 22f, 34f, 48f, 64f }, -6f, 170f, 11f, 1.2f, 2f, 3f);
            Material redAd = BillboardMaterial("M_Billboard_Red", new Color(1f, 0.2f, 0.12f));
            for (float x = 12f; x <= 160f; x += 26f)
            {
                Billboard(b, new Vector3(x, WindowBandY(13f, 3.2f), 13f), 205f, 2.6f, redAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(13f, 4.6f), 11f), Warning, 5f, 13f);
            }
            Overpass(b, 24f, WindowBandY(24f, 4.8f), -8f, 190f, 3.5f);

            // Densest trap field: clusters by every cover line.
            arena.AddExplosives((10f, -4.6f), (11f, -4.2f), (15f, 4.4f), (16f, 4.1f), (19f, 0.6f),
                (32f, -4.6f), (33f, -4.2f), (36f, 4.4f), (48f, -4.6f), (50f, -4.3f), (53f, 4.6f),
                (66f, -4.6f), (67f, -4.2f), (71f, 4.5f), (76f, -4.6f), (79f, 4.6f), (80.2f, 4.2f), (85f, -4.4f));
            arena.AddHackZone();
            arena.AddMemory(24f, -4.4f);
            arena.Finish("ThirdArena", 3, "PYRE-04 JUGGERNAUT", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, P(3f, -3f), P(5f, 2.5f), D(4f, 0f), R(8f, -1f)),
                new PocketSpec("Breach B", 8f, 0, H(16f, 1f), F(18f, -3f), R(21f, 3f)),
                new PocketSpec("Escalation", Gate1X + 2f, 1, H(34f, -2f), R(38f, 2.5f), X(47f, -3f), P(49f, 2f), F(51f, 0f)),
                new PocketSpec(BreachPocket, float.PositiveInfinity, 1, P(55f, -3f), R(56f, 3f), H(57f, 0f)),
                new PocketSpec("Boss Climax", Gate2X + 4f, 2, B(78f, 0f), R(73f, -4f), P(75f, 4f), H(82f, -2f)),
            });
        }

        // ---------------------------------------------------------------- Sector 04: Obsidian data vault
        [MenuItem("TheBond/Integration/Build Arena/04 Fourth Arena")]
        public static void BuildFourthArena()
        {
            // Deep indigo-silver server gallery; digital-heavy waves and the NULL-SOVEREIGN digital boss.
            var arena = new ArenaBuild("SECTOR 04 // OBSIDIAN DATA VAULT", "FifthArena", false, ObsidianVault, VaultSilver, new Color(0.85f, 0.88f, 1f),
                Tiles(Row(0, -6, 88, 4), Row(4, -4, 88, 8)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (var (x, z) in new[] { (11f, 5.05f), (12.05f, 5.05f), (13.1f, 5.05f), (14.15f, 5.05f), (47f, 5.05f), (48.05f, 5.05f), (49.1f, 5.05f),
                         (69f, 5.05f), (70.05f, 5.05f), (71.1f, 5.05f), (72.15f, 5.05f), (36f, -5.05f), (62f, -5.05f) })
            {
                PlaceProp(rack, "Vault Server Rack", new Vector3(x, 0f, z), d);
            }
            for (float x = 12.5f; x <= 72f; x += 29.5f)
                PointLight(l, "Server Row Glow", new Vector3(x, 1.6f, 4.2f), new Color(0.5f, 0.55f, 1f), 2f, 5f);
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (0f, -0.5f, 80f), (11f, 1.8f, -15f), (18f, -2.2f, 20f), (31f, 1.2f, -15f),
                         (36f, -2.5f, 80f), (50f, -1.5f, 25f), (53f, 2.4f, -20f), (68f, -2.5f, 15f), (70f, 2.4f, -20f), (86f, 0.5f, 80f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            int n = 0;
            foreach (float x in new[] { 6f, 30f, 66f, 80f })
            {
                bool cyan = n++ % 2 == 0;
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, cyan ? CyanPillarYaw : PurplePillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, 4.1f), cyan ? NeonCyan : new Color(0.62f, 0.4f, 1f), 1.5f, 3.4f);
            }
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 15f), (-7.4f, -5f, -20f), (25f, 5f, 18f), (58f, -5f, -14f), (88f, 4.6f, 22f), (88.3f, -4.8f, -18f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(89.3f, 0f, 3.4f), d, -90f);

            n = 0;
            for (float x = -6f; x <= 86f; x += 8f)
            {
                bool silver = n++ % 2 == 0;
                PointLight(l, silver ? "Silver Pool" : "Indigo Pool", new Vector3(x, 1.4f, silver ? 3.4f : -3.4f), silver ? new Color(0.8f, 0.85f, 1f) : new Color(0.45f, 0.35f, 1f), 2.6f, 6f);
            }
            for (float x = 0f; x <= 88f; x += 11f)
                PointLight(l, "Parapet Rim Glow", new Vector3(x, 0.6f, -5.5f), new Color(0.55f, 0.6f, 1f), 1.4f, 4f);

            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 55, new[] { 24f, 36f, 50f, 66f }, -6f, 170f, 10f, 1.2f, 2f, 0f);
            Material violetAd = BillboardMaterial("M_Billboard_Violet", new Color(0.6f, 0.45f, 1f));
            Material silverAd = BillboardMaterial("M_Billboard_Silver", new Color(0.8f, 0.86f, 1f));
            n = 0;
            for (float x = 6f; x <= 160f; x += 17f)
            {
                bool violet = n++ % 2 == 0;
                float z = violet ? 12f : 15f;
                Billboard(b, new Vector3(x, WindowBandY(z, 3.2f), z), 205f, 2.6f, violet ? violetAd : silverAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(z, 4.6f), z - 2f), violet ? new Color(0.6f, 0.45f, 1f) : new Color(0.8f, 0.86f, 1f), 5f, 13f);
            }
            Overpass(b, 18f, WindowBandY(18f, 4.4f), -10f, 190f, 2.5f);

            arena.AddExplosives((9f, -4.6f), (10f, -4.2f), (24f, -4.4f), (33f, 4.5f), (47f, -4.6f), (52f, -4.4f), (75f, 4.6f), (81f, -4.6f));
            arena.AddHackZone();
            arena.AddMemory(19f, -4.4f);
            arena.AddMemory(65f, -3.9f);
            arena.Finish("FourthArena", 4, "NULL-SOVEREIGN", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, D(2f, 3f), D(3f, -2.5f), F(5f, 1f), P(7f, -3.5f)),
                new PocketSpec("Breach B", 8f, 0, D(15f, 2f), X(17f, -1f), F(20f, 3f), R(21f, -3f)),
                new PocketSpec("Escalation", Gate1X + 2f, 1, X(34f, -3f), D(37f, 2f), F(47f, -2f), H(49f, 3f), X(51f, 0f)),
                new PocketSpec(BreachPocket, float.PositiveInfinity, 1, F(55f, -3f), D(56f, 3f), X(57f, 0f)),
                new PocketSpec("Boss Climax", Gate2X + 4f, 2, N(78f, 0f), D(73f, -4f), F(75f, 4f), X(82f, 3f), R(80f, -3f)),
            });
        }

        // ---------------------------------------------------------------- Sector 05: Rainy teal containment (final)
        [MenuItem("TheBond/Integration/Build Arena/05 Fifth Arena")]
        public static void BuildFifthArena()
        {
            // The pathway converges on the capsule at the far east end, behind the boss arena.
            var arena = new ArenaBuild("SECTOR 05 // RAINY TEAL CONTAINMENT", "FirstArena", true, RainyTeal, DeepTeal, new Color(0.82f, 0.96f, 1f),
                Tiles(Row(2, -6, 76, 6), Row(2, 78, 88, 2), Row(0, 84, 84, 1), Row(4, 84, 84, 1)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // The rescue objective: the 3.4 m capsule holding his physical body, framed by a barricade ring and
            // lit by a cold hero spot from the camera side so the glass, the body and the plinth all read.
            PlaceProp(Load(Env + "ENV_ContainmentCapsule.fbx"), "Containment Capsule (Rescue Objective)", CapsulePosition, d);
            SpotLight(l, "Capsule Hero Spot", CapsulePosition + new Vector3(-4.5f, 9f, -4.5f), CapsulePosition + new Vector3(0f, 1.4f, 0f), new Color(0.6f, 0.96f, 1f), 60f, 18f, 40f);
            SpotLight(l, "Capsule Rim Spot", CapsulePosition + new Vector3(2.5f, 7f, 3.5f), CapsulePosition + new Vector3(0f, 2f, 0f), new Color(0.35f, 0.85f, 1f), 26f, 12f, 34f);
            PointLight(l, "Capsule Glow", CapsulePosition + new Vector3(0f, 1.8f, -0.9f), Cyan, 4.5f, 6.5f);
            PointLight(l, "Capsule Under Glow", CapsulePosition + new Vector3(0f, 0.4f, -1.1f), Cyan, 3f, 3.5f);
            PointLight(l, "Capsule Crown Glow", CapsulePosition + new Vector3(0f, 3.8f, -0.4f), new Color(0.75f, 1f, 1f), 2.5f, 4f);

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (83.4f, -2.6f, 25f), (83.4f, 3.2f, -25f), (88.6f, -3.4f, -30f), (88.6f, 3.6f, 30f) })
                PlaceProp(barricade, "Barricade (Capsule Ring)", new Vector3(x, 0f, z), d, yaw);
            foreach (var (x, z, yaw) in new[] { (0f, 1f, 70f), (10f, -2.5f, 15f), (20f, 2.8f, -20f), (20.5f, -3.6f, 10f),
                         (34f, 1.5f, 20f), (40f, -2f, 80f), (49f, 3f, -15f), (53f, -1.5f, 25f),
                         (68f, 2.8f, -20f), (70f, -3f, 15f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (float x in new[] { 8f, 33f, 67f })
            {
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, CyanPillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, 4.1f), SoftCyan, 1.3f, 3.2f);
            }
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(88.6f, 0f, -5.1f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(80f, 0f, -5.05f), d);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 19f), (15f, -5f, 28f), (31f, -5f, 33f), (38f, 5f, -24f), (58f, -5f, 20f), (74f, 5f, -15f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Capsule Terminal", new Vector3(89.2f, 0f, 1.6f), d, -90f);
            PointLight(l, "Terminal Glow", new Vector3(88.7f, 1.3f, 1.6f), SoftCyan, 1.4f, 3f);

            int n = 0;
            for (float x = -4f; x <= 80f; x += 8f)
            {
                bool red = n++ % 2 == 0;
                PointLight(l, red ? "Warning Light (Red)" : "Warning Light (Amber)", new Vector3(x, 2.8f, 5.3f), red ? Warning : Amber, 1.5f, 4.5f);
            }
            for (float x = 0f; x <= 88f; x += 10f)
                PointLight(l, "Parapet Rim Glow", new Vector3(x, 0.6f, -5.5f), DeepTeal, 1.8f, 4f);

            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 33, new[] { 22f, 34f, 48f, 64f }, -6f, 170f, 10.5f, 1.2f, 2f, 0f);
            Material tealAd = BillboardMaterial("M_Billboard_Teal", new Color(0.2f, 0.95f, 1f));
            foreach (float x in new[] { 10f, 46f, 84f, 122f, 156f })
            {
                Billboard(b, new Vector3(x, WindowBandY(13f, 3.2f), 13f), 205f, 2.6f, tealAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(13f, 4.6f), 11f), NeonCyan, 6f, 14f);
            }
            Overpass(b, 30f, WindowBandY(30f, 4.8f), -8f, 190f, 3.5f);

            arena.AddRain(new Color(0.55f, 0.85f, 0.95f, 0.2f));
            arena.AddExplosives((11f, -4.6f), (12f, -4.2f), (28f, 4.5f), (36f, -4.6f), (50f, 4.6f), (63f, -4.6f), (74f, -4.5f), (79f, 4.6f));
            arena.AddHackZone();
            arena.AddMemory(25f, -4.4f);
            arena.Finish("FifthArena", 5, "AEGIS CONTAINMENT GUARD", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, P(3f, -3f), D(4f, 3f), F(6.5f, 0f)),
                new PocketSpec("Breach B", 6f, 0, R(14f, -3.5f), D(16f, -1f), P(18f, 2f)),
                new PocketSpec("Escalation", Gate1X + 2f, 1, H(36f, 2f), X(38f, -3f), R(48f, 3.5f), X(50f, -1f), F(52f, -3f)),
                new PocketSpec(BreachPocket, float.PositiveInfinity, 1, R(55f, -3f), X(56f, 3f), F(57f, 0f)),
                new PocketSpec("Boss Climax", Gate2X + 4f, 2, B(76f, 0f), R(72f, 3.8f), R(72f, -3.8f), X(80f, 3f), D(80f, -3f)),
            });
        }

        // ---------------------------------------------------------------- Main menu
        [MenuItem("TheBond/Integration/Build Main Menu")]
        public static void BuildMainMenu()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ApplyLighting(MenuLook);

            // A short window gallery high above a golden megacity.
            var set = new GameObject("Gallery").transform;
            GameObject floorModel = Load(Env + "ENV_Floor_2x2.fbx");
            for (int x = -10; x <= 22; x += 2)
                for (int z = -4; z <= 6; z += 2)
                    Place(floorModel, "Floor", new Vector3(x, 0f, z), set);
            GameObject window = Load(Env + "ENV_WindowWall_4x4.fbx");
            for (float x = -14f; x <= 22f; x += 4f)
                NoGlassShadow(Place(window, "Window Bay", new Vector3(x, 0f, 6f), set, 180f));
            var lights = new GameObject("Accent Lights").transform;
            for (float x = -6f; x <= 18f; x += 8f)
                PointLight(lights, "Window Sun Pool", new Vector3(x, 3f, 5f), HazeGold, 3.2f, 8f);
            GameObject bar = Load(Env + "ENV_CeilingLightBar_6x1.fbx");
            for (float x = -6f; x <= 18f; x += 8f)
            {
                Place(bar, "Ceiling Light Bar", new Vector3(x, 4.1f, 1.5f), set);
                SpotLight(lights, "Ceiling Fill", new Vector3(x, 4f, 1.5f), new Vector3(x, 0f, 1.5f), new Color(1f, 0.92f, 0.82f), MenuLook.BarFill, 10f, 120f);
            }

            // Perspective vista: the towers stand at their full height in the haze.
            var backdrop = new GameObject("Megacity Backdrop").transform;
            var rng = new System.Random(5);
            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            for (int i = 0; i < 22; i++)
            {
                float z = 30f + i * 7f + (float)rng.NextDouble() * 6f;
                float x = -50f + (float)rng.NextDouble() * 110f;
                float scale = 1.2f + (float)rng.NextDouble() * 1.4f;
                GameObject model = i % 3 == 0 ? towerB : towerA;
                GameObject tower = Place(model, "City Tower", new Vector3(x, -40f - (float)rng.NextDouble() * 20f, z), backdrop, (float)rng.NextDouble() * 360f);
                tower.transform.localScale = Vector3.one * scale;
            }
            Overpass(backdrop, 34f, -7f, -40f, 60f, 2.5f);
            Overpass(backdrop, 70f, 14f, -60f, 80f, 4f);

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 46f;
            camera.farClipPlane = 600f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.Lerp(MenuLook.Fog, MenuLook.Shadow, 0.5f);
            cameraObject.transform.SetPositionAndRotation(new Vector3(4f, 1.7f, -4.5f), Quaternion.LookRotation(new Vector3(0f, 3.4f, 34f)));
            cameraObject.AddComponent<AudioListener>();
            ConfigureCameraData(camera);
            AddVolume(MenuLook);

            var menu = new GameObject("Main Menu");
            menu.AddComponent<MainMenu>();
            menu.AddComponent<ArenaAudio>();

            EditorSceneManager.SaveScene(scene, GameSceneFolder + "MainMenu.unity");
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaSceneBuilder] Built MainMenu.");
        }

        // ---------------------------------------------------------------- Shared corridor shell
        /// <summary>Per-sector grade, haze and key / fill lighting.</summary>
        sealed class SectorLook
        {
            public string ProfilePath;
            public Color Ambient, KeyColor, FillColor, Fog, ColorFilter, BloomTint, Shadow;
            public float KeyIntensity, FillIntensity, Saturation, FogStart, FogEnd;
            /// <summary>URP post exposure, LiftGammaGain shadow lift and the ceiling-bar fill spot intensity.</summary>
            public float Exposure = 0.5f, Lift = 0.06f, BarFill = 8f;
            public Quaternion KeyRotation;
        }

        /// <summary>Clarity pass 2 scalars: flat ambient, fill light, local point accents and emissive signage.</summary>
        const float AmbientScale = 0.4f, FillScale = 0.6f, AccentIntensityScale = 0.7f, AccentRangeScale = 0.7f, SignEmission = 1.6f;

        static void ApplyLighting(SectorLook look)
        {
            // Clarity pass 2: no global veil. Fog is off (the corridor is only ~30 m deep on screen), and the flat
            // ambient is cut so shadows stay dark and the key / fill / local accents carry the image.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = look.Ambient * AmbientScale;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = false;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = look.Fog;
            RenderSettings.fogDensity = 0.001f;
            RenderSettings.fogStartDistance = look.FogStart;
            RenderSettings.fogEndDistance = look.FogEnd;
            Directional("Key Light", look.KeyColor, look.KeyIntensity, look.KeyRotation, true);
            Directional("Fill Light", look.FillColor, look.FillIntensity * FillScale, Quaternion.Euler(35f, look.KeyRotation.eulerAngles.y + 180f, 0f), false);
        }

        static void ConfigureCameraData(Camera camera)
        {
            UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;
        }

        static void AddVolume(SectorLook look)
        {
            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = BuildVolumeProfile(look);
        }

        sealed class ArenaBuild
        {
            readonly Scene scene;
            readonly string sectorTitle;
            readonly string nextScene;
            readonly bool finalSector;
            readonly SectorLook look;
            readonly GameObject floor;
            Color rainColor;
            bool rain;
            public readonly Transform Dressing;
            public readonly Transform Lights;
            public readonly Transform Backdrop;

            readonly List<GateParts> gates = new List<GateParts>();
            readonly List<GameObject> terminals = new List<GameObject>();

            sealed class GateParts
            {
                public float X;
                public GameObject Root, Beams;
                public Light Light;
            }

            public ArenaBuild(string sectorTitle, string nextScene, bool finalSector, SectorLook look, Color facadeBand, Color barLight, Vector2Int[] detailTiles)
            {
                this.look = look;
                this.sectorTitle = sectorTitle;
                this.nextScene = nextScene;
                this.finalSector = finalSector;
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                ApplyLighting(look);

                // Walkway: wet concrete tiles on the 2 m grid over one box collider (the NavMesh bakes on it).
                floor = new GameObject("Corridor Floor");
                var ground = new GameObject("Ground Collider");
                ground.transform.SetParent(floor.transform);
                var groundCollider = ground.AddComponent<BoxCollider>();
                groundCollider.center = new Vector3((X0 + X1) / 2f, -0.1f, 0f);
                groundCollider.size = new Vector3(X1 - X0, 0.2f, ZNorth - ZSouth);
                GameObject floorModel = Load(Env + "ENV_Floor_2x2.fbx");
                GameObject detailModel = Load(Env + "ENV_FloorDetail_2x2.fbx");
                var details = new HashSet<Vector2Int>(detailTiles);
                for (int x = (int)X0 + 2; x <= (int)X1; x += 2)
                    for (int z = (int)ZSouth + 2; z <= (int)ZNorth; z += 2)
                    {
                        bool detail = details.Contains(new Vector2Int(x, z));
                        Place(detail ? detailModel : floorModel, detail ? "Floor Detail" : "Floor", new Vector3(x, 0f, z), floor.transform);
                    }

                var shell = new GameObject("Corridor Shell").transform;
                // North: monumental window bays (yaw 180 puts the corridor face at Z 6, the exterior beyond).
                GameObject window = Load(Env + "ENV_WindowWall_4x4.fbx");
                for (float x = X0; x < X1; x += 4f)
                    NoGlassShadow(Place(window, "Window Bay", new Vector3(x, 0f, ZNorth), shell, 180f));
                // South (camera side) and west end: low glass parapet, never taller than 0.9 m.
                GameObject parapet = Load(Env + "ENV_GlassParapet_2x1.fbx");
                for (float x = X0; x < X1; x += 2f)
                    NoGlassShadow(Place(parapet, "Glass Parapet", new Vector3(x + 2f, 0f, ZSouth), shell));
                for (float z = ZSouth; z < ZNorth; z += 2f)
                    NoGlassShadow(Place(parapet, "Glass Parapet (West)", new Vector3(X0, 0f, z), shell, 90f));
                // East end: facility wall with the sector's security door.
                GameObject wall = Load(Env + "ENV_Wall_2x3.fbx");
                GameObject door = Load(Env + "ENV_SecurityDoor_2x3.fbx");
                for (float z = ZSouth; z < ZNorth; z += 2f)
                {
                    bool isDoor = Mathf.Approximately(z, 0f);
                    Place(isDoor ? door : wall, isDoor ? "East Security Door" : "East Wall", new Vector3(X1, 0f, z), shell, 90f);
                }
                PointLight(shell, "Security Door Glow", new Vector3(X1 - 0.8f, 2.4f, 1f), Amber, 1.8f, 4f);
                // Invisible barriers: 3 m tall behind the parapets for movement, 4 m along the window wall.
                Barrier(shell, "North Barrier", new Vector3((X0 + X1) / 2f, 2f, ZNorth + 0.25f), new Vector3(X1 - X0, 4f, 0.5f));
                Barrier(shell, "South Barrier", new Vector3((X0 + X1) / 2f, 1.5f, ZSouth - 0.1f), new Vector3(X1 - X0, 3f, 0.3f));
                Barrier(shell, "West Barrier", new Vector3(X0 - 0.1f, 1.5f, 0f), new Vector3(0.3f, 3f, ZNorth - ZSouth));
                Barrier(shell, "East Barrier", new Vector3(X1, 1.5f, 0f), new Vector3(0.3f, 3f, ZNorth - ZSouth));
                BuildFacade(shell, look, facadeBand);

                Dressing = new GameObject("Set Dressing").transform;
                Lights = new GameObject("Accent Lights").transform;
                Backdrop = new GameObject("Megacity Backdrop").transform;
                BuildCeilingLights(look, barLight);
                BuildZoneGates();
            }

            // ENV_CeilingLightBar_6x1 fixtures hung along the north edge (high enough that the 45 degree camera
            // only loses floor beyond the window wall behind them) and bright downward fill spots over the lane.
            static void BuildCeilingLights(SectorLook look, Color tint)
            {
                var root = new GameObject("Ceiling Lights").transform;
                GameObject bar = Load(Env + "ENV_CeilingLightBar_6x1.fbx");
                Color fill = Color.Lerp(Color.white, tint, 0.35f);
                for (float x = X0 + 6f; x <= X1 - 4f; x += LightBarSpacing)
                {
                    GameObject fixture = Place(bar, "Ceiling Light Bar", new Vector3(x, 4.3f, 4.7f), root);
                    foreach (Renderer r in fixture.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                    SpotLight(root, "Ceiling Fill", new Vector3(x, 6.5f, 0.5f), new Vector3(x, 0f, 0.2f), fill, look.BarFill, 12f, 112f);
                    PointLight(root, "Ceiling Bar Glow", new Vector3(x, 3.8f, 4.4f), fill, 1.6f, 4.5f);
                }
            }

            // Two ENV_LaserGate_12x4 gates (yaw 90, across the width) and the two buff terminals before them.
            // Pylon colliders go into the NavMesh bake; the beam barrier is added after the bake (see Finish).
            void BuildZoneGates()
            {
                var root = new GameObject("Zone Gates").transform;
                GameObject gateModel = Load(Env + "ENV_LaserGate_12x4.fbx");
                GameObject terminalModel = Load(Env + "ENV_BuffTerminal_1x2.fbx");
                for (int i = 0; i < GateXs.Length; i++)
                {
                    float x = GateXs[i];
                    GameObject gate = Place(gateModel, $"Laser Gate {i + 1}", new Vector3(x, 0f, 0f), root, 90f);
                    Transform beams = FindChild(gate.transform, "BarrierBeams");
                    if (beams == null) throw new System.InvalidOperationException("ENV_LaserGate_12x4 has no BarrierBeams child");
                    foreach (float z in new[] { -5.55f, 5.55f })
                        Barrier(gate.transform, "Gate Pylon", new Vector3(x, 1.7f, z), new Vector3(0.9f, 3.4f, 0.9f));
                    var light = new GameObject("Gate Light");
                    light.transform.SetParent(gate.transform);
                    light.transform.position = new Vector3(x - 0.8f, 2f, 0f);
                    Light l = light.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = Warning;
                    l.intensity = 3f;
                    l.range = 7f;
                    l.shadows = LightShadows.None;
                    gates.Add(new GateParts { X = x, Root = gate, Beams = beams.gameObject, Light = l });

                    GameObject terminal = PlaceProp(terminalModel, $"Buff Terminal {i + 1}", TerminalPositions[i], root, 180f);
                    terminals.Add(terminal);
                }
            }

            public void AddRain(Color color)
            {
                rain = true;
                rainColor = color;
            }

            readonly List<Vector3> explosives = new List<Vector3>();
            readonly List<Vector3> memories = new List<Vector3>();
            GameObject hackRoot, hackNode;

            /// <summary>COMBAT's ExplosiveNode canisters, placed after the NavMesh bake.</summary>
            public void AddExplosives(params (float x, float z)[] spots)
            {
                foreach (var (x, z) in spots) explosives.Add(new Vector3(x, 0f, z));
            }

            public void AddMemory(float x, float z) => memories.Add(new Vector3(x, 0f, z));

            /// <summary>Zone 2 "Hold the Ring" Sync Breach: data node (baked as cover) and its glowing ring.</summary>
            public void AddHackZone()
            {
                hackRoot = new GameObject("Sync Breach Ring");
                hackRoot.transform.position = HackRingCentre;
                hackNode = PlaceProp(Load(Env + "ENV_DataPillar_1x1x3.fbx"), "Breach Data Node", new Vector3(HackRingCentre.x, 0f, 4.9f), hackRoot.transform, CyanPillarYaw);
                Material ring = TransparentGlow("M_BreachRing", new Color(0.25f, 0.95f, 1f, 0.22f), new Color(0.2f, 0.9f, 1f) * 1.4f);
                Material fill = TransparentGlow("M_BreachFill", new Color(0.35f, 1f, 1f, 0.4f), new Color(0.3f, 1f, 1f) * 2.2f);
                Disc(hackRoot.transform, "Ring Floor", HackRingRadius * 2f, 0.012f, ring);
                Disc(hackRoot.transform, "Breach Progress Disc", 0.01f, 0.02f, fill);
                var edge = new GameObject("Ring Edge").AddComponent<LineRenderer>();
                edge.transform.SetParent(hackRoot.transform, false);
                edge.useWorldSpace = false;
                edge.loop = true;
                edge.positionCount = 72;
                for (int i = 0; i < 72; i++)
                {
                    float a = i * Mathf.PI * 2f / 72f;
                    edge.SetPosition(i, new Vector3(Mathf.Cos(a) * HackRingRadius, 0.04f, Mathf.Sin(a) * HackRingRadius));
                }
                edge.widthMultiplier = 0.09f;
                edge.sharedMaterial = TransparentGlow("M_BreachEdge", new Color(0.4f, 1f, 1f, 0.95f), new Color(0.3f, 1f, 1f) * 3f);
                edge.shadowCastingMode = ShadowCastingMode.Off;
                var beam = new GameObject("Partner Breach Beam").AddComponent<LineRenderer>();
                beam.transform.SetParent(hackRoot.transform, false);
                beam.positionCount = 2;
                beam.widthMultiplier = 0.06f;
                beam.sharedMaterial = edge.sharedMaterial;
                beam.shadowCastingMode = ShadowCastingMode.Off;
                PointLight(hackRoot.transform, "Ring Light", HackRingCentre + new Vector3(0f, 1.4f, -0.5f), new Color(0.3f, 0.95f, 1f), 3f, 6f);
            }

            static void Disc(Transform parent, string name, float diameter, float height, Material material)
            {
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = name;
                Object.DestroyImmediate(disc.GetComponent<Collider>());
                disc.transform.SetParent(parent, false);
                disc.transform.localPosition = new Vector3(0f, height, 0f);
                disc.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
                var r = disc.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            void FinishHazards(Transform player, Transform partner, EncounterDirector encounter, List<EncounterDirector.Pocket> pockets,
                List<ZoneDirector.Zone> zones, int sectorNumber)
            {
                var hazards = new GameObject("Hazards").transform;
                GameObject nodePrefab = Load("Assets/Prefabs/Combat/ExplosiveNode.prefab");
                Health playerHealth = player.GetComponent<Health>();
                foreach (Vector3 spot in explosives)
                {
                    GameObject node = Place(nodePrefab, "ExplosiveNode", spot, hazards);
                    var so = new SerializedObject(node.GetComponent<TheBond.Combat.ExplosiveNode>());
                    so.FindProperty("player").objectReferenceValue = playerHealth;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                if (hackRoot != null)
                {
                    int pocketIndex = pockets.FindIndex(p => p.name == BreachPocket);
                    var hack = hackRoot.AddComponent<HackZone>();
                    hack.Configure(player, partner, hackNode.transform, HackRingRadius, encounter, pocketIndex,
                        hackRoot.transform.Find("Breach Progress Disc"), hackRoot.GetComponentsInChildren<LineRenderer>()[1],
                        hackRoot.GetComponentInChildren<Light>());
                    zones[1].breach = hack;
                }

                var memoryRoot = new GameObject("Memory Nodes").transform;
                Material shard = SceneMaterial("M_MemoryShard", new Color(1f, 0.9f, 0.75f), new Color(1f, 0.78f, 0.5f) * 2.4f, 0.8f);
                for (int i = 0; i < memories.Count && i < CampaignScript.MemoryCount(sectorNumber); i++)
                {
                    var node = new GameObject($"Memory Node {i + 1}");
                    node.transform.SetParent(memoryRoot);
                    node.transform.position = memories[i];
                    var crystal = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    crystal.name = "Memory Shard";
                    Object.DestroyImmediate(crystal.GetComponent<Collider>());
                    crystal.transform.SetParent(node.transform, false);
                    crystal.transform.localPosition = new Vector3(0f, 1f, 0f);
                    crystal.transform.localScale = new Vector3(0.3f, 0.45f, 0.3f);
                    crystal.transform.localRotation = Quaternion.Euler(0f, 0f, 18f);
                    crystal.GetComponent<MeshRenderer>().sharedMaterial = shard;
                    var glowObject = new GameObject("Memory Glow");
                    glowObject.transform.SetParent(node.transform, false);
                    glowObject.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                    Light glow = glowObject.AddComponent<Light>();
                    glow.type = LightType.Point;
                    glow.color = new Color(1f, 0.8f, 0.55f);
                    glow.intensity = 2f;
                    glow.range = 3.5f;
                    glow.shadows = LightShadows.None;
                    node.AddComponent<MemoryNode>().Configure(player, sectorNumber, i, glow);
                }
            }

            public void Finish(string sceneName, int sectorNumber, string bossName, PocketSpec[] pockets)
            {
                BakeNavMesh(floor, sceneName);
                // Closed gates: a solid beam barrier plus a carving NavMesh obstacle, both switched off when the zone clears.
                var gateBarriers = new List<(BoxCollider barrier, NavMeshObstacle obstacle)>();
                foreach (GateParts gate in gates)
                {
                    var block = new GameObject("Beam Barrier");
                    block.transform.SetParent(gate.Root.transform);
                    block.transform.SetPositionAndRotation(new Vector3(gate.X, 2f, 0f), Quaternion.identity);
                    var box = block.AddComponent<BoxCollider>();
                    box.size = new Vector3(0.5f, 4f, ZNorth - ZSouth);
                    var obstacle = block.AddComponent<NavMeshObstacle>();
                    obstacle.shape = NavMeshObstacleShape.Box;
                    obstacle.size = box.size;
                    obstacle.carving = true;
                    obstacle.carveOnlyStationary = false;
                    gateBarriers.Add((box, obstacle));
                }

                GameObject player = Place(Load("Assets/Prefabs/Player/Player.prefab"), "Player", PlayerSpawn, null);
                GameObject partner = Place(Load("Assets/Prefabs/Partner/DigitalPartner.prefab"), "DigitalPartner", PlayerSpawn + new Vector3(-1.5f, 0f, -1f), null);
                partner.GetComponent<PartnerFollower>().SetFollowTarget(player.transform);

                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.farClipPlane = 400f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = look.Shadow;
                cameraObject.AddComponent<AudioListener>();
                ConfigureCameraData(camera);
                AddVolume(look);
                var rig = cameraObject.AddComponent<TopDownCameraRig>();
                rig.Target = player.transform;
                rig.SnapToTarget();
                player.GetComponent<PlayerMotor>().CameraTransform = cameraObject.transform;
                player.GetComponent<PlayerAim>().AimCamera = camera;
                if (rain) Rain(cameraObject.transform, player.transform.position, rainColor);

                var enemyRoot = new GameObject("Enemies");
                var enemyHealth = new List<Health>();
                var zoneEnemies = new[] { new List<Health>(), new List<Health>(), new List<Health>() };
                Health bossHealth = null;
                Behaviour bossMarker = null, bossPursuer = null;
                var encounterPockets = new List<EncounterDirector.Pocket>();
                foreach (PocketSpec spec in pockets)
                {
                    var pocket = new EncounterDirector.Pocket { name = spec.Name, triggerX = spec.TriggerX };
                    var health = new List<Health>();
                    var behaviours = new List<Behaviour>();
                    foreach (Spawn spawn in spec.Spawns)
                    {
                        string prefabName = PrefabName(spawn.Kind);
                        GameObject enemy = Place(Load(EnemyFolder + prefabName + ".prefab"), prefabName, spawn.Position, enemyRoot.transform, -90f);
                        Health h = enemy.GetComponent<Health>();
                        bool physical = h.Domain == DamageDomain.Physical;
                        var pursuer = enemy.GetComponent<EnemyPursuer>();
                        pursuer.SetTarget(physical ? player.transform : partner.transform);
                        behaviours.Add(pursuer);
                        if (enemy.TryGetComponent(out EnemyRangedAttack ranged)) behaviours.Add(ranged);
                        if (enemy.TryGetComponent(out EnemyContactAttack contact)) behaviours.Add(contact);
                        if (enemy.TryGetComponent(out EnemyDisruptor disruptor)) behaviours.Add(disruptor);
                        if (enemy.TryGetComponent(out EnemyRadialBurst burst)) behaviours.Add(burst);
                        if ((spawn.Kind == Kind.Boss || spawn.Kind == Kind.DigitalBoss) && enemy.TryGetComponent(out EnemyBoss boss))
                        {
                            var so = new SerializedObject(boss);
                            so.FindProperty("bossDisplayName").stringValue = bossName;
                            so.ApplyModifiedPropertiesWithoutUndo();
                            bossHealth = h;
                            bossMarker = boss;
                            bossPursuer = pursuer;
                        }
                        health.Add(h);
                        enemyHealth.Add(h);
                        zoneEnemies[spec.Zone].Add(h);
                    }
                    pocket.enemies = health.ToArray();
                    pocket.behaviours = behaviours.ToArray();
                    encounterPockets.Add(pocket);
                }

                var flow = new GameObject("Arena Flow").AddComponent<ArenaFlow>();
                flow.Configure(player.GetComponent<Health>(), enemyHealth.ToArray());
                flow.ConfigureSector(sectorTitle, nextScene, finalSector);
                flow.ConfigureNarrative(sectorNumber, "FirstArena");
                flow.gameObject.AddComponent<EncounterDirector>().Configure(player.transform, encounterPockets);

                var zones = new List<ZoneDirector.Zone>();
                string[] zoneNames = { "Breach", "Escalation", "Boss Climax" };
                for (int z = 0; z < 3; z++)
                {
                    var zone = new ZoneDirector.Zone { name = zoneNames[z], enemies = zoneEnemies[z].ToArray() };
                    if (z < gates.Count)
                    {
                        zone.gateX = gates[z].X;
                        zone.beams = gates[z].Beams;
                        zone.barrier = gateBarriers[z].barrier;
                        zone.obstacle = gateBarriers[z].obstacle;
                        zone.gateLight = gates[z].Light;
                        zone.terminal = MakeTerminal(terminals[z], player.transform);
                    }
                    zones.Add(zone);
                }
                FinishHazards(player.transform, partner.transform, flow.GetComponent<EncounterDirector>(), encounterPockets, zones, sectorNumber);
                flow.gameObject.AddComponent<ZoneDirector>().Configure(player.transform, zones, bossHealth, bossMarker, bossPursuer, bossName);
                flow.gameObject.AddComponent<HazardFeedback>();
                flow.gameObject.AddComponent<BondSynergy>().Configure(player.GetComponent<PlayerStats>(), player.GetComponent<PlayerBondSync>(),
                    player.GetComponent<Health>(), partner.GetComponent<PartnerAutoAttack>(), partner.GetComponentInChildren<PartnerBondTether>(true));
                flow.gameObject.AddComponent<ArenaAudio>().Configure(flow);
                var hud = flow.gameObject.AddComponent<ArenaHud>();
                hud.Configure(flow);
                hud.ConfigureCardArt(LoadCardArt());
                EditorSceneManager.SaveScene(scene, GameSceneFolder + sceneName + ".unity");
                AssetDatabase.SaveAssets();
                Debug.Log($"[ArenaSceneBuilder] Built {sceneName}: " + Roster(pockets));
            }

            static BuffTerminal MakeTerminal(GameObject instance, Transform player)
            {
                var lit = new List<Renderer>();
                foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    string n = r.name.ToLowerInvariant();
                    if ((n.Contains("screen") && !n.Contains("frame")) || n.Contains("light")) lit.Add(r);
                }
                var glow = new GameObject("Terminal Ready Light");
                glow.transform.SetParent(instance.transform);
                glow.transform.position = instance.transform.position + new Vector3(0f, 1.7f, -0.9f);
                Light l = glow.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.4f, 0.95f, 1f);
                l.intensity = 3.5f;
                l.range = 5f;
                l.shadows = LightShadows.None;
                var terminal = instance.AddComponent<BuffTerminal>();
                terminal.Configure(player, lit.ToArray(), l);
                return terminal;
            }

            static ArenaHud.CardArt[] LoadCardArt()
            {
                var art = new List<ArenaHud.CardArt>();
                foreach (StatusEffect effect in PlayerStatusPresets.Catalog)
                {
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/CardArt/Card_" + effect.Id + ".png");
                    if (sprite == null) throw new System.InvalidOperationException("Missing card sprite for " + effect.Id);
                    art.Add(new ArenaHud.CardArt { id = effect.Id, sprite = sprite });
                }
                return art.ToArray();
            }

            static string Roster(PocketSpec[] pockets)
            {
                var counts = new Dictionary<Kind, int>();
                foreach (PocketSpec p in pockets)
                    foreach (Spawn s in p.Spawns)
                        counts[s.Kind] = counts.TryGetValue(s.Kind, out int c) ? c + 1 : 1;
                int Get(Kind k) => counts.TryGetValue(k, out int v) ? v : 0;
                return $"{Get(Kind.Physical)} physical + {Get(Kind.Ranged)} ranged + {Get(Kind.Heavy)} heavy + {Get(Kind.Boss)} boss + {Get(Kind.Digital)} digital + {Get(Kind.Fast)} fast + {Get(Kind.Disruptor)} disruptor + {Get(Kind.DigitalBoss)} digital boss in {pockets.Length} pockets.";
            }

            static string PrefabName(Kind kind) => kind switch
            {
                Kind.Physical => "PhysicalEnemy",
                Kind.Ranged => "RangedPhysicalEnemy",
                Kind.Digital => "DigitalEnemy",
                Kind.Heavy => "HeavyEnforcerEnemy",
                Kind.Disruptor => "DigitalDisruptorEnemy",
                Kind.Boss => "SectorBossEnemy",
                Kind.DigitalBoss => "DigitalBossEnemy",
                _ => "FastDigitalEnemy",
            };

            // The corridor's outer skin drops away below the parapet: dark cladding with lit bands.
            static void BuildFacade(Transform parent, SectorLook look, Color band)
            {
                var facade = new GameObject("Outer Facade").transform;
                facade.SetParent(parent);
                Material slab = SceneMaterial("M_FacadeSlab", new Color(0.05f, 0.05f, 0.06f), Color.black, 0.55f);
                Material lit = SceneMaterial("M_FacadeBand_" + ColorUtility.ToHtmlStringRGB(band), band * 0.25f, band * 2.2f, 0.6f);
                float length = X1 - X0 + 4f, centre = (X0 + X1) / 2f;
                Slab(facade, "Facade South", new Vector3(centre, -20.2f, ZSouth - 0.75f), new Vector3(length, 40f, 1.2f), slab);
                Slab(facade, "Facade West", new Vector3(X0 - 0.8f, -20.2f, 0f), new Vector3(1.2f, 40f, ZNorth - ZSouth + 2f), slab);
                foreach (float y in new[] { -1.6f, -5.2f, -9.4f, -14f })
                    Slab(facade, "Facade Light Band", new Vector3(centre, y, ZSouth - 1.38f), new Vector3(length, 0.12f, 0.06f), lit);
                Slab(facade, "Walkway Underside", new Vector3(centre, -0.6f, 0f), new Vector3(length, 0.8f, ZNorth - ZSouth + 1.4f), slab);
            }
        }

        // ---------------------------------------------------------------- Helpers
        static void BakeNavMesh(GameObject floor, string sceneName)
        {
            // Bakes over every collider in the scene so far (floor, shell barriers, cover); actors come later.
            var surface = floor.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~0;
            surface.BuildNavMesh();
            string path = GameSceneFolder + sceneName + "NavMesh.asset";
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData, path);
        }

        static void NoGlassShadow(GameObject instance)
        {
            // Glass stays out of the shadow map so the low sun streams through the window bays.
            foreach (Renderer r in instance.GetComponentsInChildren<Renderer>())
                if (r.name.ToLowerInvariant().Contains("glass"))
                    r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>
        /// Megacity towers below the walkway. From the 45 degree orthographic camera the window bays look down onto
        /// the city, so each tower's crown is set to land in the window band for a player level with it.
        /// </summary>
        static void Towers(Transform parent, GameObject model, float modelHeight, int seed, float[] rows, float fromX, float toX, float spacing,
            float minScale, float maxScale, float maxTilt)
        {
            var rng = new System.Random(seed);
            foreach (float row in rows)
            {
                float x = fromX + (float)rng.NextDouble() * spacing;
                while (x < toX)
                {
                    float z = row + ((float)rng.NextDouble() - 0.5f) * 5f;
                    float scale = Mathf.Lerp(minScale, maxScale, (float)rng.NextDouble());
                    float top = WindowBandY(z, 4.6f) + Mathf.Lerp(-3f, 5f, (float)rng.NextDouble());
                    float yaw = (float)rng.NextDouble() * 360f;
                    GameObject tower = Place(model, "City Tower", new Vector3(x, top - modelHeight * scale, z), parent, yaw);
                    tower.transform.localScale = Vector3.one * scale;
                    if (maxTilt > 0f)
                        tower.transform.rotation = Quaternion.Euler(((float)rng.NextDouble() - 0.5f) * maxTilt, 0f, ((float)rng.NextDouble() - 0.5f) * maxTilt) * tower.transform.rotation;
                    x += spacing * Mathf.Lerp(0.75f, 1.25f, (float)rng.NextDouble());
                }
            }
        }

        static void Overpass(Transform parent, float z, float y, float fromX, float toX, float scale)
        {
            GameObject model = Load(Env + "ENV_OverheadBridge_6x2.fbx");
            float step = 6f * scale;
            for (float x = fromX; x < toX; x += step)
            {
                GameObject span = Place(model, "Overpass Span", new Vector3(x + step / 2f, y, z), parent);
                span.transform.localScale = Vector3.one * scale;
            }
        }

        static void Billboard(Transform parent, Vector3 position, float yaw, float scale, Material screen)
        {
            GameObject sign = Place(Load(Env + "ENV_HoloBillboard_4x2.fbx"), "Holo Billboard", position, parent, yaw);
            sign.transform.localScale = Vector3.one * scale;
            foreach (Renderer r in sign.GetComponentsInChildren<Renderer>())
                if (r.name == "Billboard screen") r.sharedMaterial = screen;
        }

        static Material BillboardMaterial(string name, Color tint)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            var source = AssetDatabase.LoadAssetAtPath<Material>(Env + "Materials/13 Holo billboard.mat");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                EnsureMaterialFolder();
                material = new Material(source);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.CopyPropertiesFromMaterial(source);
            material.SetColor("_BaseColor", tint);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", tint * SignEmission);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Rain(Transform camera, Vector3 target, Color color)
        {
            // Lightweight stretched-streak rain that follows the camera (world-space particles, world-down velocity).
            var go = new GameObject("Rain");
            go.transform.SetParent(camera, false);
            go.transform.position = target + new Vector3(0f, 11f, 0f);
            go.transform.rotation = Quaternion.identity;
            var ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = 0.55f;
            main.startSpeed = 0f;
            main.startSize = 0.035f;
            main.startColor = color;
            main.maxParticles = 1400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 1400f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(34f, 0.5f, 34f);
            ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-2.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-24f);
            velocity.z = new ParticleSystem.MinMaxCurve(-1.2f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.022f;
            renderer.lengthScale = 1f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = RainMaterial(color);
        }

        static Material RainMaterial(Color color)
        {
            string path = MaterialFolder + "/M_RainStreak.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                EnsureMaterialFolder();
                material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            // Transparent, additive streaks.
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 2f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.One);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void EnsureMaterialFolder()
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Scenes/Game", "Materials");
        }

        static Material SceneMaterial(string name, Color baseColor, Color emission, float smoothness)
        {
            EnsureMaterialFolder();
            string path = MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", baseColor);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0.4f);
            if (emission.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Slab(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent);
            go.transform.position = position;
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Directional(string name, Color color, float intensity, Quaternion rotation, bool shadows)
        {
            var go = new GameObject(name);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.7f;
            go.transform.rotation = rotation;
        }

        static VolumeProfile BuildVolumeProfile(SectorLook look)
        {
            // Reuse the saved profile (keeps its GUID) and overwrite its settings on every rebuild.
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(look.ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, look.ProfilePath);
            }

            var bloom = Override<Bloom>(profile);
            // Tight, clamped bloom: only real emitters glow, so light never bleeds over characters or floors.
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.3f);
            bloom.scatter.Override(0.45f);
            bloom.clamp.Override(8f);
            bloom.highQualityFiltering.Override(true);
            bloom.tint.Override(look.BloomTint);

            Override<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);

            var vignette = Override<Vignette>(profile);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(look.Shadow);

            // Removed: chromatic aberration softens edges.
            Disable<ChromaticAberration>(profile);

            var color = Override<ColorAdjustments>(profile);
            color.contrast.Override(24f);
            color.saturation.Override(look.Saturation);
            color.postExposure.Override(look.Exposure);
            color.colorFilter.Override(look.ColorFilter);

            // Removed: SplitToning and LiftGammaGain lifted the blacks into a global veil. Grain, depth of field and
            // motion blur are pinned off so nothing from the project's default volume can soften the image.
            Disable<SplitToning>(profile);
            Disable<LiftGammaGain>(profile);
            Disable<ShadowsMidtonesHighlights>(profile);
            Override<FilmGrain>(profile).intensity.Override(0f);
            Override<DepthOfField>(profile).mode.Override(DepthOfFieldMode.Off);
            Override<MotionBlur>(profile).intensity.Override(0f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        static void Disable<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component)) component.active = false;
        }

        static T Override<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>();
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            component.active = true;
            return component;
        }

        static void SpotLight(Transform parent, string name, Vector3 position, Vector3 target, Color color, float intensity, float range, float angle)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
            Light l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.55f;
            l.shadows = LightShadows.None;
        }

        static void PointLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.position = position;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            // Local colour accents stay tight so overlapping pools don't flatten the floor.
            l.intensity = intensity * AccentIntensityScale;
            l.range = range * AccentRangeScale;
            l.shadows = LightShadows.None;
        }

        static GameObject Load(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new System.InvalidOperationException("Missing prefab: " + path);
            return prefab;
        }

        static GameObject Place(GameObject prefab, string name, Vector3 position, Transform parent, float yaw = 0f)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = name;
            // Keep the prefab root's own import rotation (the Blender 4.3 props carry an axis-correction root).
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation);
            if (parent != null) instance.transform.SetParent(parent, true);
            return instance;
        }

        static GameObject PlaceProp(GameObject prefab, string name, Vector3 position, Transform parent, float yaw = 0f)
        {
            GameObject instance = Place(prefab, name, Vector3.zero, null);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new System.InvalidOperationException("Prop has no renderers: " + name);
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
            // Bounds are in world space with the root at the origin; convert them to the root's local space.
            Transform root = instance.transform;
            Vector3 localSize = root.InverseTransformVector(bounds.size);
            var collider = instance.AddComponent<BoxCollider>();
            collider.center = root.InverseTransformPoint(bounds.center);
            collider.size = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation);
            instance.transform.SetParent(parent, true);
            return instance;
        }

        static Material TransparentGlow(string name, Color baseColor, Color emission)
        {
            EnsureMaterialFolder();
            string path = MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", new Color(Mathf.Min(1f, emission.r), Mathf.Min(1f, emission.g), Mathf.Min(1f, emission.b), baseColor.a));
            EditorUtility.SetDirty(material);
            return material;
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        static void Barrier(Transform parent, string name, Vector3 position, Vector3 size)
        {
            var wall = new GameObject(name);
            wall.transform.SetParent(parent);
            wall.transform.position = position;
            var collider = wall.AddComponent<BoxCollider>();
            collider.size = size;
        }
    }
}
