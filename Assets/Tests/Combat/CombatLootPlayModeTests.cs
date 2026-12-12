using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif
using Object = UnityEngine.Object;

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Loot: enemy RAM/CPU drops per tier, the magnetic pickup and its static Collected event,
    /// the side-room LootCache breaking from shots and close hits (40 RAM + 1 CPU + a +25 HP med-cell), and the Heavy Enforcer's
    /// CHR_HeavyMech model. COMBAT scripts live in Assembly-CSharp, so they are reached by reflection.
    /// </summary>
    public class CombatLootPlayModeTests
    {
        const string En = "Assets/Prefabs/Enemies/";
        const string RamPath = "Assets/Prefabs/Combat/LootRamPickup.prefab";
        const string CpuPath = "Assets/Prefabs/Combat/LootCpuPickup.prefab";
        const string CachePath = "Assets/Prefabs/Combat/LootCache.prefab";
        const string HealthPath = "Assets/Prefabs/Combat/LootHealthPickup.prefab";
        const string PlayerPath = "Assets/Prefabs/Player/Player.prefab";
        const string PlayerBoltPath = "Assets/Prefabs/Player/PlayerProjectile.prefab";
        const string MechPath = "Assets/Models/Characters/CHR_HeavyMech.fbx";

        static readonly Type PickupType = Type.GetType("TheBond.Combat.LootPickup, Assembly-CSharp");
        static readonly Type KindType = Type.GetType("TheBond.Combat.LootKind, Assembly-CSharp");
        static readonly Type CacheType = Type.GetType("TheBond.Combat.LootCache, Assembly-CSharp");
        static readonly Type MotionType = Type.GetType("TheBond.Combat.ProceduralModelMotion, Assembly-CSharp");

        Scene _scene;
        object _recorder;
        Delegate _handler;

        /// <summary>Receives LootPickup.Collected (its LootKind type is only known at runtime).</summary>
        public class Recorder<TKind>
        {
            public readonly List<(string kind, int amount, Vector3 at)> Events = new List<(string, int, Vector3)>();
            public void On(TKind kind, int amount, Vector3 at) => Events.Add((kind.ToString(), amount, at));
        }

        List<(string kind, int amount, Vector3 at)> Events =>
            (List<(string, int, Vector3)>)_recorder.GetType().GetField("Events").GetValue(_recorder);

        void Hook()
        {
            _recorder = Activator.CreateInstance(typeof(Recorder<>).MakeGenericType(KindType));
            EventInfo ev = PickupType.GetEvent("Collected");
            _handler = Delegate.CreateDelegate(ev.EventHandlerType, _recorder, "On");
            ev.AddEventHandler(null, _handler);
        }

        void Unhook()
        {
            if (_handler != null) PickupType.GetEvent("Collected").RemoveEventHandler(null, _handler);
            _handler = null;
        }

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

        GameObject Spawn(string path, Vector3 at)
        {
            var go = Object.Instantiate(Load<GameObject>(path), at, Quaternion.identity);
            SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static List<Component> PickupsNear(Vector3 at, float radius) =>
            Object.FindObjectsByType(PickupType, FindObjectsSortMode.None).Cast<Component>()
                .Where(p => p != null && Flat(p.transform.position, at) <= radius).ToList();

        static string Kind(Component p) => PickupType.GetProperty("Kind").GetValue(p).ToString();
        static int Amount(Component p) => (int)PickupType.GetProperty("Amount").GetValue(p);
        static bool Collected(Component p) => p == null || (bool)PickupType.GetProperty("IsCollected").GetValue(p);
        static int Ram(List<Component> ps) => ps.Where(p => Kind(p) == "Ram").Sum(Amount);
        static int CpuCount(List<Component> ps) => ps.Count(p => Kind(p) == "Cpu");

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            _scene = SceneManager.CreateScene("Loot_" + Guid.NewGuid().ToString("N"));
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
            floor.transform.localScale = new Vector3(2000f, 0.2f, 2000f);
            Physics.SyncTransforms();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Unhook();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t != null && t.parent == null && (t.name.StartsWith("PRJ_") || t.name.StartsWith("PlayerProjectile") || t.name.StartsWith("FX_") || t.name.StartsWith("VFX_") || t.name.StartsWith("CombatSfx_") || t.name.StartsWith("Loot")))
                    Object.Destroy(t.gameObject);
            yield return null;
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Enemies_DropRamAndCpu_ByTier()
        {
            var expected = new (string prefab, int ram, int cpu)[]
            {
                ("PhysicalEnemy", 12, 0), ("RangedPhysicalEnemy", 12, 0), ("DigitalEnemy", 12, 0), ("FastDigitalEnemy", 12, 0),
                ("HeavyEnforcerEnemy", 25, 1), ("DigitalDisruptorEnemy", 25, 1),
                ("SectorBossEnemy", 50, 2), ("DigitalBossEnemy", 50, 2),
            };
            var failures = new List<string>();
            for (int i = 0; i < expected.Length; i++)
            {
                var (prefab, ram, cpu) = expected[i];
                Vector3 at = new Vector3(i * 60f, 0f, 500f); // far apart: no cross-talk between drops
                GameObject enemy = Spawn(En + prefab + ".prefab", at);
                yield return null;
                var health = enemy.GetComponent<Health>();
                for (float t = 0f; t < 2f && !health.IsDead; t += Time.deltaTime)
                {
                    health.TryDamage(1e6f, health.Domain);
                    yield return null;
                }
                if (!health.IsDead) { failures.Add(prefab + " did not die"); continue; }
                yield return new WaitForSeconds(0.6f); // pop arc lands
                var drops = PickupsNear(at, 4f);
                if (Ram(drops) != ram || CpuCount(drops) != cpu)
                    failures.Add($"{prefab}: RAM {Ram(drops)}/{ram}, CPU {CpuCount(drops)}/{cpu}");
                if (drops.Any(p => Kind(p) == "Cpu" && Amount(p) != 1)) failures.Add(prefab + ": CPU pickup amount != 1");
            }
            Assert.IsEmpty(failures, string.Join("; ", failures));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Pickup_PullsTowardPlayerWithinMagnetRadius_CollectsAndRaisesEvent()
        {
            Hook();
            Vector3 origin = new Vector3(0f, 0f, -300f);
            GameObject player = Spawn(PlayerPath, origin);
            yield return null;

            Component near = Spawn(RamPath, origin + new Vector3(3.5f, 0f, 0f)).GetComponent(PickupType);   // inside 3.8 m
            Component nearCpu = Spawn(CpuPath, origin + new Vector3(0f, 0f, 3.4f)).GetComponent(PickupType);
            Component far = Spawn(RamPath, origin + new Vector3(-5.5f, 0f, 0f)).GetComponent(PickupType);   // outside 3.8 m
            Vector3 farStart = far.transform.position;
            Assert.AreEqual(3.8f, (float)PickupType.GetProperty("MagnetRadius").GetValue(near), 1e-4f);
            Assert.AreEqual(0.9f, (float)PickupType.GetProperty("CollectRadius").GetValue(near), 1e-4f);

            float startDist = Flat(near.transform.position, player.transform.position);
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(Collected(near) || Flat(near.transform.position, player.transform.position) < startDist - 0.1f, "RAM chip is not pulled toward the player");

            bool sawChime = false;
            for (float t = 0f; t < 2f && !(Collected(near) && Collected(nearCpu)); t += Time.deltaTime)
            {
                sawChime |= GameObject.Find("CombatSfx_LootChimeRam") != null;
                yield return null;
            }
            sawChime |= GameObject.Find("CombatSfx_LootChimeRam") != null;

            Assert.IsTrue(Collected(near), "RAM chip inside the magnet radius was not collected");
            Assert.IsTrue(Collected(nearCpu), "CPU core inside the magnet radius was not collected");
            Assert.IsTrue(sawChime, "pickup chime did not play");
            Assert.AreEqual(2, Events.Count, "Collected should fire once per pickup");
            Assert.IsTrue(Events.Any(e => e.kind == "Ram" && e.amount == 12 && Flat(e.at, origin) <= 1.2f), "Collected(Ram, 12) near the player");
            Assert.IsTrue(Events.Any(e => e.kind == "Cpu" && e.amount == 1), "Collected(Cpu, 1)");

            Assert.IsFalse(Collected(far), "chip outside the magnet radius must stay");
            Assert.IsFalse((bool)PickupType.GetProperty("IsMagnetized").GetValue(far));
            Assert.Less(Flat(far.transform.position, farStart), 0.05f, "chip outside the magnet radius must not move");

            // Walking into range later pulls it in too.
            player.GetComponent<CharacterController>().enabled = false;
            player.transform.position = origin + new Vector3(-2.5f, 0f, 0f);
            player.GetComponent<CharacterController>().enabled = true;
            for (float t = 0f; t < 2f && !Collected(far); t += Time.deltaTime) yield return null;
            Assert.IsTrue(Collected(far), "chip is collected once the player walks into range");
            Assert.AreEqual(3, Events.Count);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator LootCache_ShotAtHandHeightFromFourSides_SpraysRamAndCpu()
        {
            var bolt = Load<PlayerProjectile>(PlayerBoltPath);
            var shooter = new GameObject("Shooter").transform;
            SceneManager.MoveGameObjectToScene(shooter.gameObject, _scene);
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            float[] heights = { 0.6f, 1.3f, 1.6f };
            var failures = new List<string>();
            int c = 0;
            foreach (float h in heights)
            foreach (Vector3 dir in dirs)
            {
                Vector3 at = new Vector3(c++ * 30f, 0f, 300f);
                GameObject cache = Spawn(CachePath, at);
                cache.transform.rotation = Quaternion.Euler(0f, c * 29f, 0f);
                Physics.SyncTransforms();
                var health = cache.GetComponent<Health>();
                Assert.AreEqual(DamageDomain.Physical, health.Domain);
                Assert.AreEqual(30f, health.MaxHealth, 1e-4f);
                bool sawBreakSfx = false;
                for (int shot = 0; shot < 2 && !health.IsDead; shot++) // 30 HP: two standard 25-damage bolts
                {
                    PlayerProjectile b = Object.Instantiate(bolt, at - dir * 6f + Vector3.up * h, Quaternion.identity);
                    b.Launch(shooter, dir, DamageDomain.Physical, 25f);
                    for (float t = 0f; t < 0.6f && !health.IsDead; t += Time.deltaTime) yield return null;
                }
                sawBreakSfx = GameObject.Find("CombatSfx_CacheBreak") != null;
                if (!health.IsDead) { failures.Add($"h={h} dir={dir} not broken"); continue; }
                yield return new WaitForSeconds(0.6f);
                var drops = PickupsNear(at, 4f);
                int ramChips = drops.Count(p => Kind(p) == "Ram");
                if (Ram(drops) != 40 || ramChips < 3 || ramChips > 4 || CpuCount(drops) != 1)
                    failures.Add($"h={h} dir={dir}: RAM {Ram(drops)} in {ramChips} chips, CPU {CpuCount(drops)}");
                if (!sawBreakSfx) failures.Add($"h={h} dir={dir}: no break sound");
                foreach (var p in drops) Object.Destroy(p.gameObject);
            }
            Assert.IsEmpty(failures, string.Join("; ", failures));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator LootCache_DropsHealthPickup_ThatHealsTwentyFive_AndRaisesCollected()
        {
            // Prefab: an emerald med-cell with the standard magnet.
            var prefab = Load<GameObject>(HealthPath);
            Component prefabPickup = prefab.GetComponent(PickupType);
            Assert.IsNotNull(prefabPickup, "LootHealthPickup carries LootPickup");
            Assert.AreEqual("Health", Kind(prefabPickup));
            Assert.AreEqual(25, Amount(prefabPickup));
            Assert.AreEqual(3.8f, (float)PickupType.GetProperty("MagnetRadius").GetValue(prefabPickup), 1e-4f);
            Assert.AreEqual(0.9f, (float)PickupType.GetProperty("CollectRadius").GetValue(prefabPickup), 1e-4f);
            Assert.IsNotNull(prefab.GetComponentInChildren<Light>(), "glowing med-cell");
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true)) Assert.IsNotNull(r.sharedMaterial, r.name);
            Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true), "no collider: never blocks shots or movement");

            var cachePrefab = Load<GameObject>(CachePath).GetComponent(CacheType);
            Assert.AreEqual(1, (int)CacheType.GetProperty("HealthCount").GetValue(cachePrefab));
            Assert.AreEqual(25, (int)CacheType.GetProperty("HealthAmount").GetValue(cachePrefab));

            Hook();
            Vector3 at = new Vector3(0f, 0f, 700f);
            GameObject player = Spawn(PlayerPath, at + new Vector3(0f, 0f, -8f)); // outside every magnet
            var ph = player.GetComponent<Health>();
            yield return null;
            Assert.IsTrue(ph.TryDamage(60f, DamageDomain.Physical));
            float hurt = ph.CurrentHealth;

            GameObject cache = Spawn(CachePath, at);
            yield return null;
            Assert.IsTrue(cache.GetComponent<Health>().TryDamage(30f, DamageDomain.Physical));
            yield return new WaitForSeconds(0.6f);
            var drops = PickupsNear(at, 4f);
            Assert.AreEqual(40, Ram(drops), "40 RAM");
            Assert.AreEqual(1, CpuCount(drops), "1 CPU");
            var meds = drops.Where(p => Kind(p) == "Health").ToList();
            Assert.AreEqual(1, meds.Count, "1 med-cell");
            Assert.AreEqual(25, Amount(meds[0]));
            Assert.AreEqual(hurt, ph.CurrentHealth, 0.001f, "nothing collected yet");

            // Walk onto the drop: everything is pulled in; the med-cell heals +25.
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = at + new Vector3(0f, 0f, -0.5f);
            cc.enabled = true;
            for (float t = 0f; t < 3f && !Collected(meds[0]); t += Time.deltaTime) yield return null;
            Assert.IsTrue(Collected(meds[0]), "med-cell collected");
            Assert.AreEqual(hurt + 25f, ph.CurrentHealth, 0.001f, "+25 HP");
            Assert.IsTrue(Events.Any(e => e.kind == "Health" && e.amount == 25), "Collected(Health, 25)");

            // At full health a med-cell still collects but cannot overheal.
            ph.TryHeal(9999f);
            var extra = Spawn(HealthPath, player.transform.position + Vector3.right * 2f).GetComponent(PickupType);
            for (float t = 0f; t < 2f && !Collected(extra); t += Time.deltaTime) yield return null;
            Assert.IsTrue(Collected(extra));
            Assert.AreEqual(ph.MaxHealth, ph.CurrentHealth, 0.001f, "clamped to max health");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator LootCache_CloseHitVolume_ReachesHealth_DigitalRejected_PlayerWalksThrough()
        {
            Vector3 at = new Vector3(0f, 0f, 600f);
            GameObject cache = Spawn(CachePath, at);
            GameObject player = Spawn(PlayerPath, at + new Vector3(0f, 0f, -4f));
            yield return null;
            Physics.SyncTransforms();

            Collider hv = (Collider)CacheType.GetProperty("HitVolume").GetValue(cache.GetComponent(CacheType));
            Assert.IsNotNull(hv, "LootCache has a HitVolume");
            Assert.AreEqual(2, hv.gameObject.layer, "HitVolume on Ignore Raycast like ExplosiveNode");
            Assert.IsFalse(hv.isTrigger, "solid so projectiles (which ignore triggers) hit it");

            // A melee-style overlap in front of the crate at chest height finds the cache's Health.
            var hits = Physics.OverlapSphere(at + new Vector3(0f, 1.2f, -0.9f), 0.5f, ~0, QueryTriggerInteraction.Ignore);
            Health health = cache.GetComponent<Health>();
            Assert.IsTrue(hits.Any(h => h.GetComponentInParent<Health>() == health), "close overlap reaches the cache");

            Assert.IsFalse(health.TryDamage(50f, DamageDomain.Digital), "digital damage must not break the cache");

            // The hit volume must not block the player (as ExplosiveNode): collisions with its controller are ignored.
            var cc = player.GetComponent<CharacterController>();
            Assert.IsTrue(Physics.GetIgnoreCollision(hv, cc), "player CharacterController ignores the hit volume");

            Assert.IsTrue(health.TryDamage(30f, DamageDomain.Physical));
            yield return new WaitForSeconds(0.7f);
            Assert.IsTrue(cache == null, "broken cache is removed");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator HeavyEnforcer_UsesHeavyMech_OthersKeepSecurityRobot()
        {
            var heavy = Load<GameObject>(En + "HeavyEnforcerEnemy.prefab");
#if UNITY_EDITOR
            var mechMeshes = heavy.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf.sharedMesh != null && AssetDatabase.GetAssetPath(mf.sharedMesh) == MechPath).ToList();
            Assert.IsNotEmpty(mechMeshes, "HeavyEnforcerEnemy renders CHR_HeavyMech");
#endif
            Assert.IsFalse(heavy.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("CHR_Anim_SecurityRobot")), "the security robot model is replaced");
            Transform model = heavy.transform.Find("Model");
            Assert.IsNotNull(model);
            Component motion = model.GetComponent(MotionType);
            Assert.IsNotNull(motion, "Model keeps ProceduralModelMotion");
            Assert.AreEqual("MechStomp", MotionType.GetField("mode", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(motion).ToString());

            foreach (string other in new[] { "SectorBossEnemy", "PhysicalEnemy" })
            {
                var go = Load<GameObject>(En + other + ".prefab");
                Assert.IsTrue(go.GetComponentsInChildren<Animator>(true).Any(a => a.name == "CHR_Anim_SecurityRobot"), other + " keeps CHR_Anim_SecurityRobot");
            }

            // In play: it hovers subtly and leans while moving, without errors.
            GameObject live = Spawn(En + "HeavyEnforcerEnemy.prefab", new Vector3(0f, 0f, 900f));
            Transform liveModel = live.transform.Find("Model");
            float minY = float.MaxValue, maxY = float.MinValue, maxPitch = 0f;
            for (float t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                live.transform.position += Vector3.forward * 1.9f * Time.deltaTime;
                yield return null;
                minY = Mathf.Min(minY, liveModel.localPosition.y);
                maxY = Mathf.Max(maxY, liveModel.localPosition.y);
                float pitch = Mathf.DeltaAngle(0f, liveModel.localEulerAngles.x);
                maxPitch = Mathf.Max(maxPitch, pitch);
            }
            Assert.Greater(maxY - minY, 0.005f, "mech hovers");
            Assert.Less(maxY, 0.2f, "hover stays subtle");
            Assert.Greater(maxPitch, 1f, "mech leans into movement");
            Assert.Less(maxPitch, 10f, "lean stays subtle");
        }
    }
}
