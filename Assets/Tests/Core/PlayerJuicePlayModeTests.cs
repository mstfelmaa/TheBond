#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    /// <summary>Audio, laser sight, muzzle flash, walk bob and projectile visual on the production prefabs.</summary>
    public class PlayerJuicePlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Player.prefab";
        private const string ProjectilePrefabPath = "Assets/Prefabs/Player/PlayerProjectile.prefab";
        private readonly List<GameObject> spawned = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator IsolateScene()
        {
            yield return CoreTestScene.LoadIsolated();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) Object.Destroy(go);
            spawned.Clear();
            foreach (var p in Object.FindObjectsByType<PlayerProjectile>(FindObjectsSortMode.None)) Object.Destroy(p.gameObject);
        }

        private GameObject SpawnPlayer(Vector3 position)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath), position, Quaternion.identity);
            spawned.Add(go);
            return go;
        }

        private GameObject Block(Vector3 position, Vector3 size, DamageDomain? domain)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position = position;
            go.transform.localScale = size;
            if (domain.HasValue)
            {
                var h = go.AddComponent<Health>();
                JsonUtility.FromJsonOverwrite("{\"maxHealth\":100,\"domain\":" + (int)domain.Value + "}", h);
            }
            spawned.Add(go);
            CoreTestScene.SyncPhysics(); // make the new collider visible to queries before the next physics step
            return go;
        }

        [UnityTest]
        public IEnumerator Audio_PlaysShotDashAndHit_WithSynthesizedClips()
        {
            var player = SpawnPlayer(new Vector3(200f, 0f, 0f));
            var audio = player.GetComponent<PlayerAudio>();
            var source = player.GetComponent<AudioSource>();
            Assert.IsNotNull(audio);
            Assert.IsNotNull(source);
            Assert.AreEqual(0f, source.spatialBlend, "player SFX are 2D");
            Assert.IsFalse(source.playOnAwake);
            yield return null;

            foreach (var clip in new[] { audio.ShotClip, audio.DashClip, audio.HitClip })
            {
                Assert.IsNotNull(clip);
                Assert.That(clip.length, Is.InRange(0.05f, 0.5f));
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = 0f;
                foreach (float s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
                Assert.That(peak, Is.InRange(0.05f, 1f), clip.name + " should be audible and not clip");
            }

            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(200f, 1f, 10f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            // Damage before the dash: the dash grants i-frames (Health.IsInvulnerable).
            Assert.IsFalse(player.GetComponent<Health>().TryDamage(5f, DamageDomain.Digital));
            Assert.IsTrue(player.GetComponent<Health>().TryDamage(5f, DamageDomain.Physical));
            Assert.IsTrue(player.GetComponent<PlayerMotor>().TryDash(Vector3.right));
            yield return null;
            yield return null;
            Assert.AreEqual(1, audio.ShotPlays);
            Assert.AreEqual(1, audio.DashPlays);
            Assert.AreEqual(1, audio.HitPlays, "only accepted damage plays the hit SFX");
        }

        [UnityTest]
        public IEnumerator Laser_ClampsOnWall_PassesDigital_StopsOnPhysical()
        {
            Block(new Vector3(220f, -0.1f, 0f), new Vector3(10f, 0.2f, 40f), null); // floor, so the player does not fall
            var player = SpawnPlayer(new Vector3(220f, 0f, 0f));
            var laser = player.GetComponentInChildren<PlayerAimLaser>();
            var line = laser.GetComponent<LineRenderer>();
            var aim = player.GetComponent<PlayerAim>();
            Transform muzzle = player.GetComponent<PlayerShooter>().transform.Find("Visual/WeaponSocket_R/Muzzle");
            Assert.IsNotNull(muzzle);

            aim.SetAimPoint(new Vector3(220.19f, 1.3f, 30f));
            yield return null;
            yield return new WaitForEndOfFrame(); // compare after LateUpdate, i.e. what is actually rendered
            Assert.IsTrue(line.enabled);
            Assert.That(Vector3.Distance(line.GetPosition(0), muzzle.position), Is.LessThan(0.01f), "beam starts at the muzzle");
            Assert.That(Vector3.Distance(muzzle.position, laser.EndPoint), Is.EqualTo(25f).Within(0.05f), "open space: full length");

            var wall = Block(new Vector3(220f, 1.5f, 6f), new Vector3(4f, 3f, 0.3f), null);
            var digital = Block(new Vector3(220.19f, 1f, 3f), new Vector3(0.6f, 2f, 0.6f), DamageDomain.Digital);
            yield return null;
            yield return null;
            Assert.AreSame(wall.GetComponent<Collider>(), laser.HitCollider,
                "beam passes the digital actor and stops on the wall; hit=" + (laser.HitCollider ? laser.HitCollider.name : "none") + " muzzleY=" + muzzle.position.y);
            Assert.That(laser.EndPoint.z, Is.EqualTo(5.85f).Within(0.05f));

            var physical = Block(new Vector3(220.19f, 1f, 4f), new Vector3(0.6f, 2f, 0.6f), DamageDomain.Physical);
            yield return null;
            yield return null;
            Assert.AreSame(physical.GetComponent<Collider>(), laser.HitCollider, "beam stops on a physical enemy");
            Assert.AreEqual(100f, digital.GetComponent<Health>().CurrentHealth);

            player.GetComponent<PlayerLastStand>().enabled = false; // the death path, not Last Stand
            player.GetComponent<Health>().TryDamage(1000f, DamageDomain.Physical);
            yield return null;
            Assert.IsFalse(line.enabled, "laser hides when the player is dead");
        }

        [UnityTest]
        public IEnumerator Laser_CollapsesWhenMuzzleIsInsideWall()
        {
            Block(new Vector3(240f, -0.1f, 0f), new Vector3(10f, 0.2f, 10f), null); // floor, so the player does not fall
            var player = SpawnPlayer(new Vector3(240f, 0f, 0f));
            var laser = player.GetComponentInChildren<PlayerAimLaser>();
            Transform muzzle = player.transform.Find("Visual/WeaponSocket_R/Muzzle");
            yield return null;
            yield return null;
            yield return new WaitForEndOfFrame();
            // Measure the rig's muzzle instead of assuming a fixed pose (PR #40's 1.87 m rig settles it ~0.6 m in front).
            Vector3 m = player.transform.InverseTransformPoint(muzzle.position);
            player.GetComponent<PlayerAim>().SetAimPoint(player.transform.TransformPoint(new Vector3(m.x, 1.3f, 20f)));

            // 1) Hugging a wall (inner face just past the capsule): the beam never passes through it.
            const float capsuleRadius = 0.4f;
            float face = Mathf.Max(capsuleRadius + 0.02f, 0.45f);
            var wall = Block(player.transform.TransformPoint(new Vector3(0f, 1.5f, face + 0.15f)), new Vector3(6f, 3f, 0.3f), null);
            yield return null;
            yield return null;
            Assert.AreSame(wall.GetComponent<Collider>(), laser.HitCollider, "the hugged wall stops the beam");
            // Either the muzzle is past the face (beam collapsed and hidden, EndPoint = muzzle) or the beam ends at the face.
            bool drawn = laser.GetComponent<LineRenderer>().enabled;
            Assert.IsTrue(!drawn || player.transform.InverseTransformPoint(laser.EndPoint).z < face + 0.01f, "no beam through a wall the player hugs");
            Object.Destroy(wall);
            yield return null;

            // 2) Muzzle inside a wall: the body->muzzle check collapses the beam. The motor is off so the character
            //    controller does not depenetrate from the wall, which may overlap the capsule depending on the rig.
            player.GetComponent<PlayerMotor>().enabled = false;
            yield return null;
            yield return new WaitForEndOfFrame();
            m = player.transform.InverseTransformPoint(muzzle.position);
            wall = Block(player.transform.TransformPoint(new Vector3(0f, 1.5f, m.z - 0.05f + 0.15f)), new Vector3(6f, 3f, 0.3f), null);
            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(laser.EndPoint, muzzle.position), Is.LessThan(0.01f), "muzzle inside the wall collapses the beam");
            Assert.AreSame(wall.GetComponent<Collider>(), laser.HitCollider);
            Assert.IsFalse(laser.GetComponent<LineRenderer>().enabled, "collapsed beam is hidden, not drawn as a dot");

            // step back off the wall: the beam reappears and starts exactly at the muzzle tip
            Object.Destroy(wall);
            yield return null;
            yield return new WaitForEndOfFrame(); // compare after LateUpdate, i.e. what is actually rendered
            var line = laser.GetComponent<LineRenderer>();
            Assert.IsTrue(line.enabled);
            Assert.That(Vector3.Distance(line.GetPosition(0), muzzle.position), Is.LessThan(0.001f), "beam attached to the muzzle tip");
        }

        [UnityTest]
        public IEnumerator MuzzleFlash_ShowsBrieflyOnFire()
        {
            var player = SpawnPlayer(new Vector3(260f, 0f, 0f));
            var flash = player.GetComponent<PlayerMuzzleFlash>();
            Transform muzzle = player.transform.Find("Visual/WeaponSocket_R/Muzzle");
            var light = muzzle.GetComponentInChildren<Light>(true);
            var renderer = muzzle.Find("MuzzleFlash").GetComponent<MeshRenderer>();
            yield return null;
            Assert.IsFalse(light.enabled);
            Assert.IsFalse(renderer.enabled);
            Assert.AreEqual(LightType.Point, light.type);
            Assert.Greater(renderer.sharedMaterial.GetColor("_BaseColor").maxColorComponent, 1f, "flash material is HDR");

            player.GetComponent<PlayerAim>().SetAimPoint(new Vector3(260f, 1f, 10f));
            Assert.IsNotNull(player.GetComponent<PlayerShooter>().TryFire());
            Assert.IsTrue(flash.IsFlashing);
            Assert.IsTrue(light.enabled);
            Assert.IsTrue(renderer.enabled);
            Assert.AreEqual(1, flash.FlashCount);
            yield return new WaitForSeconds(0.2f);
            Assert.IsFalse(flash.IsFlashing);
            Assert.IsFalse(light.enabled);
            Assert.IsFalse(renderer.enabled);
        }

        [UnityTest]
        public IEnumerator WalkBob_AnimatesVisualWhileMoving_AndSettlesWhenIdle()
        {
            var player = SpawnPlayer(new Vector3(280f, 0f, 0f));
            var bob = player.GetComponent<PlayerWalkBob>();
            var cc = player.GetComponent<CharacterController>();
            Transform visual = player.transform.Find("Visual");
            yield return null;
            Assert.That(bob.VisualOffset.magnitude, Is.LessThan(0.001f));

            float maxBob = 0f, maxLean = 0f;
            for (float t = 0f; t < 0.8f; t += Time.deltaTime)
            {
                cc.Move(Vector3.forward * (6f * Time.deltaTime));
                yield return null;
                maxBob = Mathf.Max(maxBob, bob.VisualOffset.y);
                maxLean = Mathf.Max(maxLean, bob.LeanAngle);
            }
            Assert.Greater(maxBob, 0.005f, "visual should bob while walking");
            Assert.Greater(maxLean, 1f, "visual should lean into movement");
            Assert.LessOrEqual(maxBob, 0.06f, "bob stays subtle");
            Assert.LessOrEqual(maxLean, 8f, "lean stays subtle");
            Assert.AreEqual(0f, visual.localPosition.x, 0.0001f, "bob is vertical only");

            yield return new WaitForSeconds(0.8f);
            Assert.That(bob.VisualOffset.magnitude, Is.LessThan(0.005f), "returns to rest when idle");
            Assert.That(bob.LeanAngle, Is.LessThan(0.5f));
        }

        [UnityTest]
        public IEnumerator Readability_LocatorRingAndFillLight()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Transform ring = prefab.transform.Find("LocatorRing");
            Assert.IsNotNull(ring, "LocatorRing child missing");
            Assert.AreEqual(0.03f, ring.localPosition.y, 0.0001f);
            Assert.AreEqual(0f, new Vector2(ring.localPosition.x, ring.localPosition.z).magnitude, 0.0001f);
            Assert.AreEqual(0, ring.GetComponentsInChildren<Collider>(true).Length, "ring must not collide");
            Assert.That(Mathf.Abs(Vector3.Dot(ring.forward, Vector3.up)), Is.GreaterThan(0.9999f), "ring lies flat on the floor (TransformZ alignment along the vertical)");
            var lr = ring.GetComponent<LineRenderer>();
            Assert.IsNotNull(lr);
            Assert.IsTrue(lr.loop);
            Assert.That(lr.widthMultiplier, Is.InRange(0.01f, 0.05f), "thin ring");
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, lr.shadowCastingMode);
            Color c = lr.sharedMaterial.GetColor("_BaseColor");
            Assert.Greater(c.maxColorComponent, 1f, "HDR ring colour");
            Assert.GreaterOrEqual(c.b, c.r, "cool white / cyan tint");

            var flashRenderers = new SerializedObject(prefab.GetComponent<PlayerHitFlash>()).FindProperty("renderers");
            for (int i = 0; i < flashRenderers.arraySize; i++)
                Assert.AreNotSame(lr, flashRenderers.GetArrayElementAtIndex(i).objectReferenceValue, "hit flash must ignore the ring");

            Transform fill = prefab.transform.Find("PlayerFillLight");
            Assert.IsNotNull(fill, "PlayerFillLight child missing");
            var light = fill.GetComponent<Light>();
            Assert.AreEqual(LightType.Point, light.type);
            Assert.AreEqual(2.6f, light.range, 0.001f);
            Assert.AreEqual(1.1f, light.intensity, 0.001f);
            Assert.AreEqual(LightShadows.None, light.shadows);
            Assert.IsTrue(light.enabled);
            Assert.GreaterOrEqual(light.color.r, light.color.b, "warm/white fill");

            // runtime: ring follows the player, the light stays on, and taking damage never tints the ring
            var player = SpawnPlayer(new Vector3(320f, 0f, 0f));
            yield return null;
            Assert.IsTrue(player.GetComponent<Health>().TryDamage(10f, DamageDomain.Physical));
            yield return null;
            var ringRenderer = player.transform.Find("LocatorRing").GetComponent<LineRenderer>();
            Assert.IsFalse(ringRenderer.HasPropertyBlock(), "hit flash must not touch the ring");
            Assert.IsTrue(player.transform.Find("PlayerFillLight").GetComponent<Light>().enabled);
        }

        [UnityTest]
        public IEnumerator Projectile_UsesHdrBolt_AndStillDamages()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectilePrefabPath);
            Assert.IsNull(prefab.GetComponent<MeshRenderer>(), "placeholder sphere renderer removed");
            Assert.IsNull(prefab.GetComponent<Collider>(), "projectile stays collider-less (sphere cast)");
            var boltRenderer = prefab.GetComponentInChildren<MeshRenderer>();
            Assert.IsNotNull(boltRenderer);
            Assert.AreEqual("Assets/Models/Characters/VFX_PhysicalBolt.fbx", AssetDatabase.GetAssetPath(boltRenderer.GetComponent<MeshFilter>().sharedMesh));
            Assert.AreEqual(2, boltRenderer.sharedMaterials.Length);
            foreach (var m in boltRenderer.sharedMaterials)
            {
                Assert.IsTrue(m.IsKeywordEnabled("_EMISSION"), m.name + " emissive");
                Assert.Greater(m.GetColor("_EmissionColor").maxColorComponent, 1f, m.name + " HDR emission for bloom");
            }
            Assert.That(Vector3.Angle(boltRenderer.transform.forward, prefab.transform.forward), Is.LessThan(0.1f), "bolt nose points along flight (+Z)");

            var target = Block(new Vector3(300f, 1.3f, 6f), new Vector3(1f, 2.6f, 1f), DamageDomain.Physical);
            var shot = Object.Instantiate(prefab, new Vector3(300f, 1.3f, 0f), Quaternion.identity).GetComponent<PlayerProjectile>();
            shot.Launch(null, Vector3.forward, DamageDomain.Physical, 25f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(75f, target.GetComponent<Health>().CurrentHealth, 0.001f);
        }
    }
}
#endif
