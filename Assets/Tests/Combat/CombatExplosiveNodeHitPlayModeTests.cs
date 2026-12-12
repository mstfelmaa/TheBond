using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Director bug: in the arenas many ExplosiveNodes ignored bullets. Player bolts and the rail fly
    /// level at the animated hand height (about 1.3 to 1.6 m) and passed over the old 1.3 m collider.
    /// These tests shoot nodes with every weapon from four directions and at raised-hand heights, and
    /// shoot every node placed in the five game arenas.
    /// </summary>
    public class CombatExplosiveNodeHitPlayModeTests
    {
        const string NodePath = "Assets/Prefabs/Combat/ExplosiveNode.prefab";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string PlayerBoltPath = "Assets/Prefabs/Player/PlayerProjectile.prefab";
        const string EnemyBoltPath = "Assets/Prefabs/Combat/PRJ_PhysicalBolt.prefab";
        static readonly Vector3[] Directions = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        static readonly System.Type NodeType = System.Type.GetType("TheBond.Combat.ExplosiveNode, Assembly-CSharp");
        static readonly EventInfo DetonatedEvent = NodeType.GetEvent("Detonated");

        Scene _scene;
        readonly List<Vector3> _detonations = new List<Vector3>();
        System.Action<Vector3, float> _handler;

        static T Load<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(a, path);
            return a;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        static bool Detonated(GameObject node) =>
            node == null || (bool)NodeType.GetProperty("HasDetonated").GetValue(node.GetComponent(NodeType));

        static void IsolateChain(GameObject node) =>
            NodeType.GetField("chainDelay", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(node.GetComponent(NodeType), 1e6f);

        void Hook()
        {
            _detonations.Clear();
            _handler = (p, r) => _detonations.Add(p);
            DetonatedEvent.AddEventHandler(null, _handler);
        }

        void Unhook() { if (_handler != null) DetonatedEvent.RemoveEventHandler(null, _handler); _handler = null; }

        int DetonationsAt(Vector3 p)
        {
            int n = 0;
            foreach (var d in _detonations) if ((d - p).sqrMagnitude < 0.01f) n++;
            return n;
        }

        GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            var go = Object.Instantiate(prefab, pos, rot);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        /// <summary>Same pattern as the other COMBAT suites: the fresh scene is made in UnitySetUp
        /// (unloading the runner's init scene from inside a test body stalls the runner).</summary>
        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("NodeHits_" + System.Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded && !sc.name.StartsWith("InitTestScene")) others.Add(sc); // the runner lives there
            }
            foreach (Scene sc in others) yield return SceneManager.UnloadSceneAsync(sc);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(floor, _scene);
            floor.name = "Floor";
            floor.transform.position = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(2000f, 0.2f, 2000f); // every fixture (|x|,|z| <= 900) stands on it
            Physics.SyncTransforms();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Debug.Log("[NodeHits] start Cleanup");
            Unhook();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t != null && t.parent == null && (t.name.StartsWith("PRJ_") || t.name.StartsWith("PlayerProjectile") || t.name.StartsWith("FX_") || t.name.StartsWith("VFX_") || t.name.StartsWith("CombatSfx_")))
                    Object.Destroy(t.gameObject);
            yield return null;
        }

        /// <summary>A node with a yaw, so the arena's varied rotations are covered too.</summary>
        GameObject Node(Vector3 at, float yaw) => Spawn(Load<GameObject>(NodePath), at, Quaternion.Euler(0f, yaw, 0f));

        IEnumerator WaitFor(GameObject node, float seconds)
        {
            for (float t = 0f; t < seconds && !Detonated(node); t += Time.deltaTime) yield return null;
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator PlayerBolt_FromFourDirections_AtEveryHandHeight_DetonatesOnce()
        {
            Debug.Log("[NodeHits] start PlayerBolt_FromFourDirections_AtEveryHandHeight_DetonatesOnce");
            Hook();
            var boltPrefab = Load<PlayerProjectile>(PlayerBoltPath);
            var shooter = new GameObject("Shooter").transform;
            SceneManager.MoveGameObjectToScene(shooter.gameObject, _scene);
            float[] heights = { 0.9f, 1.2f, 1.35f, 1.5f, 1.65f, 1.8f };
            var failures = new List<string>();
            int c = 0;
            foreach (float h in heights)
            foreach (Vector3 dir in Directions)
            {
                Vector3 at = new Vector3(c++ * 20f, 0f, 300f);
                GameObject node = Node(at, c * 37f);
                Physics.SyncTransforms();
                PlayerProjectile bolt = Object.Instantiate(boltPrefab, at - dir * 5f + Vector3.up * h, Quaternion.identity);
                bolt.Launch(shooter, dir, DamageDomain.Physical, 25f);
                yield return WaitFor(node, 0.6f);
                if (!Detonated(node)) failures.Add($"h={h} dir={dir}");
                // A second bolt through the empty spot must not trigger anything again.
                PlayerProjectile again = Object.Instantiate(boltPrefab, at - dir * 5f + Vector3.up * h, Quaternion.identity);
                again.Launch(shooter, dir, DamageDomain.Physical, 25f);
                yield return new WaitForSeconds(0.25f);
                if (DetonationsAt(at) != 1) failures.Add($"h={h} dir={dir} detonations={DetonationsAt(at)}");
            }
            Assert.IsEmpty(failures, "missed or double detonations: " + string.Join(", ", failures));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator PlayerPistolAndRail_RealPlayer_FromFourDirections_Detonate()
        {
            Debug.Log("[NodeHits] start PlayerPistolAndRail_RealPlayer_FromFourDirections_Detonate");
            Hook();
            var failures = new List<string>();
            int c = 0;
            foreach (string weapon in new[] { "pistol", "rail" })
            foreach (Vector3 dir in Directions)
            {
                Vector3 at = new Vector3(c++ * 25f, 0f, -300f);
                GameObject node = Node(at, c * 53f);
                GameObject player = Spawn(Load<GameObject>(PlayerPath), at - dir * 6f, Quaternion.LookRotation(dir));
                var aim = player.GetComponent<PlayerAim>();
                aim.SetAimPoint(at + Vector3.up * 1.1f);
                Physics.SyncTransforms();
                yield return null; // let the rig settle and the hand pose apply
                yield return null;
                if (weapon == "pistol") Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire(), "pistol fired");
                else Assert.IsTrue(player.GetComponent<PlayerAltFire>().TryFire(), "rail fired");
                yield return WaitFor(node, 0.8f);
                float muzzleY = player.GetComponent<PlayerShooter>().Muzzle.position.y;
                if (!Detonated(node)) failures.Add($"{weapon} dir={dir} muzzleY={muzzleY:F2}");
                yield return new WaitForSeconds(0.2f);
                if (DetonationsAt(at) > 1) failures.Add($"{weapon} dir={dir} detonated {DetonationsAt(at)}x");
                Object.Destroy(player);
            }
            Assert.IsEmpty(failures, "nodes ignored the shot: " + string.Join(", ", failures));
        }

        /// <summary>
        /// Director playtest: canisters only went off when walked up to. A real Player prefab shoots its
        /// pistol from 3, 5, 12 and 20 m with a mouse-style aim point (on the 1 m aim plane, up to 0.6 m
        /// off the canister because of the 45-degree camera). One shot must detonate it, the shooter takes
        /// nothing, enemies inside 5 m take the blast and the partner takes nothing.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator PistolFromRange_OneShotDetonates_ShooterSafe_EnemiesHit_PartnerSpared()
        {
            Debug.Log("[NodeHits] start PistolFromRange");
            Hook();
            var failures = new List<string>();
            int c = 0;
            foreach (float distance in new[] { 3f, 5f, 12f, 20f })
            foreach (float lateral in new[] { 0f, 0.6f, -0.6f })
            {
                Vector3 at = new Vector3(c++ * 60f, 0f, -600f);
                Vector3 dir = Quaternion.Euler(0f, c * 41f, 0f) * Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, dir);
                GameObject node = Node(at, c * 17f);
                GameObject physical = Spawn(Load<GameObject>("Assets/Prefabs/Enemies/PhysicalEnemy.prefab"), at + side * 3f + dir * 1f, Quaternion.identity);
                GameObject digital = Spawn(Load<GameObject>("Assets/Prefabs/Enemies/DigitalEnemy.prefab"), at - side * 2.5f + dir * 2f, Quaternion.identity);
                GameObject partner = Spawn(Load<GameObject>("Assets/Prefabs/Partner/DigitalPartner.prefab"), at + side * 1.5f - dir * 1f, Quaternion.identity);
                ((Behaviour)partner.GetComponent("PartnerAutoAttack")).enabled = false;
                ((Behaviour)partner.GetComponent("PartnerFollower")).enabled = false;
                GameObject player = Spawn(Load<GameObject>(PlayerPath), at - dir * distance, Quaternion.LookRotation(dir));
                player.GetComponent<PlayerAim>().SetAimPoint(at + Vector3.up * 1f + side * lateral);
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
                yield return WaitFor(node, distance / 30f + 0.5f);
                string tag = $"d={distance} lateral={lateral}";
                if (!Detonated(node)) { failures.Add(tag + ": not detonated"); }
                else
                {
                    Health ph = player.GetComponent<Health>();
                    if (ph.CurrentHealth < ph.MaxHealth) failures.Add($"{tag}: shooter took {ph.MaxHealth - ph.CurrentHealth}");
                    if (!physical.GetComponent<Health>().IsDead) failures.Add(tag + ": physical enemy survived 90");
                    if (!digital.GetComponent<Health>().IsDead) failures.Add(tag + ": digital enemy survived 90");
                    Health pa = partner.GetComponent<Health>();
                    if (pa.CurrentHealth < pa.MaxHealth) failures.Add(tag + ": partner was hurt");
                    if (DetonationsAt(at) != 1) failures.Add(tag + $": detonations={DetonationsAt(at)}");
                }
                Object.Destroy(player);
                Object.Destroy(partner);
            }
            Assert.IsEmpty(failures, string.Join(" | ", failures));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator HitVolume_DoesNotBlockPlayerEnemiesOrNavMesh_AndHighlightsUnderAimLaser()
        {
            Debug.Log("[NodeHits] start HitVolume_DoesNotBlock");
            Vector3 at = new Vector3(0f, 0f, 900f);
            GameObject node = Node(at, 0f);
            GameObject player = Spawn(Load<GameObject>(PlayerPath), at + new Vector3(0f, 0f, -6f), Quaternion.identity);
            yield return null;
            Collider hv = node.transform.Find("HitVolume").GetComponent<Collider>();
            Assert.IsFalse(hv.isTrigger, "projectiles ignore triggers, so the volume must be solid");
            Assert.AreEqual(2, hv.gameObject.layer, "Ignore Raycast layer");
            Assert.IsTrue(Physics.GetIgnoreCollision(hv, player.GetComponent<CharacterController>()), "player walks through the hit volume");
            var obstacle = node.GetComponent<UnityEngine.AI.NavMeshObstacle>();
            Assert.LessOrEqual(obstacle.radius, 0.45f, "NavMesh carve stays at the canister size");
            // Enemy/partner movement casts use DefaultRaycastLayers: they must not see the hit volume.
            Vector3 grazing = at + new Vector3(-3f, 1f, 0.6f);
            Assert.IsFalse(Physics.Raycast(grazing, Vector3.right, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                "a 0.6 m grazing line is outside the body collider and invisible to movement casts");
            Assert.IsTrue(Physics.Raycast(grazing, Vector3.right, 6f, ~0, QueryTriggerInteraction.Ignore), "but player shots (~0 mask) catch it");

            Component nodeComp = node.GetComponent(NodeType);
            var aim = player.GetComponent<PlayerAim>();
            aim.SetAimPoint(at + Vector3.up);
            bool lit = false;
            for (int i = 0; i < 20 && !lit; i++) { yield return null; lit = (bool)NodeType.GetProperty("IsHighlighted").GetValue(nodeComp); }
            Assert.IsTrue(lit, "aim laser on the canister highlights it");
            aim.SetAimPoint(at + new Vector3(8f, 1f, 0f));
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse((bool)NodeType.GetProperty("IsHighlighted").GetValue(nodeComp), "highlight clears when the aim moves away");
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator EnemyProjectiles_FromFourDirections_AtEnemyMuzzleHeights_Detonate()
        {
            Debug.Log("[NodeHits] start EnemyProjectiles_FromFourDirections_AtEnemyMuzzleHeights_Detonate");
            Hook();
            var bolt = Load<GameObject>(EnemyBoltPath);
            var failures = new List<string>();
            int c = 0;
            // Ranged unit muzzle 1.35 m. (Enemy bolts use DefaultRaycastLayers, so they only see the 1.3 m body:
            // the heavy's 1.76 m shotgun and the boss fly over a canister, which is intended.)
            foreach (float h in new[] { 1.0f, 1.35f })
            foreach (Vector3 dir in Directions)
            {
                Vector3 at = new Vector3(c++ * 20f, 0f, 600f);
                GameObject node = Node(at, c * 29f);
                Physics.SyncTransforms();
                // Enemy bolts deal 12, the canister has 20 HP: the first bolt must register, the second detonates.
                Health nh = node.GetComponent<Health>();
                for (int s = 0; s < 2 && !Detonated(node); s++)
                {
                    var shot = Object.Instantiate(bolt, at - dir * 5f + Vector3.up * h, Quaternion.identity);
                    shot.GetComponent("EnemyProjectile").GetType().GetMethod("Launch", new[] { typeof(Vector3), typeof(Health) })
                        .Invoke(shot.GetComponent("EnemyProjectile"), new object[] { dir, null });
                    yield return WaitFor(node, 0.9f);
                    if (s == 0 && nh != null && nh.CurrentHealth >= nh.MaxHealth) failures.Add($"h={h} dir={dir}: first bolt not registered");
                }
                if (!Detonated(node)) failures.Add($"h={h} dir={dir}: not detonated by two bolts");
            }
            Assert.IsEmpty(failures, "enemy shots that ignored the node: " + string.Join(", ", failures));
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator NodesNearWallsAndPropsAndEachOther_StillDetonateAndChain()
        {
            Debug.Log("[NodeHits] start NodesNearWallsAndPropsAndEachOther_StillDetonateAndChain");
            Hook();
            var boltPrefab = Load<PlayerProjectile>(PlayerBoltPath);
            var shooter = new GameObject("Shooter").transform;
            SceneManager.MoveGameObjectToScene(shooter.gameObject, _scene);
            // Arena layout: a wall 0.4 m behind the node, a 1.1 m pair like (12,-4.6)/(13,-4.2), a crate beside it.
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(wall, _scene);
            wall.transform.position = new Vector3(0f, 1.5f, -5.4f); wall.transform.localScale = new Vector3(40f, 3f, 0.6f);
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(crate, _scene);
            crate.transform.position = new Vector3(-1.3f, 0.5f, -4.4f); crate.transform.localScale = Vector3.one;
            GameObject a = Node(new Vector3(0f, 0f, -4.6f), 0f);
            GameObject b = Node(new Vector3(1f, 0f, -4.2f), 90f);
            var enemy = Spawn(Load<GameObject>("Assets/Prefabs/Enemies/PhysicalEnemy.prefab"), new Vector3(3.5f, 0f, -2f), Quaternion.identity);
            Physics.SyncTransforms();

            // Shot along the wall from the open corridor side, at a raised-hand height.
            PlayerProjectile shot = Object.Instantiate(boltPrefab, new Vector3(-8f, 1.55f, -4.6f), Quaternion.identity);
            shot.Launch(shooter, Vector3.right, DamageDomain.Physical, 25f);
            yield return WaitFor(a, 0.8f);
            Assert.IsTrue(Detonated(a), "node hugging the wall, shot along the wall past a crate");
            yield return WaitFor(b, 0.5f);
            Assert.IsTrue(Detonated(b), "neighbour 1.1 m away chains");
            Assert.AreEqual(2, _detonations.Count, "each node goes off exactly once");
            Assert.IsTrue(enemy.GetComponent<Health>().IsDead, "the blast still damages enemies");
        }

        static bool Blocked(Vector3 from, Vector3 centre, GameObject node)
        {
            Vector3 d = centre - from;
            foreach (var hit in Physics.SphereCastAll(from, 0.15f, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(node.transform)) return true;
            foreach (var c in Physics.OverlapSphere(from, 0.2f, ~0, QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(node.transform)) return true;
            return false;
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator EveryNodeInTheFiveArenas_DetonatesFromOneRaisedHandBolt_AndShakesTheCamera()
        {
            Debug.Log("[NodeHits] start EveryNodeInTheFiveArenas_DetonatesFromOneRaisedHandBolt_AndShakesTheCamera");
#if UNITY_EDITOR
            var report = new List<string>();
            int total = 0, hit = 0, untestable = 0;
            foreach (string arena in new[] { "First", "Second", "Third", "Fourth", "Fifth" })
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{arena}Arena.unity", new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                _scene = SceneManager.GetActiveScene();
                Hook();
                var nodes = new List<GameObject>();
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    if (t.name == "ExplosiveNode" && t.GetComponent(NodeType) != null) nodes.Add(t.gameObject);
                Assert.Greater(nodes.Count, 0, arena + " has no ExplosiveNode");
                foreach (var n in nodes) IsolateChain(n); // test each node on its own
                var feedbackType = System.Type.GetType("TheBond.Managers.HazardFeedback, Assembly-CSharp");
                Component feedback = feedbackType != null ? (Component)Object.FindAnyObjectByType(feedbackType) : null;
                var player = Object.FindAnyObjectByType<PlayerShooter>();
                Transform owner = player != null ? player.transform : null;
                var boltPrefab = Load<PlayerProjectile>(PlayerBoltPath);

                foreach (GameObject node in nodes)
                {
                    total++;
                    if (Detonated(node)) { report.Add($"{arena} {node.transform.position:F1}: already gone (enemy fire)"); untestable++; continue; }
                    Vector3 centre = node.transform.position + Vector3.up * 1.55f;
                    // Live encounters may park an enemy right next to a canister; a Physical enemy in the
                    // line would (correctly) eat the bolt. This test is about the canister's reach, so
                    // step nearby enemies out of the way first.
                    foreach (var e in Object.FindObjectsByType<Health>(FindObjectsSortMode.None))
                        if (e.GetComponent("EnemyPursuer") != null && Vector3.Distance(e.transform.position, node.transform.position) < 6f)
                            e.gameObject.SetActive(false);
                    Physics.SyncTransforms();
                    bool fired = false;
                    foreach (Vector3 dir in Directions)
                    {
                        Vector3 from = centre - dir * 4f;
                        if (Blocked(from, centre, node)) continue; // wall, prop or another canister in the way
                        PlayerProjectile bolt = Object.Instantiate(boltPrefab, from, Quaternion.identity);
                        bolt.Launch(owner, dir, DamageDomain.Physical, 25f);
                        fired = true;
                        yield return WaitFor(node, 0.6f);
                        break;
                    }
                    if (!fired) { report.Add($"{arena} {node.transform.position:F1}: no clear 4 m approach"); untestable++; continue; }
                    if (Detonated(node)) hit++;
                    else
                    {
                        string near = "";
                        foreach (var hh in Object.FindObjectsByType<Health>(FindObjectsSortMode.None))
                            if (hh.gameObject != node && Vector3.Distance(hh.transform.position, node.transform.position) < 5f)
                                near += $"{hh.name}({hh.Domain},{hh.CurrentHealth:F0}) ";
                        Health nh = node.GetComponent<Health>();
                        report.Add($"{arena} {node.transform.position:F1}: IGNORED the bolt, node hp={nh.CurrentHealth} near: {near}");
                    }
                }
                yield return new WaitForSeconds(0.1f);
                if (feedback != null)
                    Assert.GreaterOrEqual((int)feedbackType.GetProperty("Detonations").GetValue(feedback), _detonations.Count,
                        arena + ": HazardFeedback saw every detonation");
                if (feedback != null && _detonations.Count > 0)
                    Assert.Greater((int)feedbackType.GetProperty("Shakes").GetValue(feedback), 0, arena + ": camera shake reached the rig");
                Unhook();
            }
            Debug.Log($"[NodeHits] arenas: {hit}/{total} hit, {untestable} untestable. " + string.Join(" | ", report));
            Assert.AreEqual(total - untestable, hit, "nodes that ignored a bolt: " + string.Join(" | ", report));
            Assert.LessOrEqual(untestable, total / 4, "too many nodes could not be tested: " + string.Join(" | ", report));
#else
            Assert.Ignore("editor only"); yield break;
#endif
        }
    }
}
