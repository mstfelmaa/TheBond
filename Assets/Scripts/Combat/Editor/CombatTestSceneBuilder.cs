using System.IO;
using TheBond.Combat.Fixtures;
using TheBond.Enemies;
using TheBond.Partner;
using TheBond.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheBond.Combat.EditorTools
{
    /// <summary>
    /// Regenerates COMBAT's placeholder prefabs and the CombatTest scene from primitives.
    /// Menu: TheBond/Combat/Rebuild CombatTest. Batch mode:
    /// -executeMethod TheBond.Combat.EditorTools.CombatTestSceneBuilder.BuildAll
    /// Saving over an existing prefab path keeps its GUID, so references survive a rebuild.
    /// </summary>
    public static class CombatTestSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Development/CombatTest.unity";
        public const string PhysicalEnemyPath = "Assets/Prefabs/Enemies/PhysicalEnemy.prefab";
        public const string DigitalEnemyPath = "Assets/Prefabs/Enemies/DigitalEnemy.prefab";
        public const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";
        public const string PlayerFixturePath = "Assets/Prefabs/Combat/Fixtures/PlayerFixture.prefab";
        const string MaterialFolder = "Assets/Prefabs/Combat/Materials";

        static readonly Color PhysicalRed = new Color(0.9f, 0.18f, 0.12f);
        static readonly Color DigitalPurple = new Color(0.62f, 0.2f, 0.95f);
        static readonly Color PartnerCyan = new Color(0.1f, 0.9f, 1f);
        static readonly Color FixtureGray = new Color(0.75f, 0.75f, 0.78f);
        static readonly Color FloorGraphite = new Color(0.16f, 0.17f, 0.19f);

        [MenuItem("TheBond/Combat/Rebuild CombatTest")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/Prefabs/Combat/Fixtures");
            EnsureFolder(MaterialFolder);
            EnsureFolder("Assets/Prefabs/Enemies");
            EnsureFolder("Assets/Prefabs/Partner");
            EnsureFolder("Assets/Scenes/Development");

            Material red = GetMaterial("M_PhysicalEnemy", PhysicalRed, false);
            Material purple = GetMaterial("M_DigitalEnemy", DigitalPurple, true);
            Material cyan = GetMaterial("M_DigitalPartner", PartnerCyan, true);
            Material gray = GetMaterial("M_PlayerFixture", FixtureGray, false);
            Material floor = GetMaterial("M_ArenaFloor", FloorGraphite, false);

            GameObject physicalEnemy = BuildActorPrefab(PhysicalEnemyPath, "PhysicalEnemy", PrimitiveType.Cube, new Vector3(0.9f, 1.6f, 0.9f), red, go =>
            {
                AddHealth(go, 30f, DamageDomain.Physical);
                var pursuer = go.AddComponent<EnemyPursuer>();
                SetFloat(pursuer, "moveSpeed", 3.2f);
                SetFloat(pursuer, "stoppingDistance", 1.3f);
                var attack = go.AddComponent<EnemyContactAttack>();
                SetFloat(attack, "damage", 10f);
                SetFloat(attack, "attackInterval", 1f);
                go.AddComponent<EnemyDeathHandler>();
            });

            GameObject digitalEnemy = BuildActorPrefab(DigitalEnemyPath, "DigitalEnemy", PrimitiveType.Sphere, new Vector3(1f, 1f, 1f), purple, go =>
            {
                AddHealth(go, 50f, DamageDomain.Digital);
                var pursuer = go.AddComponent<EnemyPursuer>();
                SetFloat(pursuer, "moveSpeed", 2.6f);
                SetFloat(pursuer, "stoppingDistance", 1.4f);
                // First demo: digital enemies pursue the partner but do not damage it (AGENTS.md section 4).
                var attack = go.AddComponent<EnemyContactAttack>();
                SetBool(attack, "dealsDamage", false);
                go.AddComponent<EnemyDeathHandler>();
            });

            GameObject partner = BuildActorPrefab(PartnerPath, "DigitalPartner", PrimitiveType.Capsule, new Vector3(0.7f, 0.9f, 0.7f), cyan, go =>
            {
                AddHealth(go, 100f, DamageDomain.Digital);
                var follower = go.AddComponent<PartnerFollower>();
                var beam = go.AddComponent<LineRenderer>();
                beam.sharedMaterial = cyan;
                beam.startWidth = beam.endWidth = 0.08f;
                beam.useWorldSpace = true;
                beam.positionCount = 2;
                beam.shadowCastingMode = ShadowCastingMode.Off;
                beam.enabled = false;
                var auto = go.AddComponent<PartnerAutoAttack>();
                SetReference(auto, "ownHealth", go.GetComponent<Health>());
                SetReference(auto, "follower", follower);
                SetReference(auto, "beam", beam);
            });

            GameObject playerFixture = BuildActorPrefab(PlayerFixturePath, "PlayerFixture", PrimitiveType.Capsule, new Vector3(0.8f, 0.9f, 0.8f), gray, go =>
            {
                AddHealth(go, 1000f, DamageDomain.Physical);
                go.AddComponent<FixtureMover>();
                go.AddComponent<PhysicalDamageFixture>();
            });

            BuildScene(floor, physicalEnemy, digitalEnemy, partner, playerFixture);
            AssetDatabase.SaveAssets();
            Debug.Log("[CombatTestSceneBuilder] Rebuilt CombatTest scene and COMBAT placeholder prefabs.");
        }

        static void BuildScene(Material floorMat, GameObject physicalEnemy, GameObject digitalEnemy, GameObject partner, GameObject playerFixture)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.36f, 0.4f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 11.5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.08f);
            camGo.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            camGo.transform.position = camGo.transform.rotation * new Vector3(0f, 0f, -30f);

            var arena = GameObject.CreatePrimitive(PrimitiveType.Plane);
            arena.name = "ArenaFloor_20x20";
            arena.transform.localScale = new Vector3(2f, 1f, 2f);
            arena.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            GameObject player = Instantiate(playerFixture, "PlayerFixture", new Vector3(0f, 0f, -2f));
            GameObject partnerInstance = Instantiate(partner, "DigitalPartner", new Vector3(-1.5f, 0f, -3f));
            var follower = partnerInstance.GetComponent<PartnerFollower>();
            SetReference(follower, "followTarget", player.transform);

            var root = new GameObject("Enemies");
            Vector3[] physicalSpawns = { new Vector3(-8f, 0f, 8f), new Vector3(8f, 0f, 8f), new Vector3(8f, 0f, -8f) };
            for (int i = 0; i < physicalSpawns.Length; i++)
            {
                GameObject e = Instantiate(physicalEnemy, $"PhysicalEnemy_{i + 1}", physicalSpawns[i]);
                e.transform.SetParent(root.transform, true);
                SetReference(e.GetComponent<EnemyPursuer>(), "target", player.transform);
            }

            Vector3[] digitalSpawns = { new Vector3(-8f, 0f, -8f), new Vector3(0f, 0f, 9f), new Vector3(9f, 0f, 0f) };
            for (int i = 0; i < digitalSpawns.Length; i++)
            {
                GameObject e = Instantiate(digitalEnemy, $"DigitalEnemy_{i + 1}", digitalSpawns[i]);
                e.transform.SetParent(root.transform, true);
                SetReference(e.GetComponent<EnemyPursuer>(), "target", partnerInstance.transform);
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        static GameObject Instantiate(GameObject prefab, string name, Vector3 position)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.position = position;
            return go;
        }

        /// <summary>Root at the feet (pivot on the floor), primitive body as a child so art can replace it later.</summary>
        static GameObject BuildActorPrefab(string path, string name, PrimitiveType shape, Vector3 bodyScale, Material material, System.Action<GameObject> configure)
        {
            var root = new GameObject(name);
            var body = GameObject.CreatePrimitive(shape);
            body.name = "Body_Placeholder";
            body.transform.SetParent(root.transform, false);
            float halfHeight = shape == PrimitiveType.Capsule ? bodyScale.y : bodyScale.y * 0.5f;
            body.transform.localPosition = new Vector3(0f, halfHeight, 0f);
            body.transform.localScale = bodyScale;
            body.GetComponent<MeshRenderer>().sharedMaterial = material;

            // Small "nose" so facing direction is readable from the camera.
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Facing_Indicator";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(root.transform, false);
            nose.transform.localPosition = new Vector3(0f, halfHeight * 1.2f, bodyScale.z * 0.55f);
            nose.transform.localScale = new Vector3(0.2f, 0.2f, 0.3f);
            nose.GetComponent<MeshRenderer>().sharedMaterial = material;

            configure(root);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Material GetMaterial(string name, Color color, bool emissive)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.color = color;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 0.6f);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void SetReference(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void AddHealth(GameObject go, float max, DamageDomain domain)
        {
            var health = go.AddComponent<Health>();
            var so = new SerializedObject(health);
            so.FindProperty("maxHealth").floatValue = max;
            so.FindProperty("domain").enumValueIndex = (int)domain;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
