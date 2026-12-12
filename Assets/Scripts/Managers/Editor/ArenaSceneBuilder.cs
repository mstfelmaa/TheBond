using System.Collections.Generic;
using TheBond.Enemies;
using TheBond.Managers;
using TheBond.Partner;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TheBond.Managers.EditorTools
{
    public static class ArenaSceneBuilder
    {
        const string GameSceneFolder = "Assets/Scenes/Game/";
        const string VolumeProfilePath = "Assets/Scenes/Game/FirstArenaVolumeProfile.asset";
        const string MaterialFolder = "Assets/Scenes/Game/Materials";
        const string Env = "Assets/Models/Environment/";

        static readonly Color Cyan = new Color(0.2f, 0.9f, 1f);
        static readonly Color SoftCyan = new Color(0.3f, 0.85f, 1f);
        static readonly Color Purple = new Color(0.68f, 0.35f, 1f);
        static readonly Color Amber = new Color(1f, 0.6f, 0.2f);

        // Data pillar accents: cyan strips sit on the Unity +/-Z faces, purple on +/-X. The 45 degree camera
        // looks along +X+Z, so yaw 45 turns a cyan face toward it and yaw -45 a purple one.
        const float CyanPillarYaw = 45f;
        const float PurplePillarYaw = -45f;

        /// <summary>Builds all three arenas and registers them, in order, in Build Settings.</summary>
        [MenuItem("TheBond/Integration/Build All Arenas")]
        public static void Build()
        {
            BuildFirstArena();
            BuildSecondArena();
            BuildThirdArena();
            RegisterBuildScenes();
            Debug.Log("[ArenaSceneBuilder] Built FirstArena, SecondArena and ThirdArena and registered them in Build Settings.");
        }

        static void RegisterBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            foreach (string name in new[] { "FirstArena", "SecondArena", "ThirdArena" })
                scenes.Add(new EditorBuildSettingsScene(GameSceneFolder + name + ".unity", true));
            // Keep any other scene that was already listed, after the arenas and disabled, so builds start in FirstArena.
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
                if (!existing.path.StartsWith(GameSceneFolder))
                    scenes.Add(new EditorBuildSettingsScene(existing.path, false));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ---------------------------------------------------------------- Sector 01: Entry
        [MenuItem("TheBond/Integration/Build Arena/01 First Arena")]
        public static void BuildFirstArena()
        {
            var arena = new ArenaBuild("SECTOR 01 // ENTRY", "SecondArena", false,
                new[] { new Vector2Int(-6, 4), new Vector2Int(-4, -2), new Vector2Int(-2, -6), new Vector2Int(2, 2),
                        new Vector2Int(4, -6), new Vector2Int(6, 6), new Vector2Int(8, -2), new Vector2Int(0, 8) });
            Transform d = arena.Dressing;
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(3.6f, 0f, 9.2f), d, 180f);
            PlaceProp(Load(Env + "ENV_DataPillar_1x1x3.fbx"), "Data Pillar", new Vector3(-2.6f, 0f, 9.2f), d, CyanPillarYaw);
            PlaceProp(Load(Env + "ENV_DataPillar_1x1x3.fbx"), "Data Pillar", new Vector3(6.8f, 0f, 9.2f), d, CyanPillarYaw);
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rack, "Server Rack", new Vector3(-4.2f, 0f, 9.35f), d);
            PlaceProp(rack, "Server Rack", new Vector3(-5.3f, 0f, 9.35f), d);
            PlaceProp(rack, "Server Rack", new Vector3(9.35f, 0f, 4.2f), d, 90f);
            PlaceProp(rack, "Server Rack", new Vector3(9.35f, 0f, -3.2f), d, 90f);
            // Symmetrical low cover: two forward and two rear barricades mirrored across X = 0.
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            PlaceProp(barricade, "Barricade", new Vector3(-4f, 0f, 2.5f), d);
            PlaceProp(barricade, "Barricade", new Vector3(4f, 0f, 2.5f), d);
            PlaceProp(barricade, "Barricade", new Vector3(-5f, 0f, -5.5f), d);
            PlaceProp(barricade, "Barricade", new Vector3(5f, 0f, -5.5f), d);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            PlaceProp(crate, "Industrial Crate", new Vector3(-8.9f, 0f, -3.4f), d, -10f);
            PlaceProp(crate, "Industrial Crate", new Vector3(8.9f, 0f, -6.2f), d, 10f);
            PlaceProp(crate, "Industrial Crate", new Vector3(9.2f, 0f, 7.6f), d);
            PlaceProp(crate, "Industrial Crate", new Vector3(3.6f, 0f, -9f), d);
            PlaceProp(crate, "Industrial Crate", new Vector3(-3.6f, 0f, -9f), d);
            Transform l = arena.Lights;
            PointLight(l, "Terminal Glow", new Vector3(3.6f, 1.3f, 8.7f), SoftCyan, 1.4f, 3f);
            PointLight(l, "Data Pillar Glow", new Vector3(-2.6f, 2.2f, 8.5f), SoftCyan, 1.2f, 3.5f);
            PointLight(l, "Data Pillar Glow", new Vector3(6.8f, 2.2f, 8.5f), SoftCyan, 1.2f, 3.5f);
            arena.Finish(new Vector3(0f, 0f, -2f),
                new[] { new Vector3(-7f, 0f, 6f), new Vector3(7f, 0f, 6f), new Vector3(6f, 0f, -7f) },
                new[] { new Vector3(-7f, 0f, -7f), new Vector3(0f, 0f, 8f), new Vector3(8f, 0f, 0f) },
                "FirstArena");
        }

        // ---------------------------------------------------------------- Sector 02: Server Corridor
        [MenuItem("TheBond/Integration/Build Arena/02 Second Arena")]
        public static void BuildSecondArena()
        {
            var arena = new ArenaBuild("SECTOR 02 // SERVER CORRIDOR", "ThirdArena", false,
                new[] { new Vector2Int(0, -4), new Vector2Int(2, -2), new Vector2Int(0, 0), new Vector2Int(2, 2),
                        new Vector2Int(0, 4), new Vector2Int(2, 6), new Vector2Int(-4, 8), new Vector2Int(6, 8),
                        new Vector2Int(-6, -6), new Vector2Int(8, -6) });
            Transform d = arena.Dressing;
            // Four rack rows (Z -1..5) form two server aisles on each side of an open central lane.
            var rack = Load(Env + "ENV_ServerRack_1x0p7x2p2.fbx");
            foreach (float x in new[] { -7f, -4f, 4f, 7f })
                for (float z = -0.5f; z <= 4.5f; z += 1f)
                    PlaceProp(rack, "Server Rack", new Vector3(x, 0f, z), d, x < 0f ? 90f : -90f);
            // Alternating cyan / purple data pillars cap each row end.
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            Transform l = arena.Lights;
            int index = 0;
            foreach (float z in new[] { -2f, 6f })
                foreach (float x in new[] { -7f, -4f, 4f, 7f })
                {
                    bool cyan = index++ % 2 == 0;
                    PlaceProp(pillar, cyan ? "Data Pillar (Cyan)" : "Data Pillar (Purple)", new Vector3(x, 0f, z), d, cyan ? CyanPillarYaw : PurplePillarYaw);
                    PointLight(l, "Data Pillar Glow", new Vector3(x, 2.2f, z - 0.8f), cyan ? SoftCyan : Purple, 1.1f, 3.2f);
                }
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            PlaceProp(barricade, "Barricade", new Vector3(-1.5f, 0f, 1.5f), d);
            PlaceProp(barricade, "Barricade", new Vector3(1.5f, 0f, 4.5f), d);
            PlaceProp(barricade, "Barricade", new Vector3(-6f, 0f, -5.5f), d);
            PlaceProp(barricade, "Barricade", new Vector3(6f, 0f, -5.5f), d);
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            PlaceProp(crate, "Industrial Crate", new Vector3(-8.9f, 0f, -8.9f), d, 12f);
            PlaceProp(crate, "Industrial Crate", new Vector3(8.9f, 0f, -8.9f), d, -8f);
            PlaceProp(crate, "Industrial Crate", new Vector3(5.5f, 0f, 8.9f), d);
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Door Terminal", new Vector3(3.6f, 0f, 9.2f), d, 180f);
            PointLight(l, "Terminal Glow", new Vector3(3.6f, 1.3f, 8.7f), SoftCyan, 1.4f, 3f);
            arena.Finish(new Vector3(0f, 0f, -4f),
                new[] { new Vector3(-8.6f, 0f, 8f), new Vector3(8.6f, 0f, 8f), new Vector3(-8.6f, 0f, -7.5f), new Vector3(8.6f, 0f, -7.5f) },
                new[] { new Vector3(-5.5f, 0f, 3f), new Vector3(5.5f, 0f, 3f), new Vector3(0f, 0f, 8f), new Vector3(2.5f, 0f, -8.5f) },
                "SecondArena");
        }

        // ---------------------------------------------------------------- Sector 03: Containment Chamber
        [MenuItem("TheBond/Integration/Build Arena/03 Third Arena")]
        public static void BuildThirdArena()
        {
            var arena = new ArenaBuild("SECTOR 03 // CONTAINMENT", "FirstArena", true,
                new[] { new Vector2Int(0, 6), new Vector2Int(2, 6), new Vector2Int(0, 2), new Vector2Int(2, 0),
                        new Vector2Int(-4, -2), new Vector2Int(6, -2), new Vector2Int(-6, 6), new Vector2Int(8, 6) });
            Transform d = arena.Dressing;
            Transform l = arena.Lights;
            // Rescue objective: the capsule holding the partner's physical body, central-north in front of the door.
            PlaceProp(Load(Env + "ENV_ContainmentCapsule.fbx"), "Containment Capsule (Rescue Objective)", new Vector3(0f, 0f, 7f), d);
            PointLight(l, "Capsule Glow", new Vector3(0f, 1.8f, 6.3f), Cyan, 6f, 7f);
            PointLight(l, "Capsule Under Glow", new Vector3(0f, 0.4f, 5.9f), Cyan, 2.5f, 3.5f);
            var pillar = Load(Env + "ENV_DataPillar_1x1x3.fbx");
            foreach (Vector3 p in new[] { new Vector3(-2.2f, 0f, 7.4f), new Vector3(2.2f, 0f, 7.4f), new Vector3(-4.5f, 0f, 8.8f), new Vector3(4.5f, 0f, 8.8f) })
            {
                PlaceProp(pillar, "Data Pillar", p, d, CyanPillarYaw);
                PointLight(l, "Data Pillar Glow", p + new Vector3(0f, 2.2f, -0.8f), SoftCyan, 1.3f, 3.5f);
            }
            PlaceProp(Load(Env + "ENV_Terminal.fbx"), "Capsule Terminal", new Vector3(-6.5f, 0f, 8.9f), d, 180f);
            PointLight(l, "Terminal Glow", new Vector3(-6.5f, 1.3f, 8.4f), SoftCyan, 1.4f, 3f);
            // Tactical barricade ring around the chamber centre, open to the south where the operative enters.
            var barricade = Load(Env + "ENV_Barricade_2x1.fbx");
            Vector3 ringCentre = new Vector3(0f, 0f, 0.5f);
            foreach (float angle in new[] { 30f, 90f, 150f, 210f, 330f })
            {
                float rad = angle * Mathf.Deg2Rad;
                Vector3 position = ringCentre + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * 4.5f;
                PlaceProp(barricade, "Barricade (Ring)", position, d, -(angle + 90f));
            }
            var crate = Load(Env + "ENV_IndustrialCrate_1x1x0p8.fbx");
            PlaceProp(crate, "Industrial Crate", new Vector3(8.9f, 0f, 3f), d, 8f);
            PlaceProp(crate, "Industrial Crate", new Vector3(-8.9f, 0f, 3f), d, -8f);
            PlaceProp(crate, "Industrial Crate", new Vector3(8.9f, 0f, -8.9f), d);
            arena.Finish(new Vector3(0f, 0f, -7.5f),
                new[] { new Vector3(-8.5f, 0f, 8.5f), new Vector3(8.5f, 0f, 8.5f), new Vector3(-8.5f, 0f, -1f), new Vector3(8.5f, 0f, -1f), new Vector3(0f, 0f, 1f) },
                new[] { new Vector3(-6f, 0f, 4.5f), new Vector3(6f, 0f, 4.5f), new Vector3(-7f, 0f, -6f), new Vector3(7f, 0f, -6f), new Vector3(0f, 0f, 9f) },
                "ThirdArena");
        }

        /// <summary>Shared arena shell: lighting, floor, skirt, perimeter, door, camera, volume, actors, flow, audio, HUD.</summary>
        sealed class ArenaBuild
        {
            readonly Scene scene;
            readonly string sectorTitle;
            readonly string nextScene;
            readonly bool finalSector;
            public readonly Transform Dressing;
            public readonly Transform Lights;

            public ArenaBuild(string sectorTitle, string nextScene, bool finalSector, Vector2Int[] detailTiles)
            {
                this.sectorTitle = sectorTitle;
                this.nextScene = nextScene;
                this.finalSector = finalSector;
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                // Moody facility lighting: dark cool ambient, angled cool key light, soft unshadowed fill
                // from the opposite azimuth so dark robots and racks still read out of shadow.
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.12f, 0.15f, 0.22f);
                Directional("Directional Light", new Color(0.72f, 0.82f, 1f), 0.95f, Quaternion.Euler(58f, -35f, 0f), true);
                Directional("Fill Light", new Color(0.55f, 0.66f, 0.9f), 0.35f, Quaternion.Euler(35f, 145f, 0f), false);

                var floor = new GameObject("Arena Floor");
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground Collider";
                ground.transform.SetParent(floor.transform);
                ground.transform.localScale = new Vector3(2f, 1f, 2f);
                Object.DestroyImmediate(ground.GetComponent<MeshRenderer>());
                var floorModel = Load(Env + "ENV_Floor_2x2.fbx");
                var floorDetailModel = Load(Env + "ENV_FloorDetail_2x2.fbx");
                // Detail tiles share ENV_Floor_2x2's pivot and flat Z 0 top; a fixed scatter breaks repetition.
                var details = new HashSet<Vector2Int>(detailTiles);
                for (int x = -8; x <= 10; x += 2)
                    for (int z = -8; z <= 10; z += 2)
                    {
                        bool detail = details.Contains(new Vector2Int(x, z));
                        Place(detail ? floorDetailModel : floorModel, detail ? "Floor Detail" : "Floor", new Vector3(x, 0f, z), floor.transform);
                    }
                BuildSkirt();

                // Kit models extend toward Unity -X/-Z from their root, so each edge uses the yaw that keeps
                // the 0.18 m wall inside the 20 x 20 m footprint with its detail side facing the arena.
                var walls = new GameObject("Perimeter");
                var wallModel = Load(Env + "ENV_Wall_2x3.fbx");
                var cornerModel = Load(Env + "ENV_Corner_2x2x3.fbx");
                var doorModel = Load(Env + "ENV_SecurityDoor_2x3.fbx");
                for (int i = -6; i <= 8; i += 2)
                {
                    Place(i == 2 ? doorModel : wallModel, i == 2 ? "North Security Door" : "North Wall", new Vector3(i, 0f, 10f), walls.transform);
                    Place(wallModel, "South Wall", new Vector3(i - 2, 0f, -10f), walls.transform, 180f);
                    Place(wallModel, "West Wall", new Vector3(-10f, 0f, i), walls.transform, -90f);
                    Place(wallModel, "East Wall", new Vector3(10f, 0f, i - 2), walls.transform, 90f);
                }
                Place(cornerModel, "Corner NE", new Vector3(10f, 0f, 10f), walls.transform);
                Place(cornerModel, "Corner NW", new Vector3(-10f, 0f, 10f), walls.transform, -90f);
                Place(cornerModel, "Corner SE", new Vector3(10f, 0f, -10f), walls.transform, 90f);
                Place(cornerModel, "Corner SW", new Vector3(-10f, 0f, -10f), walls.transform, 180f);
                Barrier(walls.transform, "North Collider", new Vector3(0f, 1.5f, 10f), new Vector3(20f, 3f, 0.3f));
                Barrier(walls.transform, "South Collider", new Vector3(0f, 1.5f, -10f), new Vector3(20f, 3f, 0.3f));
                Barrier(walls.transform, "West Collider", new Vector3(-10f, 1.5f, 0f), new Vector3(0.3f, 3f, 20f));
                Barrier(walls.transform, "East Collider", new Vector3(10f, 1.5f, 0f), new Vector3(0.3f, 3f, 20f));

                Dressing = new GameObject("Set Dressing").transform;
                Lights = new GameObject("Accent Lights").transform;
                PointLight(Lights, "Security Door Glow", new Vector3(1f, 2.4f, 9.2f), Amber, 1.8f, 4f);
            }

            public void Finish(Vector3 playerSpawn, Vector3[] physicalSpawns, Vector3[] digitalSpawns, string sceneName)
            {
                GameObject player = Place(Load("Assets/Prefabs/Player/Player.prefab"), "Player", playerSpawn, null);
                GameObject partner = Place(Load("Assets/Prefabs/Partner/DigitalPartner.prefab"), "DigitalPartner", playerSpawn + new Vector3(-1.5f, 0f, -1f), null);
                partner.GetComponent<PartnerFollower>().SetFollowTarget(player.transform);

                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.02f, 0.025f, 0.035f);
                cameraObject.AddComponent<AudioListener>();
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                var volume = new GameObject("Global Volume").AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 1f;
                volume.sharedProfile = BuildVolumeProfile();
                var rig = cameraObject.AddComponent<TopDownCameraRig>();
                rig.Target = player.transform;
                rig.SnapToTarget();
                player.GetComponent<PlayerMotor>().CameraTransform = cameraObject.transform;
                player.GetComponent<PlayerAim>().AimCamera = camera;

                var enemyRoot = new GameObject("Enemies");
                var enemyHealth = new List<Health>();
                GameObject physical = Load("Assets/Prefabs/Enemies/PhysicalEnemy.prefab");
                GameObject digital = Load("Assets/Prefabs/Enemies/DigitalEnemy.prefab");
                foreach (Vector3 position in physicalSpawns)
                {
                    GameObject enemy = Place(physical, "PhysicalEnemy", position, enemyRoot.transform);
                    enemy.GetComponent<EnemyPursuer>().SetTarget(player.transform);
                    enemyHealth.Add(enemy.GetComponent<Health>());
                }
                foreach (Vector3 position in digitalSpawns)
                {
                    GameObject enemy = Place(digital, "DigitalEnemy", position, enemyRoot.transform);
                    enemy.GetComponent<EnemyPursuer>().SetTarget(partner.transform);
                    enemyHealth.Add(enemy.GetComponent<Health>());
                }

                var flow = new GameObject("Arena Flow").AddComponent<ArenaFlow>();
                flow.Configure(player.GetComponent<Health>(), enemyHealth.ToArray());
                flow.ConfigureSector(sectorTitle, nextScene, finalSector);
                flow.gameObject.AddComponent<ArenaAudio>().Configure(flow);
                flow.gameObject.AddComponent<ArenaHud>().Configure(flow);
                EditorSceneManager.SaveScene(scene, GameSceneFolder + sceneName + ".unity");
                AssetDatabase.SaveAssets();
                Debug.Log($"[ArenaSceneBuilder] Built {sceneName}: {physicalSpawns.Length} physical + {digitalSpawns.Length} digital enemies.");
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

            // Dark industrial floor frame outside the walls, so the arena sits inside a larger facility
            // instead of floating in a void. Visual only: no colliders.
            static void BuildSkirt()
            {
                var skirt = new GameObject("Outer Floor Skirt");
                Material slab = SkirtMaterial("M_ArenaSkirt", new Color(0.055f, 0.062f, 0.078f), Color.black, 0.35f);
                Material trim = SkirtMaterial("M_ArenaSkirtTrim", new Color(0.04f, 0.12f, 0.14f), new Color(0.05f, 0.35f, 0.45f), 0.6f);
                const float inner = 10f, width = 8f, outer = inner + width;
                Slab(skirt.transform, "Skirt North", new Vector3(0f, -0.11f, inner + width / 2f), new Vector3(outer * 2f, 0.2f, width), slab);
                Slab(skirt.transform, "Skirt South", new Vector3(0f, -0.11f, -inner - width / 2f), new Vector3(outer * 2f, 0.2f, width), slab);
                Slab(skirt.transform, "Skirt West", new Vector3(-inner - width / 2f, -0.11f, 0f), new Vector3(width, 0.2f, inner * 2f), slab);
                Slab(skirt.transform, "Skirt East", new Vector3(inner + width / 2f, -0.11f, 0f), new Vector3(width, 0.2f, inner * 2f), slab);
                // Thin service-light strip running around the skirt a metre outside the walls.
                const float t = 11.2f, strip = 0.08f;
                Slab(skirt.transform, "Skirt Trim North", new Vector3(0f, -0.005f, t), new Vector3(t * 2f + strip, 0.02f, strip), trim);
                Slab(skirt.transform, "Skirt Trim South", new Vector3(0f, -0.005f, -t), new Vector3(t * 2f + strip, 0.02f, strip), trim);
                Slab(skirt.transform, "Skirt Trim West", new Vector3(-t, -0.005f, 0f), new Vector3(strip, 0.02f, t * 2f), trim);
                Slab(skirt.transform, "Skirt Trim East", new Vector3(t, -0.005f, 0f), new Vector3(strip, 0.02f, t * 2f), trim);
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

            static Material SkirtMaterial(string name, Color baseColor, Color emission, float smoothness)
            {
                if (!AssetDatabase.IsValidFolder(MaterialFolder))
                    AssetDatabase.CreateFolder("Assets/Scenes/Game", "Materials");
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
        }

        static VolumeProfile BuildVolumeProfile()
        {
            // Reuse the saved profile (keeps its GUID) and overwrite its settings on every rebuild.
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            var bloom = Override<Bloom>(profile);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(new Color(0.75f, 0.92f, 1f));

            Override<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);

            var vignette = Override<Vignette>(profile);
            vignette.intensity.Override(0.25f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(new Color(0.01f, 0.02f, 0.04f));

            var color = Override<ColorAdjustments>(profile);
            color.contrast.Override(12f);
            color.saturation.Override(-6f);
            color.postExposure.Override(0.15f);
            color.colorFilter.Override(new Color(0.92f, 0.97f, 1f));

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
