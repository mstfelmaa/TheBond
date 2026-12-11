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
using UnityEngine.SceneManagement;

namespace TheBond.Managers.EditorTools
{
    public static class ArenaSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/Game/FirstArena.unity";

        [MenuItem("TheBond/Integration/Build First Arena")]
        public static void Build()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.38f, 0.45f);

            var lightObject = new GameObject("Directional Light");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var floor = new GameObject("Arena Floor");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground Collider";
            ground.transform.SetParent(floor.transform);
            ground.transform.localScale = new Vector3(2f, 1f, 2f);
            Object.DestroyImmediate(ground.GetComponent<MeshRenderer>());
            var floorModel = Load("Assets/Models/Environment/ENV_Floor_2x2.fbx");
            for (int x = -8; x <= 10; x += 2)
                for (int z = -8; z <= 10; z += 2)
                    Place(floorModel, "Floor", new Vector3(x, 0f, z), floor.transform);

            var walls = new GameObject("Perimeter");
            var wallModel = Load("Assets/Models/Environment/ENV_Wall_2x3.fbx");
            var cornerModel = Load("Assets/Models/Environment/ENV_Corner_2x2x3.fbx");
            var doorModel = Load("Assets/Models/Environment/ENV_SecurityDoor_2x3.fbx");
            for (int x = -8; x <= 10; x += 2)
            {
                Place(x == 2 ? doorModel : wallModel, "North Wall", new Vector3(x, 0f, 10f), walls.transform);
                Place(wallModel, "South Wall", new Vector3(x, 0f, -10f), walls.transform);
            }
            for (int z = -8; z <= 10; z += 2)
            {
                Place(wallModel, "West Wall", new Vector3(-10f, 0f, z), walls.transform, 90f);
                Place(wallModel, "East Wall", new Vector3(10f, 0f, z), walls.transform, 90f);
            }
            Place(cornerModel, "Corner", new Vector3(10f, 0f, 10f), walls.transform);
            Barrier(walls.transform, "North Collider", new Vector3(0f, 1.5f, 10f), new Vector3(20f, 3f, 0.3f));
            Barrier(walls.transform, "South Collider", new Vector3(0f, 1.5f, -10f), new Vector3(20f, 3f, 0.3f));
            Barrier(walls.transform, "West Collider", new Vector3(-10f, 1.5f, 0f), new Vector3(0.3f, 3f, 20f));
            Barrier(walls.transform, "East Collider", new Vector3(10f, 1.5f, 0f), new Vector3(0.3f, 3f, 20f));

            GameObject player = Place(Load("Assets/Prefabs/Player/Player.prefab"), "Player", new Vector3(0f, 0f, -2f), null);
            GameObject partner = Place(Load("Assets/Prefabs/Partner/DigitalPartner.prefab"), "DigitalPartner", new Vector3(-1.5f, 0f, -3f), null);
            partner.GetComponent<PartnerFollower>().SetFollowTarget(player.transform);

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.045f, 0.055f, 0.075f);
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
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[ArenaSceneBuilder] Built FirstArena with player, partner, six enemies and environment kit.");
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
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            if (parent != null) instance.transform.SetParent(parent, true);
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
