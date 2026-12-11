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
        const string ScenePath = "Assets/Scenes/Game/FirstArena.unity";
        const string VolumeProfilePath = "Assets/Scenes/Game/FirstArenaVolumeProfile.asset";

        [MenuItem("TheBond/Integration/Build First Arena")]
        public static void Build()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Moody facility lighting: dark cool ambient, angled cool key light, focal point lights below.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.12f, 0.15f, 0.22f);

            var lightObject = new GameObject("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.72f, 0.82f, 1f);
            light.intensity = 0.95f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            lightObject.transform.rotation = Quaternion.Euler(58f, -35f, 0f);

            var floor = new GameObject("Arena Floor");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground Collider";
            ground.transform.SetParent(floor.transform);
            ground.transform.localScale = new Vector3(2f, 1f, 2f);
            Object.DestroyImmediate(ground.GetComponent<MeshRenderer>());
            var floorModel = Load("Assets/Models/Environment/ENV_Floor_2x2.fbx");
            var floorDetailModel = Load("Assets/Models/Environment/ENV_FloorDetail_2x2.fbx");
            // Detail tiles share ENV_Floor_2x2's pivot and flat Z 0 top; a fixed scatter breaks repetition.
            var detailTiles = new HashSet<Vector2Int>
            {
                new Vector2Int(-6, 4), new Vector2Int(-4, -2), new Vector2Int(-2, -6), new Vector2Int(2, 2),
                new Vector2Int(4, -6), new Vector2Int(6, 6), new Vector2Int(8, -2), new Vector2Int(0, 8),
            };
            for (int x = -8; x <= 10; x += 2)
                for (int z = -8; z <= 10; z += 2)
                {
                    bool detail = detailTiles.Contains(new Vector2Int(x, z));
                    Place(detail ? floorDetailModel : floorModel, detail ? "Floor Detail" : "Floor", new Vector3(x, 0f, z), floor.transform);
                }

            // Kit models extend toward Unity -X/-Z from their root, so each edge uses the yaw that keeps
            // the 0.18 m wall inside the 20 x 20 m footprint with its detail side facing the arena.
            var walls = new GameObject("Perimeter");
            var wallModel = Load("Assets/Models/Environment/ENV_Wall_2x3.fbx");
            var cornerModel = Load("Assets/Models/Environment/ENV_Corner_2x2x3.fbx");
            var doorModel = Load("Assets/Models/Environment/ENV_SecurityDoor_2x3.fbx");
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

            // Rescue objective and set dressing. Tall props stay on the north/east (camera background)
            // edges; spawn points, the centre lanes and the west/south foreground stay clear.
            var dressing = new GameObject("Set Dressing");
            PlaceProp(Load("Assets/Models/Environment/ENV_ContainmentCapsule.fbx"), "Containment Capsule (Rescue Objective)", new Vector3(2.6f, 0f, 9.05f), dressing.transform);
            PlaceProp(Load("Assets/Models/Environment/ENV_Terminal.fbx"), "Capsule Terminal", new Vector3(5f, 0f, 9.2f), dressing.transform, 180f);
            var pillarModel = Load("Assets/Models/Environment/ENV_DataPillar_1x1x3.fbx");
            PlaceProp(pillarModel, "Data Pillar", new Vector3(-2.6f, 0f, 9.2f), dressing.transform);
            PlaceProp(pillarModel, "Data Pillar", new Vector3(6.8f, 0f, 9.2f), dressing.transform);
            var rackModel = Load("Assets/Models/Environment/ENV_ServerRack_1x0p7x2p2.fbx");
            PlaceProp(rackModel, "Server Rack", new Vector3(-4.2f, 0f, 9.35f), dressing.transform);
            PlaceProp(rackModel, "Server Rack", new Vector3(-5.3f, 0f, 9.35f), dressing.transform);
            PlaceProp(rackModel, "Server Rack", new Vector3(9.35f, 0f, 4.2f), dressing.transform, 90f);
            PlaceProp(rackModel, "Server Rack", new Vector3(9.35f, 0f, -3.2f), dressing.transform, 90f);
            var crateModel = Load("Assets/Models/Environment/ENV_IndustrialCrate_1x1x0p8.fbx");
            PlaceProp(crateModel, "Industrial Crate", new Vector3(9.2f, 0f, 7.6f), dressing.transform);
            PlaceProp(crateModel, "Industrial Crate", new Vector3(9.2f, 0f, -5.6f), dressing.transform, 15f);
            PlaceProp(crateModel, "Industrial Crate", new Vector3(-8.9f, 0f, -3.4f), dressing.transform, -10f);
            PlaceProp(crateModel, "Industrial Crate", new Vector3(3.6f, 0f, -9f), dressing.transform);
            var barricadeModel = Load("Assets/Models/Environment/ENV_Barricade_2x1.fbx");
            PlaceProp(barricadeModel, "Barricade", new Vector3(-4f, 0f, 2.5f), dressing.transform);
            PlaceProp(barricadeModel, "Barricade", new Vector3(4.5f, 0f, 3f), dressing.transform);
            PlaceProp(barricadeModel, "Barricade", new Vector3(3.5f, 0f, -4.5f), dressing.transform, 90f);
            PlaceProp(barricadeModel, "Barricade", new Vector3(-5.5f, 0f, -5.5f), dressing.transform);

            var accentLights = new GameObject("Accent Lights");
            PointLight(accentLights.transform, "Capsule Glow", new Vector3(2.6f, 1.6f, 8.6f), new Color(0.2f, 0.9f, 1f), 3.2f, 5.5f);
            PointLight(accentLights.transform, "Terminal Glow", new Vector3(5f, 1.3f, 8.7f), new Color(0.3f, 0.85f, 1f), 1.4f, 3f);
            PointLight(accentLights.transform, "Data Pillar Glow", new Vector3(-2.6f, 2.2f, 8.5f), new Color(0.3f, 0.85f, 1f), 1.2f, 3.5f);
            PointLight(accentLights.transform, "Data Pillar Glow", new Vector3(6.8f, 2.2f, 8.5f), new Color(0.3f, 0.85f, 1f), 1.2f, 3.5f);
            PointLight(accentLights.transform, "Security Door Glow", new Vector3(1f, 2.4f, 9.2f), new Color(1f, 0.6f, 0.2f), 1.8f, 4f);

            GameObject player = Place(Load("Assets/Prefabs/Player/Player.prefab"), "Player", new Vector3(0f, 0f, -2f), null);
            GameObject partner = Place(Load("Assets/Prefabs/Partner/DigitalPartner.prefab"), "DigitalPartner", new Vector3(-1.5f, 0f, -3f), null);
            partner.GetComponent<PartnerFollower>().SetFollowTarget(player.transform);

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.045f, 0.055f, 0.075f);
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
            Vector3[] physicalSpawns = { new Vector3(-7f, 0f, 6f), new Vector3(7f, 0f, 6f), new Vector3(6f, 0f, -7f) };
            Vector3[] digitalSpawns = { new Vector3(-7f, 0f, -7f), new Vector3(0f, 0f, 8f), new Vector3(8f, 0f, 0f) };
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
            flow.gameObject.AddComponent<ArenaAudio>().Configure(flow);
            flow.gameObject.AddComponent<ArenaHud>().Configure(flow);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaSceneBuilder] Built FirstArena with player, partner, six enemies, dressed environment kit, lighting, post-processing, audio and HUD.");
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
