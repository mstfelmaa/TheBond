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
    /// Builds the main menu and the three corridor sectors. Each sector is a long walkway high on a megastructure
    /// running along +X (X -10..46, Z -6..6): monumental window bays on the north (+Z) side look down onto a hazy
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
        const float X0 = -10f, X1 = 46f, ZSouth = -6f, ZNorth = 6f;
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
            RegisterBuildScenes();
            Debug.Log("[ArenaSceneBuilder] Built MainMenu, FirstArena, SecondArena and ThirdArena and registered them in Build Settings.");
        }

        static void RegisterBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            foreach (string name in new[] { "MainMenu", "FirstArena", "SecondArena", "ThirdArena" })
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
            Ambient = new Color(0.16f, 0.095f, 0.05f),
            KeyColor = new Color(1f, 0.66f, 0.3f), KeyIntensity = 1.7f, KeyRotation = Quaternion.Euler(30f, 205f, 0f),
            FillColor = new Color(0.35f, 0.62f, 0.75f), FillIntensity = 0.22f,
            Fog = new Color(0.47f, 0.27f, 0.08f), FogStart = 16f, FogEnd = 92f,
            ColorFilter = new Color(1f, 0.92f, 0.8f), BloomTint = new Color(1f, 0.75f, 0.42f), Saturation = 16f,
            Shadow = new Color(0.118f, 0.059f, 0.024f),
        };

        static readonly SectorLook NeonPassage = new SectorLook
        {
            // Deep indigo-violet night, vivid magenta / electric cyan neon pools on the wet floor.
            ProfilePath = GameSceneFolder + "SecondArenaVolumeProfile.asset",
            Ambient = new Color(0.075f, 0.055f, 0.16f),
            KeyColor = new Color(0.6f, 0.48f, 1f), KeyIntensity = 0.55f, KeyRotation = Quaternion.Euler(55f, 215f, 0f),
            FillColor = new Color(0.2f, 0.75f, 1f), FillIntensity = 0.25f,
            Fog = new Color(0.075f, 0.035f, 0.15f), FogStart = 22f, FogEnd = 120f,
            ColorFilter = new Color(0.95f, 0.9f, 1f), BloomTint = new Color(1f, 0.55f, 0.85f), Saturation = 18f,
            Shadow = new Color(0.03f, 0.015f, 0.07f),
        };

        static readonly SectorLook RainyTeal = new SectorLook
        {
            // Rainy teal / midnight-blue skyline (#071E2B, #127A94), cold cyan hero light on the capsule.
            ProfilePath = GameSceneFolder + "ThirdArenaVolumeProfile.asset",
            Ambient = new Color(0.04f, 0.1f, 0.13f),
            KeyColor = new Color(0.55f, 0.82f, 1f), KeyIntensity = 0.65f, KeyRotation = Quaternion.Euler(58f, 210f, 0f),
            FillColor = new Color(0.07f, 0.48f, 0.58f), FillIntensity = 0.3f,
            Fog = new Color(0.027f, 0.118f, 0.169f), FogStart = 20f, FogEnd = 105f,
            ColorFilter = new Color(0.88f, 0.98f, 1f), BloomTint = new Color(0.6f, 0.95f, 1f), Saturation = 12f,
            Shadow = new Color(0.01f, 0.04f, 0.06f),
        };

        static readonly SectorLook MenuLook = new SectorLook
        {
            ProfilePath = GameSceneFolder + "MainMenuVolumeProfile.asset",
            Ambient = new Color(0.17f, 0.1f, 0.05f),
            KeyColor = new Color(1f, 0.64f, 0.28f), KeyIntensity = 1.6f, KeyRotation = Quaternion.Euler(14f, 195f, 0f),
            FillColor = new Color(0.3f, 0.55f, 0.7f), FillIntensity = 0.2f,
            Fog = new Color(0.55f, 0.32f, 0.1f), FogStart = 12f, FogEnd = 170f,
            ColorFilter = new Color(1f, 0.92f, 0.8f), BloomTint = new Color(1f, 0.75f, 0.42f), Saturation = 14f,
            Shadow = new Color(0.118f, 0.059f, 0.024f),
        };

        enum Kind { Physical, Ranged, Digital, Fast }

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
            public readonly Spawn[] Spawns;
            public PocketSpec(string name, float triggerX, params Spawn[] spawns) { Name = name; TriggerX = triggerX; Spawns = spawns; }
        }

        static Spawn P(float x, float z) => new Spawn(Kind.Physical, x, z);
        static Spawn R(float x, float z) => new Spawn(Kind.Ranged, x, z);
        static Spawn D(float x, float z) => new Spawn(Kind.Digital, x, z);
        static Spawn F(float x, float z) => new Spawn(Kind.Fast, x, z);

        // Floor-detail tiles: roots on the 2 m grid (x -8..46, z -4..6); a root covers X/Z [root-2, root].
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
            var arena = new ArenaBuild("SECTOR 01 // GOLDEN HAZE CORRIDOR", "SecondArena", false, GoldenHaze, BurntAmber,
                Tiles(Row(2, -6, 46, 4), Row(0, 6, 6, 1), Row(4, 6, 6, 1), Row(0, 22, 22, 1), Row(4, 22, 22, 1), Row(0, 38, 38, 1), Row(4, 38, 38, 1)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            PlaceProp(barricade, "Barricade", new Vector3(-1.5f, 0f, 1.5f), d, 70f);
            PlaceProp(barricade, "Barricade", new Vector3(10f, 0f, -2f), d, 15f);
            PlaceProp(barricade, "Barricade", new Vector3(13f, 0f, 3f), d, -20f);
            PlaceProp(barricade, "Barricade", new Vector3(27f, 0f, -1f), d, 25f);
            PlaceProp(barricade, "Barricade", new Vector3(30f, 0f, 3.6f), d, -10f);
            PlaceProp(barricade, "Barricade", new Vector3(41f, 0f, -0.5f), d, 80f);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 24f), (-7.4f, 5.15f, -12f), (8f, 5f, 30f), (15f, -5f, 18f), (16.2f, -4.85f, -22f),
                         (24.5f, 5f, 33f), (31f, -5f, 15f), (44f, -5f, 28f), (44.4f, 4.6f, -16f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (float x in new[] { 7f, 20f, 33f })
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, CyanPillarYaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(44.6f, 0f, -3f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(44.6f, 0f, -4.05f), d, 90f);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(45.3f, 0f, 3.4f), d, -90f);

            // Golden sun pools under each window bay, cyan guide accents, burnt-amber rim along the parapet.
            for (float x = -6f; x <= 42f; x += 8f)
                PointLight(l, "Window Sun Pool", new Vector3(x, 3f, 5f), HazeGold, 2.4f, 7.5f);
            for (float x = -4f; x <= 44f; x += 8f)
                PointLight(l, "Guide Line Accent", new Vector3(x, 0.35f, 1f), Cyan, 0.8f, 2.4f);
            for (float x = -4f; x <= 44f; x += 12f)
                PointLight(l, "Parapet Rim Glow", new Vector3(x, 0.6f, -5.5f), BurntAmber, 1.3f, 4f);
            PointLight(l, "Terminal Glow", new Vector3(44.8f, 1.3f, 3.4f), SoftCyan, 1.4f, 3f);

            // Slanted monoliths and distant overpasses in the golden haze.
            GameObject towerA = Load(Env + "ENV_CityTower_A.fbx");
            Towers(b, towerA, 32f, 11, new[] { 22f, 34f, 48f, 64f }, -6f, 120f, 11f, 1.3f, 2.1f, 5f);
            Overpass(b, 19f, WindowBandY(19f, 5.2f), -10f, 130f, 3.5f);
            Overpass(b, 40f, WindowBandY(40f, 4.2f), -4f, 140f, 4.5f);

            arena.Finish("FirstArena", 1, new[]
            {
                new PocketSpec("Pocket A", float.NegativeInfinity, D(2f, 3f), D(3f, -2.5f), D(5f, 1f), P(6.5f, -3.6f)),
                new PocketSpec("Pocket B", 10f, P(18f, 2.8f), F(20.5f, 0f), R(23f, -3.2f)),
                new PocketSpec("Pocket C", 25f, P(34.5f, -2f), R(38f, 3f)),
            });
        }

        // ---------------------------------------------------------------- Sector 02: Neon magenta passage
        [MenuItem("TheBond/Integration/Build Arena/02 Second Arena")]
        public static void BuildSecondArena()
        {
            // Zig-zag pathway between the two lanes.
            var arena = new ArenaBuild("SECTOR 02 // NEON MAGENTA PASSAGE", "ThirdArena", false, NeonPassage, NeonMagenta,
                Tiles(Row(0, -6, 46, 8), Row(2, -2, 46, 8), Row(4, 2, 46, 8)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            PlaceProp(barricade, "Barricade", new Vector3(0f, 0f, -0.5f), d, 80f);
            PlaceProp(barricade, "Barricade", new Vector3(11f, 0f, 2f), d, -15f);
            PlaceProp(barricade, "Barricade", new Vector3(12f, 0f, -3f), d, 20f);
            PlaceProp(barricade, "Barricade", new Vector3(26f, 0f, 0f), d, 85f);
            PlaceProp(barricade, "Barricade", new Vector3(29f, 0f, -4f), d, 10f);
            PlaceProp(barricade, "Barricade", new Vector3(41f, 0f, 2.5f), d, -25f);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(24.5f, 0f, 5.05f), d);
            PlaceProp(rack, "Server Rack", new Vector3(25.55f, 0f, 5.05f), d);
            PlaceProp(rack, "Server Rack", new Vector3(39f, 0f, -5.05f), d);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            int n = 0;
            foreach (float x in new[] { 6f, 14f, 32f, 44f })
            {
                bool cyan = n++ % 2 == 0;
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, cyan ? CyanPillarYaw : PurplePillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, 4.1f), cyan ? NeonCyan : NeonMagenta, 1.4f, 3.5f);
            }
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, -4.8f, 21f), (-7.3f, -5.1f, -14f), (19f, -5f, 27f), (33.5f, 5f, 34f), (44f, -4.7f, -20f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(45.3f, 0f, 3.4f), d, -90f);

            // Magenta / cyan light pools on the wet floor, alternating sides down the passage.
            n = 0;
            for (float x = -6f; x <= 42f; x += 6f)
            {
                bool magenta = n++ % 2 == 0;
                PointLight(l, magenta ? "Magenta Pool" : "Cyan Pool", new Vector3(x, 1.3f, magenta ? 3.6f : -3.6f), magenta ? NeonMagenta : NeonCyan, 3.2f, 6f);
            }
            for (float x = -2f; x <= 42f; x += 11f)
                PointLight(l, "Window Neon Spill", new Vector3(x, 3.2f, 5.2f), new Color(0.55f, 0.3f, 1f), 1.6f, 6f);

            // Skyscrapers, neon billboards and steel skybridges just beyond the glass.
            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 22, new[] { 24f, 36f, 50f, 66f }, -6f, 124f, 10f, 1.2f, 1.9f, 0f);
            Material magentaAd = BillboardMaterial("M_Billboard_Magenta", NeonMagenta);
            Material cyanAd = BillboardMaterial("M_Billboard_Cyan", NeonCyan);
            n = 0;
            for (float x = 4f; x <= 112f; x += 13f)
            {
                bool magenta = n++ % 2 == 0;
                float z = magenta ? 11f : 15f;
                Billboard(b, new Vector3(x, WindowBandY(z, 3.2f), z), 205f, magenta ? 2.4f : 2.8f, magenta ? magentaAd : cyanAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(z, 4.6f), z - 2f), magenta ? NeonMagenta : NeonCyan, 6f, 14f);
            }
            Overpass(b, 9.5f, WindowBandY(9.5f, 3.6f), -12f, 130f, 1.6f);
            Overpass(b, 27f, WindowBandY(27f, 5f), -8f, 140f, 3f);

            arena.Finish("SecondArena", 2, new[]
            {
                new PocketSpec("Pocket A", float.NegativeInfinity, P(4f, -3f), D(3f, 3f), R(8.5f, 1.8f)),
                new PocketSpec("Pocket B", 8f, P(16f, 2f), D(18f, -0.5f), R(20.5f, -3.2f), F(22f, 3f)),
                new PocketSpec("Pocket C", 22f, P(32f, -2f), R(36f, 3f), F(38f, -1f)),
            });
        }

        // ---------------------------------------------------------------- Sector 03: Rainy teal containment
        [MenuItem("TheBond/Integration/Build Arena/03 Third Arena")]
        public static void BuildThirdArena()
        {
            // The pathway converges on the capsule at the far east end.
            var arena = new ArenaBuild("SECTOR 03 // RAINY TEAL CONTAINMENT", "FirstArena", true, RainyTeal, DeepTeal,
                Tiles(Row(2, -6, 30, 6), Row(2, 32, 38, 2), Row(0, 34, 34, 1), Row(4, 34, 34, 1)));
            Transform d = arena.Dressing, l = arena.Lights, b = arena.Backdrop;

            // The rescue objective: the capsule holding his physical body, under a cold hero spotlight.
            PlaceProp(Load(Env + "ENV_ContainmentCapsule.fbx"), "Containment Capsule (Rescue Objective)", new Vector3(40.5f, 0f, 0.5f), d);
            SpotLight(l, "Capsule Hero Spot", new Vector3(37f, 8f, -2.5f), new Vector3(40.5f, 0.7f, 0.5f), new Color(0.55f, 0.95f, 1f), 34f, 15f, 36f);
            PointLight(l, "Capsule Glow", new Vector3(40.5f, 1.8f, -0.3f), Cyan, 3.5f, 6f);
            PointLight(l, "Capsule Under Glow", new Vector3(40.5f, 0.4f, -0.6f), Cyan, 2.5f, 3.5f);

            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            PlaceProp(barricade, "Barricade (Capsule Ring)", new Vector3(37.2f, 0f, -2.4f), d, 20f);
            PlaceProp(barricade, "Barricade (Capsule Ring)", new Vector3(37.2f, 0f, 3.2f), d, -20f);
            PlaceProp(barricade, "Barricade (Capsule Ring)", new Vector3(43.3f, 0f, -2.6f), d, -30f);
            PlaceProp(barricade, "Barricade (Capsule Ring)", new Vector3(43.3f, 0f, 3.4f), d, 30f);
            PlaceProp(barricade, "Barricade", new Vector3(0f, 0f, 1f), d, 70f);
            PlaceProp(barricade, "Barricade", new Vector3(10f, 0f, -2.5f), d, 15f);
            PlaceProp(barricade, "Barricade", new Vector3(22.5f, 0f, 2.8f), d, -20f);
            PlaceProp(barricade, "Barricade", new Vector3(23f, 0f, -3.6f), d, 10f);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (float x in new[] { 8f, 20f, 32f })
            {
                PlaceProp(pillar, "Data Pillar", new Vector3(x, 0f, 4.9f), d, CyanPillarYaw);
                PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, 4.1f), SoftCyan, 1.1f, 3.2f);
            }
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(44.6f, 0f, -4.6f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(44.6f, 0f, -3.55f), d, 90f);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            foreach (var (x, z, yaw) in new[] { (-8.5f, 4.8f, 19f), (15f, -5f, 28f), (27f, 5f, -24f), (30f, -5f, 33f) })
                PlaceProp(crate, "Industrial Crate", new Vector3(x, 0f, z), d, yaw);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Capsule Terminal", new Vector3(44.9f, 0f, 3.6f), d, -90f);
            PointLight(l, "Terminal Glow", new Vector3(44.4f, 1.3f, 3.6f), SoftCyan, 1.4f, 3f);

            // Red / amber containment warnings along the window line and the parapet.
            int n = 0;
            for (float x = -4f; x <= 44f; x += 8f)
            {
                bool red = n++ % 2 == 0;
                PointLight(l, red ? "Warning Light (Red)" : "Warning Light (Amber)", new Vector3(x, 2.8f, 5.3f), red ? Warning : Amber, 1.4f, 4.5f);
            }
            for (float x = 0f; x <= 40f; x += 10f)
                PointLight(l, "Parapet Rim Glow", new Vector3(x, 0.6f, -5.5f), DeepTeal, 1.6f, 4f);

            // Illuminated teal towers and a glowing billboard in the rain.
            GameObject towerB = Load(Env + "ENV_CityTower_B.fbx");
            Towers(b, towerB, 38f, 33, new[] { 22f, 34f, 48f, 64f }, -6f, 124f, 10.5f, 1.2f, 2f, 0f);
            Material tealAd = BillboardMaterial("M_Billboard_Teal", new Color(0.2f, 0.95f, 1f));
            foreach (float x in new[] { 10f, 46f, 84f })
            {
                Billboard(b, new Vector3(x, WindowBandY(13f, 3.2f), 13f), 205f, 2.6f, tealAd);
                PointLight(b, "Billboard Spill", new Vector3(x, WindowBandY(13f, 4.6f), 11f), NeonCyan, 6f, 14f);
            }
            Overpass(b, 30f, WindowBandY(30f, 4.8f), -8f, 140f, 3.5f);

            arena.AddRain(new Color(0.55f, 0.85f, 0.95f, 0.38f));
            arena.Finish("ThirdArena", 3, new[]
            {
                new PocketSpec("Pocket A", float.NegativeInfinity, P(3f, -3f), D(4f, 3f), F(6.5f, 0f)),
                new PocketSpec("Pocket B", 6f, P(14f, 2f), D(16f, -1f), R(18f, -3.5f), F(19f, 3.2f)),
                new PocketSpec("Pocket C", 18f, P(26f, -2f), D(27.5f, 1f), R(30f, 0f), F(31f, -3.5f)),
                new PocketSpec("Capsule Guard", 28f, P(36f, 3.6f), R(36f, -3.8f)),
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
                PointLight(lights, "Window Sun Pool", new Vector3(x, 3f, 5f), HazeGold, 2.2f, 7f);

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
            camera.backgroundColor = MenuLook.Fog;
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
            public Quaternion KeyRotation;
        }

        static void ApplyLighting(SectorLook look)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = look.Ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = look.Fog;
            RenderSettings.fogStartDistance = look.FogStart;
            RenderSettings.fogEndDistance = look.FogEnd;
            Directional("Key Light", look.KeyColor, look.KeyIntensity, look.KeyRotation, true);
            Directional("Fill Light", look.FillColor, look.FillIntensity, Quaternion.Euler(35f, look.KeyRotation.eulerAngles.y + 180f, 0f), false);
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

            public ArenaBuild(string sectorTitle, string nextScene, bool finalSector, SectorLook look, Color facadeBand, Vector2Int[] detailTiles)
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
                PointLight(shell, "Security Door Glow", new Vector3(45.2f, 2.4f, 1f), Amber, 1.8f, 4f);
                // Invisible barriers: 3 m tall behind the parapets for movement, 4 m along the window wall.
                Barrier(shell, "North Barrier", new Vector3((X0 + X1) / 2f, 2f, ZNorth + 0.25f), new Vector3(X1 - X0, 4f, 0.5f));
                Barrier(shell, "South Barrier", new Vector3((X0 + X1) / 2f, 1.5f, ZSouth - 0.1f), new Vector3(X1 - X0, 3f, 0.3f));
                Barrier(shell, "West Barrier", new Vector3(X0 - 0.1f, 1.5f, 0f), new Vector3(0.3f, 3f, ZNorth - ZSouth));
                Barrier(shell, "East Barrier", new Vector3(X1, 1.5f, 0f), new Vector3(0.3f, 3f, ZNorth - ZSouth));
                BuildFacade(shell, look, facadeBand);

                Dressing = new GameObject("Set Dressing").transform;
                Lights = new GameObject("Accent Lights").transform;
                Backdrop = new GameObject("Megacity Backdrop").transform;
            }

            public void AddRain(Color color)
            {
                rain = true;
                rainColor = color;
            }

            public void Finish(string sceneName, int sectorNumber, PocketSpec[] pockets)
            {
                BakeNavMesh(floor, sceneName);

                GameObject player = Place(Load("Assets/Prefabs/Player/Player.prefab"), "Player", PlayerSpawn, null);
                GameObject partner = Place(Load("Assets/Prefabs/Partner/DigitalPartner.prefab"), "DigitalPartner", PlayerSpawn + new Vector3(-1.5f, 0f, -1f), null);
                partner.GetComponent<PartnerFollower>().SetFollowTarget(player.transform);

                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.farClipPlane = 400f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = look.Fog;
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
                        bool physical = spawn.Kind == Kind.Physical || spawn.Kind == Kind.Ranged;
                        var pursuer = enemy.GetComponent<EnemyPursuer>();
                        pursuer.SetTarget(physical ? player.transform : partner.transform);
                        behaviours.Add(pursuer);
                        if (enemy.TryGetComponent(out EnemyRangedAttack ranged)) behaviours.Add(ranged);
                        if (enemy.TryGetComponent(out EnemyContactAttack contact)) behaviours.Add(contact);
                        Health h = enemy.GetComponent<Health>();
                        health.Add(h);
                        enemyHealth.Add(h);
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
                flow.gameObject.AddComponent<BondSynergy>().Configure(player.GetComponent<PlayerStats>(), partner.GetComponent<PartnerAutoAttack>());
                flow.gameObject.AddComponent<ArenaAudio>().Configure(flow);
                flow.gameObject.AddComponent<ArenaHud>().Configure(flow);
                EditorSceneManager.SaveScene(scene, GameSceneFolder + sceneName + ".unity");
                AssetDatabase.SaveAssets();
                Debug.Log($"[ArenaSceneBuilder] Built {sceneName}: " + Roster(pockets));
            }

            static string Roster(PocketSpec[] pockets)
            {
                var counts = new Dictionary<Kind, int>();
                foreach (PocketSpec p in pockets)
                    foreach (Spawn s in p.Spawns)
                        counts[s.Kind] = counts.TryGetValue(s.Kind, out int c) ? c + 1 : 1;
                int Get(Kind k) => counts.TryGetValue(k, out int v) ? v : 0;
                return $"{Get(Kind.Physical)} physical + {Get(Kind.Ranged)} ranged + {Get(Kind.Digital)} digital + {Get(Kind.Fast)} fast digital in {pockets.Length} pockets.";
            }

            static string PrefabName(Kind kind) => kind switch
            {
                Kind.Physical => "PhysicalEnemy",
                Kind.Ranged => "RangedPhysicalEnemy",
                Kind.Digital => "DigitalEnemy",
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
            material.SetColor("_EmissionColor", tint * 3f);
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
            emission.rateOverTime = 2200f;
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
            light.shadowStrength = 0.85f;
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
            bloom.threshold.Override(0.85f);
            bloom.intensity.Override(0.75f);
            bloom.scatter.Override(0.7f);
            bloom.tint.Override(look.BloomTint);

            Override<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);

            var vignette = Override<Vignette>(profile);
            vignette.intensity.Override(0.3f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(look.Shadow);

            Override<ChromaticAberration>(profile).intensity.Override(0.06f);

            var color = Override<ColorAdjustments>(profile);
            color.contrast.Override(18f);
            color.saturation.Override(look.Saturation);
            color.postExposure.Override(0.2f);
            color.colorFilter.Override(look.ColorFilter);

            // Shadows pushed toward the sector's shadow hue, highlights toward its bloom tint.
            var split = Override<SplitToning>(profile);
            split.shadows.Override(Color.Lerp(Color.grey, look.Shadow * 4f, 0.6f));
            split.highlights.Override(Color.Lerp(Color.grey, look.BloomTint, 0.35f));
            split.balance.Override(-15f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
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
            l.intensity = intensity;
            l.range = range;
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
