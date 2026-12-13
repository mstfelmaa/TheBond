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
    /// Builds the main menu and the five sectors. Each sector is a distinct floor plan high on a megastructure (rooms on
    /// the 2 m grid, progressing along +X) in three zones (Breach, Escalation, Boss climax) split by 12 m laser gates:
    /// window bays on the northernmost (+Z) edges look down onto a hazy megacity, every other edge is a low glass parapet
    /// so nothing tall ever hides the player from the 45 degree camera, optional side treasure rooms hold a LootCache and
    /// an elite guard, and a baked NavMeshSurface lets NavMeshAgent enemies path around cover. Enemies sit in pockets
    /// that wake up as the player advances (EncounterDirector).
    /// </summary>
    public static class ArenaSceneBuilder
    {
        const string GameSceneFolder = "Assets/Scenes/Game/";
        const string MaterialFolder = "Assets/Scenes/Game/Materials";
        const string Env = "Assets/Models/Environment/";
        const string EnemyFolder = "Assets/Prefabs/Enemies/";
        const string HazardFolder = "Assets/Prefabs/Combat/Hazards/";
        const string Cover = "HazardDestructibleCover", FloorPad = "HazardFloorPad", Laser = "HazardSweepingLaser", Slider = "HazardSlidingBarrier";

        sealed class HazardSpot
        {
            public string Prefab;
            public Vector3 Position;
            public float Yaw, Length, StartDelay;
            public bool Timed;
        }

        /// <summary>Build Settings order: 0 MainMenu, 1 StartCorridor (the quiet room before Sector 01), 2-6 the sectors.</summary>
        public static readonly string[] SceneOrder = { "MainMenu", "StartCorridor", "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        // Ceiling light bars every 11 m along the tall north edges, with downward fill spots over every room.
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
            BuildStartCorridor();
            BuildFirstArena();
            BuildSecondArena();
            BuildThirdArena();
            BuildFourthArena();
            BuildFifthArena();
            RegisterBuildScenes();
            Debug.Log("[ArenaSceneBuilder] Built MainMenu, StartCorridor and the five sectors and registered them in Build Settings.");
        }

        /// <summary>Rebuilds only MainMenu and StartCorridor and re-registers Build Settings (the sector scenes are untouched).</summary>
        [MenuItem("TheBond/Integration/Build Main Menu + Start Corridor")]
        public static void BuildMenuAndStartCorridor()
        {
            BuildMainMenu();
            BuildStartCorridor();
            RegisterBuildScenes();
            Debug.Log("[ArenaSceneBuilder] Built MainMenu and StartCorridor and registered Build Settings.");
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

        enum Kind { Physical, Ranged, Digital, Fast, Heavy, Disruptor, Boss, DigitalBoss, Twin, Missile }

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
        /// <summary>The second boss of a twin pair (the sector's twin prefab).</summary>
        static Spawn T(float x, float z) => new Spawn(Kind.Twin, x, z);
        /// <summary>COMBAT's four-legged homing Missile Mech (physical), zone 2 / zone 3 pockets of Sectors 02-05.</summary>
        static Spawn M(float x, float z) => new Spawn(Kind.Missile, x, z);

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

        // ---------------------------------------------------------------- Sector 01: Golden haze colonnade boulevard
        [MenuItem("TheBond/Integration/Build Arena/01 First Arena")]
        public static void BuildFirstArena()
        {
            // A 12 m colonnade boulevard (zone 1), then two 16 m wide plazas that open toward the camera (zones 2 and 3),
            // with a north treasure room off the first plaza.
            var layout = new Layout { Style = "Colonnade Boulevard" }
                .Room(-10, -6, 30, 6)      // boulevard + gate 1 neck
                .Room(30, -10, 58, 6)      // plaza 1 (16 m)
                .Room(56, -6, 64, 6)       // gate 2 neck
                .Room(64, -10, 92, 6)      // plaza 2 (16 m), boss
                .Room(34, 6, 38, 8)        // treasure door
                .Room(30, 8, 42, 18)       // north treasure room
                .Gate(28f, 0f).Gate(62f, 0f)
                .TreasureRoom("North Treasure Room", new Vector3(36f, 0f, 15.5f), new Vector3(32.5f, 0f, 11.5f), 31f);
            var arena = new ArenaBuild("SECTOR 01 // GOLDEN HAZE BOULEVARD", "SecondArena", false, GoldenHaze, BurntAmber, HazeGold, layout,
                (x, z) => (x % 8 == 0 && z == 2) || (x == 36 && z >= 10) || (z == -8 && x % 6 == 0));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // The colonnade: data pillars march down the north side of the boulevard, low barricades and crates on the south.
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (float x in new[] { -4f, 3f, 10f, 17f, 31.5f, 43.5f, 55f, 67f, 79f, 89f })
            {
                float z = x > 30f && x < 58f ? 4.6f : 4.9f;
                PlaceProp(pillar, "Colonnade Pillar", new Vector3(x, 0f, z), d, CyanPillarYaw);
                PointLight(l, "Colonnade Glow", new Vector3(x, 2.4f, z - 0.9f), HazeGold, 1.8f, 4.2f);
            }
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (-1.5f, 1.5f, 70f), (8f, -2f, 15f), (14f, 2.6f, -20f), (21f, -1f, 25f),
                         (36f, -3f, 20f), (40f, 1.6f, -15f), (44f, -6.5f, 75f), (52f, -2.4f, 30f),
                         (70f, -3f, 15f), (72f, 2.4f, -20f), (78f, -7.4f, 80f), (86f, -1.5f, 75f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 24f), (-7.4f, 5.15f, -12f), (6f, -5f, 18f), (15f, -5f, 18f), (24f, -5f, -22f),
                         (33f, -9f, 15f), (55f, -9f, 28f), (66f, -9f, 15f), (90f, -9f, 28f), (90.4f, 4.6f, -16f), (31f, 16.8f, 20f), (41f, 16.8f, -15f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(90.6f, 0f, -7f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(90.6f, 0f, -8.05f), d, 90f);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(91.3f, 0f, 3.4f), d, -90f);

            for (float x = -6f; x <= 88f; x += 8f)
                PointLight(l, "Window Sun Pool", new Vector3(x, 3f, 5f), HazeGold, 2.6f, 7.5f);
            for (float x = 34f; x <= 88f; x += 10f)
                if (x < 56f || x > 64f) PointLight(l, "Plaza Rim Glow", new Vector3(x, 0.6f, -9.5f), BurntAmber, 1.3f, 4f);
            for (float x = -6f; x <= 28f; x += 12f)
                PointLight(l, "Parapet Rim Glow", new Vector3(x, 0.6f, -5.5f), BurntAmber, 1.3f, 4f);
            PointLight(l, "Terminal Glow", new Vector3(90.8f, 1.3f, 3.4f), SoftCyan, 1.4f, 3f);

            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            Towers(b, towerA, 32f, 11, new[] { 26f, 38f, 52f, 68f }, -6f, 170f, 11f, 1.3f, 2.1f, 5f);
            Overpass(b, 23f, WindowBandY(23f, 5.2f), -10f, 180f, 3.5f);
            Overpass(b, 44f, WindowBandY(44f, 4.2f), -4f, 190f, 4.5f);

            arena.AddExplosives((12f, -4.6f), (13f, -4.2f), (40f, -8.4f), (48f, 2f), (70f, -8.4f), (80f, 3.5f));
            arena.AddMemory(12f, -4.4f);
            arena.AddMemory(50f, -8f);
            // Interactive hazards: destructible cover seals the treasure door (shoot it open), shock pads in both plazas.
            arena.AddHazard(Cover, 35f, 7f).AddHazard(Cover, 37f, 7f);
            arena.AddHazard(FloorPad, 44f, -8f).AddHazard(FloorPad, 74f, 2f, startDelay: 1.2f).AddHazard(FloorPad, 86f, -2f, startDelay: 2.4f);
            arena.Finish("FirstArena", 1, "DUNE-WORM", "BossSandWorm", new[]
            {
                // Zone 1 (Breach): exactly 3 PhysicalEnemy + 3 DigitalEnemy across the sector (COMBAT's FirstArena test).
                new PocketSpec("Breach A", float.NegativeInfinity, 0, D(2f, 3f), D(3f, -2.5f), D(5f, 1f), P(6.5f, -3.6f)),
                new PocketSpec("Breach B", 10f, 0, P(16f, 2.8f), F(18.5f, 0f), R(21f, -3.2f)),
                new PocketSpec("Escalation", 30f, 1, P(38f, -4f), R(44f, 2f), H(46f, -6f), X(50f, -3f), F(54f, 0f)),
                new PocketSpec("Boss Climax", 66f, 2, B(80f, -2f), R(74f, -7f), F(76f, 3f), R(86f, -6f)),
            });
        }

        // ---------------------------------------------------------------- Sector 02: Neon magenta split lanes
        [MenuItem("TheBond/Integration/Build Arena/02 Second Arena")]
        public static void BuildSecondArena()
        {
            // Twin flanking lanes either side of a divider bulkhead (zone 1), a zigzag gallery (zone 2) with a north treasure
            // room, and a boss hall broken by two bulkhead islands.
            var layout = new Layout { Style = "Split Lanes / Zigzag" }
                .Room(-10, -6, 12, 6)      // entry
                .Room(12, 2, 26, 6)        // north lane
                .Room(12, -6, 26, -2)      // south lane
                .Bulkhead(12, -2, 26, 2)
                .Room(26, -6, 34, 6)       // gate 1 neck
                .Room(34, -6, 44, 2)       // zigzag a
                .Room(40, -2, 52, 6)       // zigzag b
                .Room(48, -6, 58, 2)       // zigzag c
                .Room(56, -6, 64, 6)       // gate 2 neck
                .Room(44, 6, 48, 8)        // treasure door
                .Room(40, 8, 52, 16)       // north treasure room
                .Room(64, -8, 92, -2).Room(64, 2, 92, 8)                       // boss hall south and north strips
                .Room(64, -2, 72, 2).Room(78, -2, 84, 2).Room(88, -2, 92, 2)   // and the gaps between the islands
                .Bulkhead(72, -2, 78, 2).Bulkhead(84, -2, 88, 2)
                .Gate(32f, 0f).Gate(62f, 0f)
                .TreasureRoom("North Treasure Room", new Vector3(46f, 0f, 13.5f), new Vector3(42.5f, 0f, 10.5f), 41f);
            var arena = new ArenaBuild("SECTOR 02 // NEON MAGENTA SPLIT", "ThirdArena", false, NeonPassage, NeonMagenta, new Color(1f, 0.82f, 0.95f), layout,
                (x, z) => (x % 8 == 0 && (z == 0 || z == 4)) || (z == -4 && x % 8 == 4));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (0f, -0.5f, 80f), (8f, 2.5f, -15f), (17f, 5.3f, 4f), (21f, -5.3f, -4f),
                         (30f, 2f, -15f), (37f, -2f, 10f), (45f, 2.4f, -25f), (53f, -3f, 85f),
                         (68f, 5f, -15f), (69f, -5f, 20f), (82f, 5.4f, 10f), (90f, -5f, 80f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (var (x, z) in new[] { (14.5f, 5.05f), (15.55f, 5.05f), (36f, -5.05f), (50.5f, 5.05f), (51.55f, 5.05f), (80f, -7.05f) })
                PlaceProp(rack, "Server Rack", new Vector3(x, 0f, z), d);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            int n = 0;
            foreach (var (x, z) in new[] { (6f, 4.9f), (24f, 4.9f), (42f, 4.9f), (70f, 6.9f), (86f, 6.9f) })
            {
                bool cyan = n++ % 2 == 0;
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, z), d, cyan ? CyanPillarYaw : PurplePillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, z - 0.8f), cyan ? NeonCyan : NeonMagenta, 1.6f, 3.5f);
            }
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, -4.8f, 21f), (-7.3f, -5.1f, -14f), (24f, -5f, 27f), (57f, -5f, -20f), (90f, 6.7f, -20f), (41f, 15f, 30f), (51f, 15f, -18f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(91.3f, 0f, 3.4f), d, -90f);

            // Neon both sides of the divider: magenta down the north lane, cyan down the south lane, alternating elsewhere.
            for (float x = 13f; x <= 25f; x += 4f)
            {
                PointLight(l, "Magenta Lane Pool", new Vector3(x, 1.3f, 4f), NeonMagenta, 3f, 5f);
                PointLight(l, "Cyan Lane Pool", new Vector3(x, 1.3f, -4f), NeonCyan, 3f, 5f);
            }
            n = 0;
            foreach (var (x, z) in new[] { (-6f, 3.6f), (0f, -3.6f), (6f, 3.6f), (30f, -3.6f), (38f, -3.6f), (46f, 3.6f), (54f, -3.6f), (60f, 3.6f),
                         (66f, 5.6f), (72f, -5.6f), (78f, 5.6f), (84f, -5.6f), (90f, 5.6f) })
            {
                bool magenta = n++ % 2 == 0;
                PointLight(l, magenta ? "Magenta Pool" : "Cyan Pool", new Vector3(x, 1.3f, z), magenta ? NeonMagenta : NeonCyan, 3.4f, 6f);
            }

            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 22, new[] { 24f, 36f, 50f, 66f }, -6f, 170f, 10f, 1.2f, 1.9f, 0f);
            Material magentaAd = BillboardMaterial("M_Billboard_Magenta", NeonMagenta);
            Material cyanAd = BillboardMaterial("M_Billboard_Cyan", NeonCyan);
            n = 0;
            for (float x = 4f; x <= 160f; x += 13f)
            {
                bool magenta = n++ % 2 == 0;
                float z = magenta ? 19f : 23f;
                Billboard(b, new Vector3(x, WindowBandY(z, 3.2f), z), 205f, magenta ? 2.4f : 2.8f, magenta ? magentaAd : cyanAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(z, 4.6f), z - 2f), magenta ? NeonMagenta : NeonCyan, 6f, 14f);
            }
            Overpass(b, 18f, WindowBandY(18f, 3.6f), -12f, 180f, 1.6f);
            Overpass(b, 30f, WindowBandY(30f, 5f), -8f, 190f, 3f);

            arena.AddExplosives((10f, -4.6f), (11f, -4.2f), (23.5f, 5.4f), (14f, -5.4f), (38f, -5f), (50f, 4.6f), (70f, -6.6f), (86f, 6.4f));
            arena.AddMemory(24f, -4.4f);
            arena.AddMemory(66f, -6f);
            // A timed laser fence cuts across both lanes (dash through it); cover plugs the boss hall's middle shortcut.
            arena.AddHazard(Laser, 19f, -5.6f, length: 11.2f, timed: true);
            arena.AddHazard(Cover, 81f, -1f, 90f).AddHazard(Cover, 81f, 1f, 90f);
            // Electric floor gauntlet across both lanes, the zigzag and the boss hall entry (staggered phases).
            arena.AddHazard(FloorPad, 19f, 3.5f).AddHazard(FloorPad, 24f, -3.5f, startDelay: 0.8f)
                .AddHazard(FloorPad, 42f, -4f, startDelay: 1.6f).AddHazard(FloorPad, 68f, 5f, startDelay: 2.4f);
            arena.Finish("SecondArena", 2, "ARACHNE-02", "BossCyberSpider", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, P(4f, -3f), D(3f, 3f), R(8.5f, 1.8f)),
                new PocketSpec("Breach B", 10f, 0, P(16f, 4f), D(18f, -4f), F(22f, 4f)),
                new PocketSpec("Escalation", 34f, 1, R(38f, -4f), H(42f, 0f), X(46f, 2f), P(50f, -4f), F(52f, 0f)),
                new PocketSpec("Escalation B", 46f, 1, P(54f, -4f), F(57f, 0f), M(60f, -3f)),
                new PocketSpec("Boss Climax", 66f, 2, B(80f, 5f), M(74f, 5f), D(75f, -5f), F(86f, -5f)),
            });
        }

        // ---------------------------------------------------------------- Sector 03: Crimson reactor chamber
        [MenuItem("TheBond/Integration/Build Arena/03 Third Arena")]
        public static void BuildThirdArena()
        {
            // Narrow reactor bridges in and out of a wide 22 x 22 m central reactor chamber packed with explosive nodes,
            // with a side treasure vault off its north wall.
            var layout = new Layout { Style = "Reactor Bridges / Central Chamber" }
                .Room(-10, -6, 2, 6)       // entry platform
                .Room(2, -4, 16, 2)        // reactor bridge 1 (6 m)
                .Room(16, -6, 24, 6)       // gate 1 neck
                .Room(24, -12, 46, 10)     // central reactor chamber (22 x 22)
                .Room(32, 10, 36, 12)      // vault door
                .Room(28, 12, 40, 20)      // side treasure vault
                .Room(46, -2, 56, 4)       // reactor bridge 2 (6 m)
                .Room(56, -6, 64, 6)       // gate 2 neck
                .Room(64, -8, 92, 8)       // boss platform
                .Gate(22f, 0f).Gate(62f, 0f)
                .TreasureRoom("Reactor Treasure Vault", new Vector3(34f, 0f, 17.5f), new Vector3(30.5f, 0f, 14.5f), 29f);
            var arena = new ArenaBuild("SECTOR 03 // CRIMSON REACTOR CHAMBER", "FourthArena", false, CrimsonReactor, Warning, new Color(1f, 0.82f, 0.7f), layout,
                (x, z) => (x >= 4 && x <= 16 && z == 0) || (x >= 48 && x <= 56 && z == 2) || (x >= 26 && x <= 46 && (x + z) % 8 == 0));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // The reactor core: a ring of coolant pillars round the chamber centre.
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (var (x, z) in new[] { (35f, 5f), (30f, -1f), (40f, -1f), (35f, -7f), (5f, 4.9f), (69f, 6.9f), (82f, 6.9f) })
            {
                PlaceProp(pillar, "Coolant Pillar", new Vector3(x, 0f, z), d, CyanPillarYaw);
                PointLight(l, "Coolant Glow", new Vector3(x, 2.2f, z - 0.8f), Amber, 1.4f, 3.2f);
            }
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (0f, 1f, 70f), (20f, -2.6f, 10f), (27f, 5f, 20f), (43f, 5f, -20f), (27f, -8f, -20f),
                         (43f, -9f, 20f), (35f, -10.5f, 90f), (59f, -2.5f, 10f), (70f, -3f, 15f), (76f, 3f, -20f), (86f, 0.5f, 80f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 20f), (-7.4f, -5f, -15f), (25f, 9f, 10f), (45f, -11f, -20f), (64.6f, -7f, 30f),
                         (90f, 6.6f, 18f), (90.3f, -6.8f, -25f), (29f, 19f, 25f), (39f, 19f, -18f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (var (x, z) in new[] { (25.5f, 9.05f), (26.55f, 9.05f), (75f, 7.05f), (76.05f, 7.05f) })
                PlaceProp(rack, "Reactor Control Rack", new Vector3(x, 0f, z), d);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(91.3f, 0f, 3.4f), d, -90f);

            // Rotating-alarm feel: alternating red / amber pools round the chamber and along both bridges.
            int n = 0;
            foreach (var (x, z) in new[] { (-6f, 5f), (6f, 1.5f), (12f, -3.5f), (20f, 5f), (26f, 9f), (32f, 9f), (38f, 9f), (44f, 9f),
                         (26f, -11f), (35f, -11f), (44f, -11f), (50f, 3.5f), (60f, 5f), (68f, 7f), (76f, 7f), (84f, 7f), (90f, 7f) })
            {
                bool red = n++ % 2 == 0;
                PointLight(l, red ? "Alarm Light (Red)" : "Alarm Light (Amber)", new Vector3(x, 2.9f, z), red ? Warning : Amber, 2.2f, 5.5f);
            }
            PointLight(l, "Reactor Core Glow", new Vector3(35f, 1.2f, -1f), new Color(1f, 0.35f, 0.12f), 6f, 9f);
            for (float x = 66f; x <= 90f; x += 8f)
                PointLight(l, "Reactor Floor Glow", new Vector3(x, 0.5f, -7.4f), new Color(1f, 0.35f, 0.12f), 1.6f, 4.2f);

            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            Towers(b, towerA, 32f, 44, new[] { 26f, 38f, 52f, 68f }, -6f, 170f, 11f, 1.2f, 2f, 3f);
            Material redAd = BillboardMaterial("M_Billboard_Red", new Color(1f, 0.2f, 0.12f));
            for (float x = 12f; x <= 160f; x += 26f)
            {
                Billboard(b, new Vector3(x, WindowBandY(23f, 3.2f), 23f), 205f, 2.6f, redAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(23f, 4.6f), 21f), Warning, 5f, 13f);
            }
            Overpass(b, 28f, WindowBandY(28f, 4.8f), -8f, 190f, 3.5f);

            // Densest trap field: the chamber is packed, the bridges carry a pair each.
            arena.AddExplosives((10f, -3.2f), (12f, 1.2f),
                (28f, -9f), (29.2f, -9.6f), (30f, 6f), (36f, -4f), (36f, 2.4f), (40f, -8f), (41f, 7f), (43f, -2f), (27f, 2f), (33f, -10.6f),
                (51f, 3f), (70f, -6.5f), (76f, 6.5f), (86f, -6.5f), (88f, 5f));
            arena.AddMemory(38f, -10.4f);
            // Crusher barriers sweep both reactor bridges; shock pads sit between the chamber's canisters.
            arena.AddHazard(Slider, 6f, -1f, 90f).AddHazard(Slider, 49f, 1f, 90f);
            arena.AddHazard(FloorPad, 32f, -4f).AddHazard(FloorPad, 40f, 2f, startDelay: 1.6f)
                .AddHazard(FloorPad, 14f, -1f, startDelay: 0.8f)    // reactor bridge 1, past the crusher
                .AddHazard(FloorPad, 28f, -3f, startDelay: 2.4f)    // reactor plaza entry
                .AddHazard(FloorPad, 37f, -1f, startDelay: 3.2f);   // plaza centre
            arena.Finish("ThirdArena", 3, "TWIN VANGUARD", "BossDuoPhysical", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, P(-2f, -3f), P(0f, 3f), D(-1f, 0f), R(6f, -1f)),
                new PocketSpec("Breach B", 6f, 0, H(19f, 1f), F(18f, -4f), R(20.5f, 4f)),
                new PocketSpec("Escalation", 24f, 1, H(30f, -6f), R(34f, 6f), X(38f, -8f), P(40f, 4f), F(42f, -2f)),
                new PocketSpec("Escalation B", 36f, 1, P(44f, 8f), M(50f, 1.5f), H(54f, 1f)),
                new PocketSpec("Boss Climax", 66f, 2, B(78f, -4f), T(82f, 4f), M(73f, -6f), P(75f, 6f), H(84f, -4f)),
            });
        }

        // ---------------------------------------------------------------- Sector 04: Obsidian data vault hub
        [MenuItem("TheBond/Integration/Build Arena/04 Fourth Arena")]
        public static void BuildFourthArena()
        {
            // A cross-shaped server hall: a 24 x 20 m hub with treasure wings north and south, then the vault boss hall.
            var layout = new Layout { Style = "Cross Hub Server Hall" }
                .Room(-10, -6, 28, 6)      // entry gallery + gate 1 neck
                .Room(28, -10, 52, 10)     // central hub (24 x 20)
                .Room(38, 10, 42, 12)      // north wing door
                .Room(34, 12, 46, 20)      // north treasure wing
                .Room(38, -12, 42, -10)    // south wing door
                .Room(34, -20, 46, -12)    // south treasure wing
                .Room(52, -6, 64, 6)       // east arm + gate 2 neck
                .Room(64, -8, 92, 8)       // vault boss hall
                .Gate(26f, 0f).Gate(60f, 0f)
                .TreasureRoom("North Treasure Wing", new Vector3(40f, 0f, 17.5f), new Vector3(36.5f, 0f, 14.5f), 33f)
                .TreasureRoom("South Treasure Wing", new Vector3(40f, 0f, -17.5f), new Vector3(43.5f, 0f, -14.5f), 33f);
            var arena = new ArenaBuild("SECTOR 04 // OBSIDIAN DATA VAULT", "FifthArena", false, ObsidianVault, VaultSilver, new Color(0.85f, 0.88f, 1f), layout,
                (x, z) => (z == 0 && x % 4 == 0) || (x == 40 && Mathf.Abs(z) >= 12) || (x >= 30 && x <= 52 && z % 8 == 4 && x % 6 == 0));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // Server rows down the hub's four quadrants and along the entry gallery's north wall.
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (var (x, z) in new[] { (11f, 5.05f), (12.05f, 5.05f), (13.1f, 5.05f), (14.15f, 5.05f),
                         (31f, 6f), (32.05f, 6f), (33.1f, 6f), (47f, 6f), (48.05f, 6f), (49.1f, 6f),
                         (31f, -6f), (32.05f, -6f), (33.1f, -6f), (47f, -6f), (48.05f, -6f), (49.1f, -6f),
                         (69f, 7.05f), (70.05f, 7.05f), (71.1f, 7.05f), (72.15f, 7.05f), (35f, 19f), (45f, 19f) })
                PlaceProp(rack, "Vault Server Rack", new Vector3(x, 0f, z), d);
            foreach (var (x, z) in new[] { (32f, 5f), (48f, 5f), (32f, -7f), (48f, -7f), (12.5f, 4.2f), (70.5f, 6.2f) })
                PointLight(l, "Server Row Glow", new Vector3(x, 1.6f, z), new Color(0.5f, 0.55f, 1f), 2f, 5f);
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (0f, -0.5f, 80f), (11f, 1.8f, -15f), (18f, -2.2f, 20f), (36f, 1.5f, -15f),
                         (44f, -1.5f, 15f), (40f, 3f, 90f), (56f, 2.4f, -20f), (68f, -2.5f, 15f), (70f, 2.4f, -20f), (86f, 0.5f, 80f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            int n = 0;
            foreach (var (x, z) in new[] { (6f, 4.9f), (29f, 9f), (51f, 9f), (66f, 6.9f), (80f, 6.9f) })
            {
                bool cyan = n++ % 2 == 0;
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, z), d, cyan ? CyanPillarYaw : PurplePillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, z - 0.8f), cyan ? NeonCyan : new Color(0.62f, 0.4f, 1f), 1.5f, 3.4f);
            }
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 15f), (-7.4f, -5f, -20f), (25f, -5f, 18f), (58f, -5f, -14f), (90f, 6.6f, 22f), (90.3f, -6.8f, -18f),
                         (35f, -19f, 20f), (45f, -13f, -25f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(91.3f, 0f, 3.4f), d, -90f);

            n = 0;
            foreach (var (x, z) in new[] { (-6f, 3.4f), (2f, -3.4f), (10f, 3.4f), (18f, -3.4f), (30f, 0f), (36f, -8f), (44f, 8f), (50f, 0f),
                         (40f, 16f), (40f, -16f), (58f, 3.4f), (68f, -5f), (76f, 5f), (84f, -5f), (90f, 5f) })
            {
                bool silver = n++ % 2 == 0;
                PointLight(l, silver ? "Silver Pool" : "Indigo Pool", new Vector3(x, 1.4f, z), silver ? new Color(0.8f, 0.85f, 1f) : new Color(0.45f, 0.35f, 1f), 2.6f, 6f);
            }

            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 55, new[] { 28f, 40f, 54f, 70f }, -6f, 170f, 10f, 1.2f, 2f, 0f);
            Material violetAd = BillboardMaterial("M_Billboard_Violet", new Color(0.6f, 0.45f, 1f));
            Material silverAd = BillboardMaterial("M_Billboard_Silver", new Color(0.8f, 0.86f, 1f));
            n = 0;
            for (float x = 6f; x <= 160f; x += 17f)
            {
                bool violet = n++ % 2 == 0;
                float z = violet ? 24f : 27f;
                Billboard(b, new Vector3(x, WindowBandY(z, 3.2f), z), 205f, 2.6f, violet ? violetAd : silverAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(z, 4.6f), z - 2f), violet ? new Color(0.6f, 0.45f, 1f) : new Color(0.8f, 0.86f, 1f), 5f, 13f);
            }
            Overpass(b, 26f, WindowBandY(26f, 4.4f), -10f, 190f, 2.5f);

            arena.AddExplosives((9f, -4.6f), (10f, -4.2f), (24f, -4.4f), (32f, 8.4f), (48f, -8.4f), (50f, 8.4f), (75f, 6.5f), (81f, -6.5f));
            arena.AddMemory(19f, -4.4f);
            arena.AddMemory(30f, -8.4f);
            // A sweeping laser fans across the hub from the south wall; a crusher patrols the east arm.
            arena.AddHazard(Laser, 40f, -9f, length: 10f);
            arena.AddHazard(Slider, 55f, 0f, 90f);
            // Hub and north wing throat pads (the south throat is the sweeping laser's), plus the vault hall entry.
            arena.AddHazard(FloorPad, 30f, 4f).AddHazard(FloorPad, 42f, 1f, startDelay: 0.8f).AddHazard(FloorPad, 34f, -6f, startDelay: 1.6f)
                .AddHazard(FloorPad, 40f, 9f, startDelay: 2.4f).AddHazard(FloorPad, 68f, 3f, startDelay: 1.2f);
            arena.Finish("FourthArena", 4, "TITAN-MECH", "BossMecha", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, D(2f, 3f), D(3f, -2.5f), F(5f, 1f), P(7f, -3.5f)),
                new PocketSpec("Breach B", 8f, 0, D(15f, 2f), X(17f, -1f), F(20f, 3f), R(21f, -3f)),
                new PocketSpec("Escalation", 28f, 1, X(32f, -3f), D(36f, 6f), F(44f, -6f), H(46f, 3f), X(50f, 0f), M(50f, -5f)),
                new PocketSpec("Escalation B", 44f, 1, F(54f, -4f), D(56f, 3f), X(58f, 0f)),
                new PocketSpec("Boss Climax", 66f, 2, B(80f, 0f), D(73f, -5f), F(75f, 5f), X(84f, 4f), M(82f, -4f)),
            });
        }

        // ---------------------------------------------------------------- Sector 05: Rainy teal containment hall (final)
        [MenuItem("TheBond/Integration/Build Arena/05 Fifth Arena")]
        public static void BuildFifthArena()
        {
            // A short, exposed rainy bridge, an antechamber, then the wide octagonal Final Containment Hall (26 x 24 m)
            // framing the hero-lit containment capsule at its east end.
            var capsule = new Vector3(81f, 0f, 0.3f);
            var layout = new Layout { Style = "Rainy Bridge / Octagonal Containment Hall" }
                .Room(-10, -6, 4, 6)       // entry court
                .Room(4, -2, 20, 2)        // rainy entry bridge (4 m)
                .Room(20, -6, 28, 6)       // gate 1 neck
                .Room(28, -8, 50, 8)       // antechamber
                .Room(50, -6, 58, 6)       // gate 2 neck
                .Room(58, -8, 84, 8).Room(60, -10, 82, 10).Room(62, -12, 80, 12)   // octagonal containment hall
                .Gate(26f, 0f).Gate(56f, 0f);
            var arena = new ArenaBuild("SECTOR 05 // RAINY TEAL CONTAINMENT", "FirstArena", true, RainyTeal, DeepTeal, new Color(0.82f, 0.96f, 1f), layout,
                (x, z) => (x >= 6 && x <= 20 && z == 2) || (x >= 60 && ((x - 60) * (x - 60) + z * z) % 52 < 6) || (x % 6 == 2 && z == -4));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // The rescue objective: the 3.4 m capsule holding his physical body, framed by a barricade ring and
            // lit by a cold hero spot from the camera side so the glass, the body and the plinth all read.
            PlaceProp(Load(Env + "ENV_ContainmentCapsule.fbx"), "Containment Capsule (Rescue Objective)", capsule, d);
            SpotLight(l, "Capsule Hero Spot", capsule + new Vector3(-4.5f, 9f, -4.5f), capsule + new Vector3(0f, 1.4f, 0f), new Color(0.6f, 0.96f, 1f), 60f, 18f, 40f);
            SpotLight(l, "Capsule Rim Spot", capsule + new Vector3(2.5f, 7f, 3.5f), capsule + new Vector3(0f, 2f, 0f), new Color(0.35f, 0.85f, 1f), 26f, 12f, 34f);
            PointLight(l, "Capsule Glow", capsule + new Vector3(0f, 1.8f, -0.9f), Cyan, 4.5f, 6.5f);
            PointLight(l, "Capsule Under Glow", capsule + new Vector3(0f, 0.4f, -1.1f), Cyan, 3f, 3.5f);
            PointLight(l, "Capsule Crown Glow", capsule + new Vector3(0f, 3.8f, -0.4f), new Color(0.75f, 1f, 1f), 2.5f, 4f);

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            foreach (var (x, z, yaw) in new[] { (77.4f, -2.6f, 25f), (77.4f, 3.2f, -25f), (82.6f, -4f, -30f), (82.6f, 4.6f, 30f) })
                PlaceProp(barricade, "Barricade (Capsule Ring)", new Vector3(x, 0f, z), d, yaw);
            foreach (var (x, z, yaw) in new[] { (0f, 1f, 70f), (24f, 2.8f, -20f), (23.5f, -3.6f, 10f), (34f, 1.5f, 20f),
                         (40f, -4f, 80f), (46f, 4f, -15f), (64f, 6f, -20f), (64f, -6f, 15f), (70f, 0f, 90f) })
                PlaceProp(barricade, "Barricade", new Vector3(x, 0f, z), d, yaw);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (var (x, z) in new[] { (-4f, 4.9f), (32f, 6.9f), (46f, 6.9f), (65f, 10.9f), (77f, 10.9f) })
            {
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, z), d, CyanPillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, z - 0.8f), SoftCyan, 1.3f, 3.2f);
            }
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(82.6f, 0f, -7f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(74f, 0f, -11.05f), d);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 19f), (29f, -7f, 28f), (38f, 7f, -24f), (49f, -7f, 20f), (63f, 10.6f, -15f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Capsule Terminal", new Vector3(83.3f, 0f, -2.6f), d, -90f);
            PointLight(l, "Terminal Glow", new Vector3(82.8f, 1.3f, -2.6f), SoftCyan, 1.4f, 3f);

            int n = 0;
            foreach (var (x, z) in new[] { (-6f, 5.3f), (2f, -5.3f), (8f, 1.6f), (14f, -1.6f), (20f, 1.6f), (30f, 7.3f), (38f, -7.3f), (46f, 7.3f),
                         (60f, 7.3f), (64f, 11.3f), (72f, 11.3f), (64f, -11.3f), (72f, -11.3f) })
            {
                bool red = n++ % 2 == 0;
                PointLight(l, red ? "Warning Light (Red)" : "Warning Light (Amber)", new Vector3(x, 2.8f, z), red ? Warning : Amber, 1.5f, 4.5f);
            }
            for (float x = 6f; x <= 18f; x += 6f)
                PointLight(l, "Bridge Rim Glow", new Vector3(x, 0.6f, -1.6f), DeepTeal, 1.8f, 4f);

            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 33, new[] { 26f, 38f, 52f, 68f }, -6f, 170f, 10.5f, 1.2f, 2f, 0f);
            Material tealAd = BillboardMaterial("M_Billboard_Teal", new Color(0.2f, 0.95f, 1f));
            foreach (float x in new[] { 10f, 46f, 84f, 122f, 156f })
            {
                Billboard(b, new Vector3(x, WindowBandY(21f, 3.2f), 21f), 205f, 2.6f, tealAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(21f, 4.6f), 19f), NeonCyan, 6f, 14f);
            }
            Overpass(b, 34f, WindowBandY(34f, 4.8f), -8f, 190f, 3.5f);

            arena.AddRain(new Color(0.55f, 0.85f, 0.95f, 0.2f));
            arena.AddExplosives((2f, -4.6f), (3f, -4.2f), (30f, 6f), (36f, -6.4f), (46f, 6.4f), (64f, -9f), (70f, 9f), (76f, -10f));
            arena.AddMemory(32f, -6.4f);
            // A timed laser fence on the rainy bridge, shock pads at the hall's mouth; the replica guards the capsule.
            arena.AddHazard(Laser, 12f, -1.8f, length: 3.6f, timed: true);
            arena.AddHazard(FloorPad, 66f, -5f).AddHazard(FloorPad, 66f, 5f, startDelay: 1.4f)
                .AddHazard(FloorPad, 71f, -2.5f, startDelay: 0.7f).AddHazard(FloorPad, 71f, 2.5f, startDelay: 2.1f);   // around the capsule
            arena.Finish("FifthArena", 5, "MIRROR OPERATIVE", "BossReplica", new[]
            {
                new PocketSpec("Breach A", float.NegativeInfinity, 0, P(-2f, -3f), D(0f, 3f), F(2f, 0f)),
                new PocketSpec("Breach B", 2f, 0, R(14f, 0f), D(18f, -1f), P(22f, 2f)),
                new PocketSpec("Escalation", 28f, 1, H(34f, 2f), X(38f, -5f), R(44f, 5f), X(46f, -2f), F(48f, -5f)),
                new PocketSpec("Escalation B", 40f, 1, M(52f, -3f), X(53f, 3f), F(54f, 0f)),
                new PocketSpec("Boss Climax", 60f, 2, B(76f, 0f), R(68f, 6f), M(68f, -6f), X(76f, 8f), D(76f, -8f)),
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

        // ---------------------------------------------------------------- Start corridor: Awakening Chamber + entry corridor
        /// <summary>Operative spawn and partner spot in the Awakening Chamber.</summary>
        public static readonly Vector3 CorridorSpawn = new Vector3(-4f, 0f, 0f), CorridorPartnerSpawn = new Vector3(-5.5f, 0f, -1f);
        public const float CorridorEntryX = 25f, CorridorPortalX = 26.5f;

        [MenuItem("TheBond/Integration/Build Arena/00 Start Corridor")]
        public static void BuildStartCorridor()
        {
            // A calm 16 x 12 m chamber (x -10..6, z -6..6) with window bays to the north, then a corridor east to x = 28.
            // The 2 m floor grid makes the corridor floor 8 m (z -4..4); its pillar ribs frame a 6 m lane (z -3..3).
            var layout = new Layout { Style = "Awakening Chamber" }
                .Room(-10, -6, 6, 6)
                .Room(6, -4, 28, 4);
            var arena = new ArenaBuild("AWAKENING CHAMBER", "FirstArena", false, RainyTeal, DeepTeal, SoftCyan, layout, (x, z) => x <= 4 && (x + z) % 8 == 0);
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // Chamber: cyan / amber rim light only, no props in the way.
            foreach (var (x, z, color) in new[] { (-9f, 5f, SoftCyan), (5f, 5f, Amber), (-9f, -5f, Amber), (5f, -5f, SoftCyan) })
                PointLight(l, "Chamber Rim Glow", new Vector3(x, 0.8f, z), color, 1.6f, 5f);
            for (float x = -8f; x <= 4f; x += 6f)
                PointLight(l, "Window Glow", new Vector3(x, 3f, 5f), SoftCyan, 2.2f, 7f);

            // Corridor ribs: data pillars on both sides of a 6 m lane, a low cyan glow at each.
            GameObject pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            for (float x = 9f; x <= 24f; x += 5f)
                foreach (float z in new[] { -3.4f, 3.4f })
                {
                    PlaceProp(pillar, "Corridor Rib", new Vector3(x, 0f, z), d, z > 0f ? CyanPillarYaw : PurplePillarYaw);
                    PointLight(l, "Rib Glow", new Vector3(x, 0.5f, z * 0.8f), SoftCyan, 0.9f, 3f);
                }
            // Floor guide lights: emissive light bars set into the floor down the middle of the corridor.
            GameObject bar = Load(Env + "ENV_CeilingLightBar_6x1.fbx");
            for (float x = 9.5f; x <= 21.5f; x += 6f)
            {
                GameObject guide = Place(bar, "Floor Guide Light", new Vector3(x, 0.02f, 0f), d);
                guide.transform.localScale = new Vector3(0.8f, 0.3f, 0.25f);
                foreach (Renderer r in guide.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                PointLight(l, "Guide Glow", new Vector3(x, 0.3f, 0f), NeonCyan, 1.2f, 3.5f);
            }

            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            Towers(b, towerA, 32f, 21, new[] { 26f, 38f, 52f }, -20f, 60f, 11f, 1.3f, 2.1f, 5f);
            Overpass(b, 30f, WindowBandY(30f, 4.6f), -30f, 60f, 3.5f);
            arena.FinishStartCorridor("StartCorridor", CorridorSpawn, CorridorPartnerSpawn, CorridorEntryX, CorridorPortalX, "FirstArena");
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

        /// <summary>
        /// A sector floor plan: walkable rooms (metre rectangles on the 2 m grid), the two 12 m laser gates (centre x / z),
        /// the east security-door wall and the optional side treasure rooms. Progress always runs along +X.
        /// </summary>
        sealed class Layout
        {
            public readonly List<RectInt> Rooms = new List<RectInt>();
            public readonly List<Vector2> Gates = new List<Vector2>();
            public readonly List<Treasure> TreasureRooms = new List<Treasure>();
            public readonly List<RectInt> Bulkheads = new List<RectInt>();
            public string Style = "";

            /// <summary>Adds a walkable room from (x0, z0) to (x1, z1) in metres; all four must be even.</summary>
            public Layout Room(int x0, int z0, int x1, int z1)
            {
                if (x0 % 2 != 0 || z0 % 2 != 0 || x1 % 2 != 0 || z1 % 2 != 0 || x1 <= x0 || z1 <= z0)
                    throw new System.ArgumentException($"Room ({x0},{z0})-({x1},{z1}) must be even-aligned and non-empty");
                Rooms.Add(new RectInt(x0, z0, x1 - x0, z1 - z0));
                return this;
            }

            public Layout Gate(float x, float z) { Gates.Add(new Vector2(x, z)); return this; }

            /// <summary>A solid divider block standing in a hole of the plan (visual only; the hole itself is not walkable).</summary>
            public Layout Bulkhead(int x0, int z0, int x1, int z1) { Bulkheads.Add(new RectInt(x0, z0, x1 - x0, z1 - z0)); return this; }

            /// <summary>A side treasure room: LootCache at <paramref name="cache"/>, an elite guard at <paramref name="guard"/> that wakes
            /// once the player passes <paramref name="triggerX"/>. Optional: neither gates nor the sector clear wait for it.</summary>
            public Layout TreasureRoom(string name, Vector3 cache, Vector3 guard, float triggerX)
            {
                TreasureRooms.Add(new Treasure { Name = name, Cache = cache, Guard = guard, TriggerX = triggerX });
                return this;
            }

            HashSet<Vector2Int> cells;
            public HashSet<Vector2Int> Cells
            {
                get
                {
                    if (cells != null) return cells;
                    cells = new HashSet<Vector2Int>();
                    foreach (RectInt r in Rooms)
                        for (int x = r.xMin; x < r.xMax; x += 2)
                            for (int z = r.yMin; z < r.yMax; z += 2)
                                cells.Add(new Vector2Int(Mathf.FloorToInt(x / 2f), Mathf.FloorToInt(z / 2f)));
                    return cells;
                }
            }

            public bool Walkable(int cx, int cz) => Cells.Contains(new Vector2Int(cx, cz));
            public bool WalkableAt(float x, float z) => Walkable(Mathf.FloorToInt(x / 2f), Mathf.FloorToInt(z / 2f));
            public float MinX { get { float m = float.MaxValue; foreach (RectInt r in Rooms) m = Mathf.Min(m, r.xMin); return m; } }
            public float MaxX { get { float m = float.MinValue; foreach (RectInt r in Rooms) m = Mathf.Max(m, r.xMax); return m; } }
            public float MinZ { get { float m = float.MaxValue; foreach (RectInt r in Rooms) m = Mathf.Min(m, r.yMin); return m; } }
            public float MaxZ { get { float m = float.MinValue; foreach (RectInt r in Rooms) m = Mathf.Max(m, r.yMax); return m; } }
        }

        sealed class Treasure
        {
            public string Name;
            public Vector3 Cache, Guard;
            public float TriggerX;
        }

        sealed class ArenaBuild
        {
            readonly Scene scene;
            readonly string sectorTitle;
            readonly string nextScene;
            readonly bool finalSector;
            readonly SectorLook look;
            readonly Layout layout;
            readonly GameObject floor;
            readonly Transform shellRoot;
            Color rainColor;
            bool rain;
            public readonly Transform Dressing;
            public readonly Transform Lights;
            public readonly Transform Backdrop;
            readonly List<GateParts> gates = new List<GateParts>();
            readonly List<GameObject> terminals = new List<GameObject>();

            sealed class GateParts
            {
                public float X, Z;
                public GameObject Root, Beams;
                public Light Light;
            }

            public ArenaBuild(string sectorTitle, string nextScene, bool finalSector, SectorLook look, Color facadeBand, Color barLight,
                Layout layout, System.Func<int, int, bool> detailTile)
            {
                this.look = look;
                this.sectorTitle = sectorTitle;
                this.nextScene = nextScene;
                this.finalSector = finalSector;
                this.layout = layout;
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                ApplyLighting(look);

                // Floor: wet concrete tiles on the 2 m grid over one box collider per room (the NavMesh bakes on them).
                floor = new GameObject("Arena Floor");
                var ground = new GameObject("Ground Colliders").transform;
                ground.SetParent(floor.transform);
                int roomIndex = 0;
                foreach (RectInt r in layout.Rooms)
                {
                    var box = new GameObject($"Room {++roomIndex} Ground").AddComponent<BoxCollider>();
                    box.transform.SetParent(ground);
                    box.center = new Vector3(r.center.x, -0.1f, r.center.y);
                    box.size = new Vector3(r.width, 0.2f, r.height);
                }
                GameObject floorModel = Load(Env + "ENV_Floor_2x2.fbx");
                GameObject detailModel = Load(Env + "ENV_FloorDetail_2x2.fbx");
                foreach (Vector2Int c in layout.Cells)
                {
                    int x = c.x * 2 + 2, z = c.y * 2 + 2;   // a tile's root is its max corner: it covers [root-2, root]
                    bool detail = detailTile(x, z);
                    Place(detail ? detailModel : floorModel, detail ? "Floor Detail" : "Floor", new Vector3(x, 0f, z), floor.transform);
                }

                var shell = new GameObject("Arena Shell").transform;
                shellRoot = shell;
                BuildEdges(shell);
                BuildBulkheads(shell, facadeBand);
                BuildFacade(shell, facadeBand);

                Dressing = new GameObject("Set Dressing").transform;
                Lights = new GameObject("Accent Lights").transform;
                Backdrop = new GameObject("Megacity Backdrop").transform;
                BuildCeilingLights(barLight);
                BuildZoneGates();
            }

            bool NothingNorth(int cx, int cz) { for (int z = cz + 1; z <= cz + 40; z++) if (layout.Walkable(cx, z)) return false; return true; }
            bool NothingSouth(int cx, int cz) { for (int z = cz - 1; z >= cz - 40; z--) if (layout.Walkable(cx, z)) return false; return true; }
            bool NothingWest(int cx, int cz) { for (int x = cx - 1; x >= cx - 60; x--) if (layout.Walkable(x, cz)) return false; return true; }

            // Every plan edge gets a piece and an invisible barrier. Only the northernmost (+Z) edges are tall (window bays,
            // 2 m wall panels where a 4 m bay does not fit), the east end of the sector is the security-door wall, and every
            // other edge is a 0.9 m glass parapet, so nothing tall ever stands between the 45 degree camera and the player.
            void BuildEdges(Transform shell)
            {
                GameObject window = Load(Env + "ENV_WindowWall_4x4.fbx");
                GameObject wall = Load(Env + "ENV_Wall_2x3.fbx");
                GameObject door = Load(Env + "ENV_SecurityDoor_2x3.fbx");
                GameObject parapet = Load(Env + "ENV_GlassParapet_2x1.fbx");
                int endCx = Mathf.RoundToInt(layout.MaxX / 2f) - 1;
                var tallNorth = new SortedSet<(int z, int x)>();
                var barriers = new List<(Vector3 from, Vector3 to, float height, Vector3 offset, float thickness)>();
                foreach (Vector2Int c in layout.Cells)
                {
                    float x = c.x * 2f, z = c.y * 2f;
                    if (!layout.Walkable(c.x, c.y + 1))
                    {
                        if (NothingNorth(c.x, c.y)) tallNorth.Add((c.y, c.x));
                        else NoGlassShadow(Place(parapet, "Glass Parapet", new Vector3(x, 0f, z + 2f), shell, 180f));
                        barriers.Add((new Vector3(x, 0f, z + 2f), new Vector3(x + 2f, 0f, z + 2f), NothingNorth(c.x, c.y) ? 4f : 3f, new Vector3(0f, 0f, 0.25f), 0.5f));
                    }
                    if (!layout.Walkable(c.x, c.y - 1))
                    {
                        NoGlassShadow(Place(parapet, "Glass Parapet", new Vector3(x + 2f, 0f, z), shell));
                        barriers.Add((new Vector3(x, 0f, z), new Vector3(x + 2f, 0f, z), 3f, new Vector3(0f, 0f, -0.1f), 0.3f));
                    }
                    if (!layout.Walkable(c.x - 1, c.y))
                    {
                        NoGlassShadow(Place(parapet, "Glass Parapet", new Vector3(x, 0f, z), shell, 90f));
                        barriers.Add((new Vector3(x, 0f, z), new Vector3(x, 0f, z + 2f), 3f, new Vector3(-0.1f, 0f, 0f), 0.3f));
                    }
                    if (!layout.Walkable(c.x + 1, c.y))
                    {
                        if (c.x == endCx)
                        {
                            bool isDoor = Mathf.Approximately(z, 0f);
                            Place(isDoor ? door : wall, isDoor ? "East Security Door" : "East Wall", new Vector3(x + 2f, 0f, z), shell, 90f);
                        }
                        else NoGlassShadow(Place(parapet, "Glass Parapet", new Vector3(x + 2f, 0f, z + 2f), shell, 270f));
                        barriers.Add((new Vector3(x + 2f, 0f, z), new Vector3(x + 2f, 0f, z + 2f), 3f, Vector3.zero, 0.3f));
                    }
                }
                // Tall north runs: 4 m window bays, a 2 m wall panel for an odd tail.
                var runs = new List<(int z, int x0, int x1)>();
                foreach (var (cz, cx) in tallNorth)
                {
                    if (runs.Count > 0 && runs[runs.Count - 1].z == cz && runs[runs.Count - 1].x1 == cx) runs[runs.Count - 1] = (cz, runs[runs.Count - 1].x0, cx + 1);
                    else runs.Add((cz, cx, cx + 1));
                }
                foreach (var (cz, cx0, cx1) in runs)
                {
                    float zEdge = cz * 2f + 2f;
                    int cx = cx0;
                    for (; cx + 2 <= cx1; cx += 2) NoGlassShadow(Place(window, "Window Bay", new Vector3(cx * 2f, 0f, zEdge), shell, 180f));
                    if (cx < cx1) Place(wall, "North Wall Panel", new Vector3(cx * 2f, 0f, zEdge), shell, 180f);
                }
                foreach (var (from, to, height, offset, thickness) in barriers)
                {
                    Vector3 mid = (from + to) / 2f + offset + Vector3.up * height / 2f;
                    bool alongX = Mathf.Abs(to.x - from.x) > 0.01f;
                    Barrier(shell, "Edge Barrier", mid, alongX ? new Vector3(2.2f, height, thickness) : new Vector3(thickness, height, 2.2f));
                }
                PointLight(shell, "Security Door Glow", new Vector3(layout.MaxX - 0.8f, 2.4f, 1f), Amber, 1.8f, 4f);
            }

            // Divider bulkheads: dark armoured blocks with a lit band, filling holes in the plan (the edges around them are parapets).
            void BuildBulkheads(Transform shell, Color key)
            {
                if (layout.Bulkheads.Count == 0) return;
                Material armour = SceneMaterial("M_BulkheadArmour", new Color(0.07f, 0.07f, 0.085f), Color.black, 0.55f);
                Material band = SceneMaterial("M_BulkheadBand_" + ColorUtility.ToHtmlStringRGB(key), key * 0.25f, key * 2.4f, 0.6f);
                foreach (RectInt r in layout.Bulkheads)
                {
                    Slab(shell, "Divider Bulkhead", new Vector3(r.center.x, 0.6f, r.center.y), new Vector3(r.width - 0.3f, 1.2f, r.height - 0.3f), armour);
                    Slab(shell, "Divider Bulkhead Band", new Vector3(r.center.x, 1.22f, r.center.y), new Vector3(r.width - 0.5f, 0.05f, r.height - 0.5f), band);
                }
            }

            // ENV_CeilingLightBar_6x1 fixtures hung along the tall north edges, and downward fill spots on a grid over every room.
            void BuildCeilingLights(Color tint)
            {
                var root = new GameObject("Ceiling Lights").transform;
                GameObject bar = Load(Env + "ENV_CeilingLightBar_6x1.fbx");
                Color fill = Color.Lerp(Color.white, tint, 0.35f);
                var spots = new List<Vector2>();
                foreach (RectInt r in layout.Rooms)
                {
                    int nx = Mathf.Max(1, Mathf.RoundToInt(r.width / LightBarSpacing));
                    int nz = Mathf.Max(1, Mathf.RoundToInt(r.height / 9f));
                    for (int i = 0; i < nx; i++)
                        for (int j = 0; j < nz; j++)
                        {
                            var p = new Vector2(r.xMin + r.width * (i + 0.5f) / nx, r.yMin + r.height * (j + 0.5f) / nz);
                            if (spots.Exists(s => (s - p).sqrMagnitude < 36f)) continue;
                            spots.Add(p);
                            SpotLight(root, "Ceiling Fill", new Vector3(p.x, 6.5f, p.y + 0.3f), new Vector3(p.x, 0f, p.y), fill, look.BarFill, 12f, 112f);
                        }
                    // A light bar along the room's north edge where that edge is tall.
                    int cz = r.yMax / 2 - 1;
                    for (float x = r.xMin + 4f; x <= r.xMax - 3f; x += LightBarSpacing)
                    {
                        int cx = Mathf.FloorToInt(x / 2f);
                        if (layout.Walkable(cx, cz + 1) || !layout.Walkable(cx, cz)) continue;
                        GameObject fixture = Place(bar, "Ceiling Light Bar", new Vector3(x, 4.3f, r.yMax - 1.3f), root);
                        foreach (Renderer rr in fixture.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = ShadowCastingMode.Off;
                        PointLight(root, "Ceiling Bar Glow", new Vector3(x, 3.8f, r.yMax - 1.6f), fill, 1.6f, 4.5f);
                    }
                }
            }

            // Two ENV_LaserGate_12x4 gates (yaw 90, across a 12 m neck) and the two buff terminals just before them.
            // Pylon colliders go into the NavMesh bake; the beam barrier is added after the bake (see Finish).
            void BuildZoneGates()
            {
                var root = new GameObject("Zone Gates").transform;
                GameObject gateModel = Load(Env + "ENV_LaserGate_12x4.fbx");
                GameObject terminalModel = Load(Env + "ENV_BuffTerminal_1x2.fbx");
                for (int i = 0; i < layout.Gates.Count; i++)
                {
                    float x = layout.Gates[i].x, zc = layout.Gates[i].y;
                    GameObject gate = Place(gateModel, $"Laser Gate {i + 1}", new Vector3(x, 0f, zc), root, 90f);
                    Transform beams = FindChild(gate.transform, "BarrierBeams");
                    if (beams == null) throw new System.InvalidOperationException("ENV_LaserGate_12x4 has no BarrierBeams child");
                    foreach (float dz in new[] { -5.55f, 5.55f })
                        Barrier(gate.transform, "Gate Pylon", new Vector3(x, 1.7f, zc + dz), new Vector3(0.9f, 3.4f, 0.9f));
                    var light = new GameObject("Gate Light");
                    light.transform.SetParent(gate.transform);
                    light.transform.position = new Vector3(x - 0.8f, 2f, zc);
                    Light l = light.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = Warning;
                    l.intensity = 3f;
                    l.range = 7f;
                    l.shadows = LightShadows.None;
                    gates.Add(new GateParts { X = x, Z = zc, Root = gate, Beams = beams.gameObject, Light = l });

                    GameObject terminal = PlaceProp(terminalModel, $"Buff Terminal {i + 1}", new Vector3(x - 3.5f, 0f, zc + 4.55f), root, 180f);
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

            /// <summary>COMBAT's ExplosiveNode canisters, placed after the NavMesh bake.</summary>
            public void AddExplosives(params (float x, float z)[] spots)
            {
                foreach (var (x, z) in spots)
                {
                    if (!layout.WalkableAt(x, z)) throw new System.InvalidOperationException($"ExplosiveNode at ({x}, {z}) is off the floor plan");
                    explosives.Add(new Vector3(x, 0f, z));
                }
            }

            public void AddMemory(float x, float z) => memories.Add(new Vector3(x, 0f, z));

            readonly List<HazardSpot> hazardSpots = new List<HazardSpot>();

            /// <summary>COMBAT's interactive hazard prefabs, placed after the NavMesh bake (cover carves its own hole).</summary>
            public ArenaBuild AddHazard(string prefab, float x, float z, float yaw = 0f, float length = 0f, bool timed = false, float startDelay = 0f)
            {
                if (!layout.WalkableAt(x, z)) throw new System.InvalidOperationException($"{prefab} at ({x}, {z}) is off the floor plan");
                hazardSpots.Add(new HazardSpot { Prefab = prefab, Position = new Vector3(x, 0f, z), Yaw = yaw, Length = length, Timed = timed, StartDelay = startDelay });
                return this;
            }

            void FinishHazards(Transform player, int sectorNumber)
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

                var hazardRoot = new GameObject("Interactive Hazards").transform;
                foreach (HazardSpot spot in hazardSpots)
                {
                    GameObject hazard = Place(Load(HazardFolder + spot.Prefab + ".prefab"), spot.Prefab, spot.Position, hazardRoot, spot.Yaw);
                    if (hazard.TryGetComponent(out TheBond.Combat.Hazards.SweepingLaserHazard laser))
                    {
                        var so = new SerializedObject(laser);
                        if (spot.Length > 0f) so.FindProperty("length").floatValue = spot.Length;
                        so.FindProperty("mode").enumValueIndex = spot.Timed ? (int)TheBond.Combat.Hazards.SweepingLaserHazard.Mode.Timed : (int)TheBond.Combat.Hazards.SweepingLaserHazard.Mode.Sweep;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    if (spot.StartDelay > 0f && hazard.TryGetComponent(out TheBond.Combat.Hazards.FloorHazardPad pad))
                    {
                        var so = new SerializedObject(pad);
                        so.FindProperty("startDelay").floatValue = spot.StartDelay;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }

            // ---------------------------------------------------------- Sector themes (ART PR #70)
            /// <summary>Each sector's own floor / wall material pair and signature setpiece prop.</summary>
            internal static readonly string[] SignatureProps =
                { "ENV_S1_RuinedPillar", "ENV_S2_NeonKiosk", "ENV_S3_ReactorTank", "ENV_S4_ServerMonolith", "ENV_S5_CryoConsole" };
            const string ThemeFolder = Env + "SectorThemes/";
            const int PropsPerSector = 9;

            /// <summary>Retextures the floor tiles and the shell (walls, window bays, doors, parapet curbs, bulkheads,
            /// facade) with the sector's theme pair, then stands the sector's signature prop against the north and side
            /// walls of the main halls and every treasure room. Runs before the NavMesh bake so agents path around them.</summary>
            void ApplySectorTheme(int sector, PocketSpec[] pockets)
            {
                if (sector < 1 || sector > SignatureProps.Length) return;
                Material floorTheme = ThemeMaterial($"M_Theme_S{sector}_Floor");
                Material wallTheme = ThemeMaterial($"M_Theme_S{sector}_Wall");
                foreach (Renderer r in floor.GetComponentsInChildren<Renderer>(true))
                    Swap(r, m => m.name.StartsWith("01 ") ? floorTheme : null);
                foreach (Renderer r in shellRoot.GetComponentsInChildren<Renderer>(true))
                    Swap(r, m => m.name.StartsWith("01 ") || m.name == "M_BulkheadArmour" || m.name == "M_FacadeSlab"
                        || (r.name == "Parapet curb" && m.name.StartsWith("07 ")) || (r.name == "Wall panel") ? wallTheme : null);
                // The wide decor pieces claim their wall runs first; the signature props fill in around them.
                BuildKeepOut(pockets);
                PlaceSectorDecor(sector);
                PlaceSignatureProps(sector, pockets);
            }

            static Material ThemeMaterial(string name)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(ThemeFolder + "Materials/" + name + ".mat");
                if (material == null) throw new System.InvalidOperationException("Missing sector theme material: " + name);
                return material;
            }

            static void Swap(Renderer renderer, System.Func<Material, Material> pick)
            {
                Material[] mats = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Material next = pick(mats[i]);
                    if (next != null && next != mats[i]) { mats[i] = next; changed = true; }
                }
                if (changed) renderer.sharedMaterials = mats;
            }

            // PR #75 decor: one architectural piece per sector. Floor pieces stand against the far (north) or side walls with a
            // collider; hanging / overhead pieces mount on the north wall above head height with no collider at all.
            internal static readonly string[] DecorProps =
                { "ENV_S1_BrokenArch_8x4", "ENV_S2_NeonSignHanging_4x2", "ENV_S3_OverheadPipeRack_6x2", "ENV_S4_FloatingDataRings_3x3", "ENV_S5_RainCanopyGlass_6x3" };
            const string DecorFolder = Env + "SectorDecor/";
            //                                        S1 arch  S2 sign  S3 pipes  S4 rings  S5 canopy
            static readonly float[] DecorMount =     { 0f,     4.0f,    2.2f,     0f,       0f };
            static readonly bool[] DecorSolid =      { true,   false,   false,    true,     false };
            static readonly bool[] DecorNorthOnly =  { true,   true,    true,     false,    false };
            static readonly int[] DecorCount =       { 4,      6,       6,        5,        2 };

            List<(Vector2 at, float radius)> keepOut;
            readonly List<Vector2> placedProps = new List<Vector2>();

            void BuildKeepOut(PocketSpec[] pockets)
            {
                // Keep-out discs: spawns, hazards (sweep / rail reach), gates and terminals, treasure caches and guards.
                keepOut = new List<(Vector2 at, float radius)> { (new Vector2(PlayerSpawn.x, PlayerSpawn.z), 4.5f) };
                foreach (PocketSpec spec in pockets)
                    foreach (Spawn spawn in spec.Spawns)
                        keepOut.Add((new Vector2(spawn.Position.x, spawn.Position.z), spawn.Kind == Kind.Boss || spawn.Kind == Kind.Twin || spawn.Kind == Kind.DigitalBoss ? 4f : 2.2f));
                foreach (HazardSpot h in hazardSpots)
                    keepOut.Add((new Vector2(h.Position.x, h.Position.z), h.Prefab == Laser ? Mathf.Max(4f, h.Length * 0.5f + 1.5f) : h.Prefab == Slider ? 4.5f : 3f));
                foreach (GateParts g in gates) keepOut.Add((new Vector2(g.X, g.Z), 7f));
                foreach (GameObject t in terminals) keepOut.Add((new Vector2(t.transform.position.x, t.transform.position.z), 3f));
                foreach (Treasure t in layout.TreasureRooms)
                {
                    keepOut.Add((new Vector2(t.Cache.x, t.Cache.z), 2.6f));
                    keepOut.Add((new Vector2(t.Guard.x, t.Guard.z), 2.2f));
                }
                foreach (Vector3 e in explosives) keepOut.Add((new Vector2(e.x, e.z), 2f));
                foreach (Vector3 m in memories) keepOut.Add((new Vector2(m.x, m.z), 2f));
            }

            void PlaceSignatureProps(int sector, PocketSpec[] pockets)
            {
                GameObject model = Load(ThemeFolder + SignatureProps[sector - 1] + ".fbx");
                int count = PlaceWallPieces(model, SignatureProps[sector - 1], "Sector Signature Props", PropsPerSector, 0f, true, false, true);
                if (count < 4) throw new System.InvalidOperationException($"Sector {sector}: only {count} signature props fit");
            }

            void PlaceSectorDecor(int sector)
            {
                int i = sector - 1;
                GameObject model = Load(DecorFolder + DecorProps[i] + ".fbx");
                int count = PlaceWallPieces(model, DecorProps[i], "Sector Decor", DecorCount[i], DecorMount[i], DecorSolid[i], DecorNorthOnly[i], false);
                Debug.Log($"[ArenaSceneBuilder] Sector {sector}: {count} x {DecorProps[i]}");
                if (count < 2) throw new System.InvalidOperationException($"Sector {sector}: only {count} decor pieces fit");
            }

            /// <summary>Wall-hugging placement along north (+Z) and optionally west / east edges every 2 m. South edges stay empty
            /// so nothing stands between the 45 degree camera and the player; the wall must run on along the piece's width
            /// and the floor in front of floor-standing pieces must stay walkable for 5 m.</summary>
            int PlaceWallPieces(GameObject model, string name, string rootName, int max, float mount, bool solid, bool northOnly, bool treasureRooms)
            {
                var root = new GameObject(rootName).transform;
                Bounds size = PropBounds(model);
                float halfWidth = size.extents.x, halfDepth = Mathf.Max(size.extents.z, 0.3f);
                int alongCells = Mathf.Max(1, Mathf.CeilToInt((halfWidth - 1f) / 2f));
                Physics.SyncTransforms();
                var placedHere = new List<Vector2>();
                var rejectedBy = new Dictionary<string, int>();
                void Reject(string why) => rejectedBy[why] = rejectedBy.TryGetValue(why, out int n) ? n + 1 : 1;
                float spacing = Mathf.Max(7.5f, halfWidth * 2f + 3f);

                bool Clear(Vector2 p, float yaw)
                {
                    if (solid && treasureRooms)
                    {
                        foreach (var (at, r) in keepOut) if ((at - p).sqrMagnitude < (r + halfWidth) * (r + halfWidth)) { Reject($"keep-out {at}"); return false; }
                    }
                    else if (solid)
                    {
                        // Wide wall pieces: measure from each keep-out centre to the piece's own footprint.
                        bool alongX = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)) < 0.5f;
                        Vector2 half = alongX ? new Vector2(halfWidth, halfDepth) : new Vector2(halfDepth, halfWidth);
                        foreach (var (at, r) in keepOut)
                        {
                            Vector2 d = Vector2.Max(Vector2.zero, new Vector2(Mathf.Abs(at.x - p.x), Mathf.Abs(at.y - p.y)) - half);
                            float need = Mathf.Max(0.9f, r - 1.8f);
                            if (d.sqrMagnitude < need * need) { Reject($"keep-out {at}"); return false; }
                        }
                    }
                    foreach (Vector2 q in placedHere) if ((q - p).sqrMagnitude < spacing * spacing) { Reject("spacing"); return false; }
                    foreach (Vector2 q in placedProps) if ((q - p).sqrMagnitude < (halfWidth + 1.4f) * (halfWidth + 1.4f)) { Reject("prop"); return false; }
                    return true;
                }

                var candidates = new List<(Vector3 pos, float yaw, bool treasure)>();
                foreach (Vector2Int c in layout.Cells)
                {
                    float x0 = c.x * 2f, z0 = c.y * 2f;
                    var sides = new List<(Vector2Int step, Vector3 pos, float yaw, Vector3 inward)>();
                    if (!layout.Walkable(c.x, c.y + 1)) sides.Add((Vector2Int.up, new Vector3(x0 + 1f, mount, z0 + 2f - 0.35f - halfDepth), 180f, Vector3.back));
                    if (!northOnly && !layout.Walkable(c.x - 1, c.y)) sides.Add((Vector2Int.left, new Vector3(x0 + 0.35f + halfDepth, mount, z0 + 1f), 90f, Vector3.right));
                    if (!northOnly && !layout.Walkable(c.x + 1, c.y)) sides.Add((Vector2Int.right, new Vector3(x0 + 2f - 0.35f - halfDepth, mount, z0 + 1f), 270f, Vector3.left));
                    foreach (var (step, pos, yaw, inward) in sides)
                    {
                        Vector2Int along = step.x == 0 ? Vector2Int.right : Vector2Int.up;
                        bool ok = true;
                        for (int k = -alongCells; k <= alongCells && ok; k++)
                        {
                            if (k == 0) continue;
                            Vector2Int n = c + along * k;
                            if (!layout.Walkable(n.x, n.y) || layout.Walkable(n.x + step.x, n.y + step.y)) ok = false;
                        }
                        if (!ok) continue;
                        bool treasure = false;
                        foreach (Treasure t in layout.TreasureRooms)
                            if (InRoomWith(pos, t.Cache)) treasure = true;
                        if (treasure && !treasureRooms) continue;
                        for (float d = 1f; d <= (treasure ? 2.5f : 5f) && ok; d += 0.5f)
                        {
                            Vector3 ahead = pos + inward * (halfDepth + d);
                            if (!layout.WalkableAt(ahead.x, ahead.z)) ok = false;
                        }
                        if (ok) candidates.Add((pos, yaw, treasure));
                    }
                }

                int count = 0;
                bool TryPlace((Vector3 pos, float yaw, bool treasure) c)
                {
                    var p = new Vector2(c.pos.x, c.pos.z);
                    if (!Clear(p, c.yaw)) return false;
                    Quaternion rot = Quaternion.Euler(0f, c.yaw, 0f);
                    float halfY = solid ? 1f : size.extents.y - 0.05f;
                    Vector3 half = rot * new Vector3(halfWidth, halfY, halfDepth);
                    half = new Vector3(Mathf.Abs(half.x), halfY, Mathf.Abs(half.z)) - new Vector3(0.05f, 0f, 0.05f);
                    var probe = new Vector3(c.pos.x, solid ? 1.2f : mount + size.center.y, c.pos.z);
                    foreach (Collider hit in Physics.OverlapBox(probe, half))
                        if (!hit.name.StartsWith("Edge Barrier") && !hit.name.EndsWith(" Ground")) { Reject(hit.name); return false; }
                    string label = name + (c.treasure ? " (Treasure Room)" : "");
                    GameObject piece = solid ? PlaceProp(model, label, c.pos, root, c.yaw) : Place(model, label, c.pos, root, c.yaw);
                    if (!solid)
                        foreach (Renderer r in piece.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                    Physics.SyncTransforms();
                    placedHere.Add(p);
                    placedProps.Add(p);
                    count++;
                    return true;
                }

                if (treasureRooms)
                    foreach (Treasure t in layout.TreasureRooms)
                        foreach (var c in candidates)
                            if (c.treasure && InRoomWith(c.pos, t.Cache) && TryPlace(c)) break;
                // Spread across the sector: walk the candidates west to east in max even strides, then fill.
                candidates.Sort((a, b) => a.pos.x.CompareTo(b.pos.x));
                foreach (var c in candidates)
                {
                    if (count >= max) break;
                    if (!c.treasure) TryPlace(c);
                }
                if (count < max)
                    Debug.Log($"[ArenaSceneBuilder] {name}: {count}/{max} from {candidates.Count} candidates; blocked by " +
                        string.Join(", ", System.Linq.Enumerable.Select(rejectedBy, kv => kv.Key + " x" + kv.Value)));
                return count;
            }

            bool InRoomWith(Vector3 a, Vector3 b)
            {
                foreach (RectInt r in layout.Rooms)
                {
                    bool hasA = a.x >= r.xMin && a.x <= r.xMax && a.z >= r.yMin && a.z <= r.yMax;
                    bool hasB = b.x >= r.xMin && b.x <= r.xMax && b.z >= r.yMin && b.z <= r.yMax;
                    if (hasA && hasB) return true;
                }
                return false;
            }

            static Bounds PropBounds(GameObject model)
            {
                GameObject probe = Place(model, "probe", Vector3.zero, null);
                Renderer[] renderers = probe.GetComponentsInChildren<Renderer>();
                Bounds b = renderers[0].bounds;
                foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
                Object.DestroyImmediate(probe);
                return b;
            }

            // Side treasure rooms: COMBAT's LootCache (placed after the bake, like the canisters) under a gold-cyan spot,
            // guarded by one elite HeavyEnforcer in its own pocket. Neither the gates nor the sector clear wait for them.
            List<EncounterDirector.Pocket> FinishTreasure(Transform player, Transform enemyRoot)
            {
                var pockets = new List<EncounterDirector.Pocket>();
                if (layout.TreasureRooms.Count == 0) return pockets;
                var root = new GameObject("Treasure Rooms").transform;
                GameObject cachePrefab = Load("Assets/Prefabs/Combat/LootCache.prefab");
                GameObject guardPrefab = Load(EnemyFolder + "HeavyEnforcerEnemy.prefab");
                foreach (Treasure t in layout.TreasureRooms)
                {
                    if (!layout.WalkableAt(t.Cache.x, t.Cache.z) || !layout.WalkableAt(t.Guard.x, t.Guard.z))
                        throw new System.InvalidOperationException(t.Name + " cache or guard is off the floor plan");
                    var room = new GameObject(t.Name).transform;
                    room.SetParent(root);
                    room.position = t.Cache;
                    GameObject cache = Place(cachePrefab, "LootCache", t.Cache, room, 180f);
                    // PR #72: amber arrow and beacon until the cache is broken open.
                    AddWaypoint(cache, WaypointKind.LootCache, null, true);
                    cache.AddComponent<WorldBeaconIndicator>();
                    SpotLight(room, "Treasure Spot", t.Cache + new Vector3(-1.5f, 6f, -1.5f), t.Cache + Vector3.up * 0.5f, new Color(1f, 0.85f, 0.5f), 22f, 9f, 40f);
                    PointLight(room, "Treasure Glow", t.Cache + new Vector3(0f, 1.2f, -0.8f), new Color(0.35f, 0.95f, 1f), 2.2f, 4f);
                    GameObject guard = Place(guardPrefab, "Elite Guard (HeavyEnforcerEnemy)", t.Guard, enemyRoot, -90f);
                    var pursuer = guard.GetComponent<EnemyPursuer>();
                    pursuer.SetTarget(player);
                    var behaviours = new List<Behaviour> { pursuer };
                    if (guard.TryGetComponent(out EnemyContactAttack contact)) behaviours.Add(contact);
                    if (guard.TryGetComponent(out EnemyRangedAttack ranged)) behaviours.Add(ranged);
                    if (guard.TryGetComponent(out EnemyRadialBurst burst)) behaviours.Add(burst);
                    pockets.Add(new EncounterDirector.Pocket { name = t.Name + " Guard", triggerX = t.TriggerX, enemies = new[] { guard.GetComponent<Health>() }, behaviours = behaviours.ToArray() });
                }
                return pockets;
            }

            /// <summary>The quiet start scene: NavMesh, Operative + partner + camera, the Sector 01 entry portal and the
            /// StartCorridorController. No ArenaFlow, enemies, hazards, gates or terminals.</summary>
            public void FinishStartCorridor(string sceneName, Vector3 spawn, Vector3 partnerSpawn, float entryX, float portalX, string target)
            {
                if (!layout.WalkableAt(spawn.x, spawn.z) || !layout.WalkableAt(partnerSpawn.x, partnerSpawn.z) || !layout.WalkableAt(entryX, 0f))
                    throw new System.InvalidOperationException(sceneName + ": spawn or entry trigger is off the floor plan");
                BakeNavMesh(floor, sceneName);

                GameObject player = Place(Load("Assets/Prefabs/Player/Player.prefab"), "Player", spawn, null);
                GameObject partner = Place(Load("Assets/Prefabs/Partner/DigitalPartner.prefab"), "DigitalPartner", partnerSpawn, null);
                partner.GetComponent<PartnerFollower>().SetFollowTarget(player.transform);
                var soulLink = player.GetComponent<PlayerSoulLink>();
                var soulSo = new SerializedObject(soulLink);
                soulSo.FindProperty("partner").objectReferenceValue = partner.transform;
                soulSo.ApplyModifiedPropertiesWithoutUndo();
                var ammoSo = new SerializedObject(player.GetComponent<PlayerEnergyAmmo>());
                ammoSo.FindProperty("soulLink").objectReferenceValue = soulLink;
                ammoSo.ApplyModifiedPropertiesWithoutUndo();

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

                // Sector 01 entry portal: two glowing pillars, a light bar lintel, a cyan wash, a beacon and a waypoint.
                var portal = new GameObject("Sector 01 Entry Portal").transform;
                portal.position = new Vector3(portalX, 0f, 0f);
                GameObject pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
                PlaceProp(pillar, "Portal Pillar", new Vector3(portalX, 0f, -2.6f), portal, PurplePillarYaw);
                PlaceProp(pillar, "Portal Pillar", new Vector3(portalX, 0f, 2.6f), portal, CyanPillarYaw);
                GameObject lintel = Place(Load(Env + "ENV_CeilingLightBar_6x1.fbx"), "Portal Lintel", new Vector3(portalX, 3.1f, 0f), portal, 90f);
                lintel.transform.localScale = new Vector3(0.95f, 1f, 1f);
                PointLight(portal, "Portal Glow", new Vector3(portalX, 1.6f, 0f), NeonCyan, 4f, 7f);
                PointLight(portal, "Portal Floor Wash", new Vector3(portalX - 1.2f, 0.3f, 0f), NeonCyan, 2f, 4f);
                var beacon = portal.gameObject.AddComponent<WorldBeaconIndicator>();
                var beaconSo = new SerializedObject(beacon);
                beaconSo.FindProperty("kind").enumValueIndex = (int)WaypointKind.Objective;
                beaconSo.ApplyModifiedPropertiesWithoutUndo();
                AddWaypoint(portal.gameObject, WaypointKind.Objective, "SECTOR 01", true);

                var controller = new GameObject("Start Corridor").AddComponent<StartCorridorController>();
                controller.Configure(player.transform, entryX, target);
                EditorSceneManager.SaveScene(scene, GameSceneFolder + sceneName + ".unity");
                AssetDatabase.SaveAssets();
                Debug.Log($"[ArenaSceneBuilder] Built {sceneName}: Awakening Chamber + entry corridor, portal at x = {portalX}, trigger at x = {entryX}.");
            }

            public void Finish(string sceneName, int sectorNumber, string bossName, string bossPrefabName, PocketSpec[] pockets)
            {
                bossPrefab = bossPrefabName;
                if (!layout.WalkableAt(PlayerSpawn.x, PlayerSpawn.z)) throw new System.InvalidOperationException(sceneName + ": the player spawn is off the floor plan");
                foreach (PocketSpec spec in pockets)
                    foreach (Spawn spawn in spec.Spawns)
                        if (!layout.WalkableAt(spawn.Position.x, spawn.Position.z))
                            throw new System.InvalidOperationException($"{sceneName}: {spawn.Kind} in {spec.Name} at {spawn.Position} is off the floor plan");
                ApplySectorTheme(sectorNumber, pockets);
                BakeNavMesh(floor, sceneName);
                // Closed gates: a solid beam barrier plus a carving NavMesh obstacle, both switched off when the zone clears.
                var gateBarriers = new List<(BoxCollider barrier, NavMeshObstacle obstacle)>();
                foreach (GateParts gate in gates)
                {
                    var block = new GameObject("Beam Barrier");
                    block.transform.SetParent(gate.Root.transform);
                    block.transform.SetPositionAndRotation(new Vector3(gate.X, 2f, gate.Z), Quaternion.identity);
                    var box = block.AddComponent<BoxCollider>();
                    box.size = new Vector3(0.5f, 4f, 12f);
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
                // CORE soul systems find their Partner by reference, not by name.
                var soulLink = player.GetComponent<PlayerSoulLink>();
                var soulSo = new SerializedObject(soulLink);
                soulSo.FindProperty("partner").objectReferenceValue = partner.transform;
                soulSo.ApplyModifiedPropertiesWithoutUndo();
                var ammoSo = new SerializedObject(player.GetComponent<PlayerEnergyAmmo>());
                ammoSo.FindProperty("soulLink").objectReferenceValue = soulLink;
                ammoSo.ApplyModifiedPropertiesWithoutUndo();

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
                Health bossHealth = null, twinHealth = null;
                Behaviour bossMarker = null, bossPursuer = null, bossBrain = null, twinMarker = null, twinPursuer = null, twinBrain = null;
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
                        if (enemy.TryGetComponent(out TheBond.Combat.MissileLauncherAttack launcher)) behaviours.Add(launcher);
                        // Multi-phase boss brains sleep with the rest of the pocket until it triggers.
                        BossBehaviour brain = enemy.GetComponent<BossBehaviour>();
                        if (brain != null) behaviours.Add(brain);
                        bool isBoss = spawn.Kind == Kind.Boss || spawn.Kind == Kind.DigitalBoss || spawn.Kind == Kind.Twin;
                        if (isBoss && enemy.TryGetComponent(out EnemyBoss boss))
                        {
                            var so = new SerializedObject(boss);
                            so.FindProperty("bossDisplayName").stringValue = bossName;
                            so.ApplyModifiedPropertiesWithoutUndo();
                            if (spawn.Kind == Kind.Twin) { twinHealth = h; twinMarker = boss; twinPursuer = pursuer; twinBrain = brain; }
                            else { bossHealth = h; bossMarker = boss; bossPursuer = pursuer; bossBrain = brain; }
                        }
                        health.Add(h);
                        enemyHealth.Add(h);
                        zoneEnemies[spec.Zone].Add(h);
                    }
                    pocket.enemies = health.ToArray();
                    pocket.behaviours = behaviours.ToArray();
                    encounterPockets.Add(pocket);
                }
                encounterPockets.AddRange(FinishTreasure(player.transform, enemyRoot.transform));
                if (bossBrain is BossTwinVanguard first && twinBrain is BossTwinVanguard second)
                {
                    foreach (var (self, other) in new[] { (first, second), (second, first) })
                    {
                        var so = new SerializedObject(self);
                        so.FindProperty("twin").objectReferenceValue = other;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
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
                        zone.waypoint = AddWaypoint(gates[z].Root, WaypointKind.Objective, "GATE", false);
                    }
                    zones.Add(zone);
                }
                FinishHazards(player.transform, sectorNumber);
                var director = flow.gameObject.AddComponent<ZoneDirector>();
                director.Configure(player.transform, zones, bossHealth, bossMarker, bossPursuer, bossName, bossBrain);
                if (twinHealth != null) director.ConfigureTwin(twinHealth, twinMarker, twinPursuer, twinBrain);
                director.ConfigureWaypoints(bossHealth != null ? AddWaypoint(bossHealth.gameObject, WaypointKind.Boss, bossName, false) : null,
                    twinHealth != null ? AddWaypoint(twinHealth.gameObject, WaypointKind.Boss, bossName, false) : null);
                flow.gameObject.AddComponent<HazardFeedback>();
                flow.gameObject.AddComponent<BondSynergy>().Configure(player.GetComponent<PlayerStats>(), player.GetComponent<PlayerBondSync>(),
                    player.GetComponent<Health>(), partner.GetComponent<PartnerAutoAttack>(), partner.GetComponentInChildren<PartnerBondTether>(true));
                flow.GetComponent<BondSynergy>().ConfigureSoul(player.GetComponent<PlayerLastStand>(), soulLink, player.GetComponent<PlayerEnergyAmmo>(),
                    player.GetComponent<PlayerCombatEvents>(), partner.GetComponent<PartnerBondMarker>());
                flow.gameObject.AddComponent<ArenaAudio>().Configure(flow);
                // PR #74: the boss stem beside the arena score, and the scene's floating combat text pool.
                director.ConfigureMusic(flow.gameObject.AddComponent<BossMusicController>());
                flow.gameObject.AddComponent<FloatingDamageNumbers>();
                flow.gameObject.AddComponent<RunLoot>();
                var hud = flow.gameObject.AddComponent<ArenaHud>();
                hud.Configure(flow);
                hud.ConfigureCardArt(LoadCardArt());
                var plan = flow.gameObject.AddComponent<SectorLayout>();
                plan.Configure(layout.Style, layout.Rooms.ToArray(), layout.TreasureRooms.Count);
                EditorSceneManager.SaveScene(scene, GameSceneFolder + sceneName + ".unity");
                AssetDatabase.SaveAssets();
                Debug.Log($"[ArenaSceneBuilder] Built {sceneName} ({layout.Style}): " + Roster(pockets) + $" + {layout.TreasureRooms.Count} treasure room guard(s).");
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
                // PR #72: cyan screen-edge arrow and world beacon, both gone once the upgrade is installed.
                AddWaypoint(instance, WaypointKind.BuffTerminal, null, true);
                instance.AddComponent<WorldBeaconIndicator>();
                return terminal;
            }

            /// <summary>A PR #72 WaypointMarker; <paramref name="visible"/> false leaves it for ZoneDirector to switch on.</summary>
            static WaypointMarker AddWaypoint(GameObject target, WaypointKind kind, string label, bool visible)
            {
                var marker = target.AddComponent<WaypointMarker>();
                var so = new SerializedObject(marker);
                so.FindProperty("kind").enumValueIndex = (int)kind;
                so.FindProperty("label").stringValue = label ?? "";
                so.FindProperty("isVisible").boolValue = visible;
                so.ApplyModifiedPropertiesWithoutUndo();
                return marker;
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
                return $"{Get(Kind.Physical)} physical + {Get(Kind.Ranged)} ranged + {Get(Kind.Heavy)} heavy + {Get(Kind.Boss)} boss + {Get(Kind.Digital)} digital + {Get(Kind.Fast)} fast + {Get(Kind.Disruptor)} disruptor + {Get(Kind.DigitalBoss)} digital boss + {Get(Kind.Twin)} twin + {Get(Kind.Missile)} missile mech in {pockets.Length} pockets";
            }

            string bossPrefab = "SectorBossEnemy";
            string twinPrefab = "BossDuoDigital";

            string PrefabName(Kind kind) => kind switch
            {
                Kind.Boss => bossPrefab,
                Kind.Twin => twinPrefab,
                Kind.Missile => "MissileMechEnemy",
                Kind.Physical => "PhysicalEnemy",
                Kind.Ranged => "RangedPhysicalEnemy",
                Kind.Digital => "DigitalEnemy",
                Kind.Heavy => "HeavyEnforcerEnemy",
                Kind.Disruptor => "DigitalDisruptorEnemy",
                Kind.DigitalBoss => "DigitalBossEnemy",
                _ => "FastDigitalEnemy",
            };

            // The plan's outer skin drops away below the parapets: dark cladding with lit bands under the camera-side
            // (south and west) edges, and an underside slab below every room.
            void BuildFacade(Transform parent, Color band)
            {
                var facade = new GameObject("Outer Facade").transform;
                facade.SetParent(parent);
                Material slab = SceneMaterial("M_FacadeSlab", new Color(0.05f, 0.05f, 0.06f), Color.black, 0.55f);
                Material lit = SceneMaterial("M_FacadeBand_" + ColorUtility.ToHtmlStringRGB(band), band * 0.25f, band * 2.2f, 0.6f);
                foreach (RectInt r in layout.Rooms)
                    Slab(facade, "Walkway Underside", new Vector3(r.center.x, -0.6f, r.center.y), new Vector3(r.width + 0.6f, 0.8f, r.height + 0.6f), slab);
                // Merge the outer south / west cells into runs so each straight stretch is one slab.
                var south = new SortedSet<(int z, int x)>();
                var west = new SortedSet<(int x, int z)>();
                foreach (Vector2Int c in layout.Cells)
                {
                    if (NothingSouth(c.x, c.y)) south.Add((c.y, c.x));
                    if (NothingWest(c.x, c.y)) west.Add((c.x, c.y));
                }
                foreach (var (cz, x0, x1) in Runs(south))
                {
                    float z = cz * 2f, cx = x0 + x1, len = (x1 - x0) * 2f + 0.05f;   // cx: centre x in metres (x0*2 + x1*2) / 2
                    Slab(facade, "Facade South", new Vector3(cx, -20.2f, z - 0.75f), new Vector3(len, 40f, 1.2f), slab);
                    foreach (float y in new[] { -1.6f, -5.2f, -9.4f, -14f })
                        Slab(facade, "Facade Light Band", new Vector3(cx, y, z - 1.38f), new Vector3(len, 0.12f, 0.06f), lit);
                }
                foreach (var (cx, z0, z1) in Runs(west))
                    Slab(facade, "Facade West", new Vector3(cx * 2f - 0.8f, -20.2f, z0 + z1), new Vector3(1.2f, 40f, (z1 - z0) * 2f + 0.05f), slab);
            }

            /// <summary>Consecutive cells along the second key, grouped by the first: (key, start, end exclusive) in cell units.</summary>
            static List<(int key, int from, int to)> Runs(SortedSet<(int key, int at)> cells)
            {
                var runs = new List<(int, int, int)>();
                foreach (var (key, at) in cells)
                {
                    if (runs.Count > 0 && runs[runs.Count - 1].Item1 == key && runs[runs.Count - 1].Item3 == at) runs[runs.Count - 1] = (key, runs[runs.Count - 1].Item2, at + 1);
                    else runs.Add((key, at, at + 1));
                }
                return runs;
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
