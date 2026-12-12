using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Partner circular orbit (incl. wall safety and firing shift), partner skills Pulse Nova and Chain Arc,
    /// and the homing missile system (steering, Dash dodge, shoot-down, wall detonation, launcher salvo).
    /// Each test runs in a fresh, empty scene with small fixtures. Gameplay types live in Assembly-CSharp
    /// and are reached by reflection.
    /// </summary>
    public class CombatBuddyHomingPlayModeTests
    {
        Scene _scene;

        const string MissilePath = "Assets/Prefabs/Combat/PRJ_HomingMissile.prefab";
        const string PartnerPath = "Assets/Prefabs/Partner/DigitalPartner.prefab";

        static Type GameType(string fullName)
        {
            Type t = Type.GetType(fullName + ", Assembly-CSharp");
            Assert.IsNotNull(t, fullName);
            return t;
        }

        static object Get(object c, string prop) => c.GetType().GetProperty(prop).GetValue(c);
        static void SetP(object c, string prop, object v) => c.GetType().GetProperty(prop).SetValue(c, v);
        static object Call(object c, string method, params object[] args) =>
            Array.Find(c.GetType().GetMethods(), m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(c, args);

        static void SetF(object o, string field, object v)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(field, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (f != null) { f.SetValue(o, v); return; }
            }
            Assert.Fail($"field {field} not found on {o.GetType().Name}");
        }

        static GameObject LoadPrefab(string path)
        {
#if UNITY_EDITOR
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(p, path);
            return p;
#else
            Assert.Ignore("editor only"); return null;
#endif
        }

        GameObject Actor(string name, Vector3 position, DamageDomain domain, float maxHealth = 1000f)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.transform.position = position;
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f); col.height = 1.8f; col.radius = 0.4f;
            go.SetActive(false);
            var h = go.AddComponent<Health>();
            typeof(Health).GetField("domain", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, domain);
            typeof(Health).GetField("maxHealth", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, maxHealth);
            go.SetActive(true);
            return go;
        }

        GameObject Wall(Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Wall";
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.transform.position = center;
            go.transform.localScale = size;
            return go;
        }

        /// <summary>A bare partner (inactive until <paramref name="configure"/> ran) with Health, follower and optional auto-attack.</summary>
        GameObject Partner(Vector3 position, Transform follow, bool withAttack, Action<Component, Component> configure = null)
        {
            var go = new GameObject("Partner");
            SceneManager.MoveGameObjectToScene(go, _scene);
            go.transform.position = position;
            go.SetActive(false);
            var col = go.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, 1f, 0f); col.radius = 0.35f; col.isTrigger = true;
            var h = go.AddComponent<Health>();
            typeof(Health).GetField("domain", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, DamageDomain.Digital);
            Component follower = go.AddComponent(GameType("TheBond.Partner.PartnerFollower"));
            if (follow != null) Call(follower, "SetFollowTarget", follow);
            Component attack = withAttack ? go.AddComponent(GameType("TheBond.Partner.PartnerAutoAttack")) : null;
            configure?.Invoke(follower, attack);
            go.SetActive(true);
            return go;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        [UnitySetUp]
        public IEnumerator NewScene()
        {
            _scene = SceneManager.CreateScene("CombatBuddyHoming_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var others = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc != _scene && sc.isLoaded && !sc.name.StartsWith("InitTestScene")) others.Add(sc);
            }
            foreach (Scene sc in others) yield return SceneManager.UnloadSceneAsync(sc);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (go != null && go.transform.parent == null && go.scene.IsValid() && !go.scene.name.StartsWith("InitTestScene"))
                    Object.Destroy(go);
            yield return null;
        }

        // ---------------- Partner orbit ----------------

        [Test]
        public void PartnerPrefab_UsesCircularOrbit_WithSkills()
        {
            GameObject prefab = LoadPrefab(PartnerPath);
            Component follower = prefab.GetComponent("PartnerFollower");
            Assert.IsTrue((bool)Get(follower, "IsOrbiting"));
            Assert.AreEqual(2.2f, (float)Get(follower, "OrbitRadius"), 0.001f);
            Assert.AreEqual(1.4f, (float)Get(follower, "OrbitAngularSpeed"), 0.15f);
            Component attack = prefab.GetComponent("PartnerAutoAttack");
            Assert.IsTrue((bool)Get(attack, "PulseNovaEnabled"));
            Assert.IsTrue((bool)Get(attack, "ChainArcEnabled"));
            Assert.AreEqual(4.8f, (float)Get(attack, "PulseNovaRadius"), 0.001f);
            Assert.AreEqual(7f, (float)Get(attack, "PulseNovaCooldown"), 0.001f);
        }

        [UnityTest]
        public IEnumerator Orbit_CirclesOperative_AtRadius_AndLeansIntoVelocity()
        {
            GameObject op = Actor("Operative", Vector3.zero, DamageDomain.Physical, 100f);
            GameObject partner = Partner(new Vector3(-2.2f, 0f, 0f), op.transform, false);
            Component follower = partner.GetComponent("PartnerFollower");
            yield return Wait(1f);

            float swept = 0f, maxLean = 0f;
            Vector3 rel = partner.transform.position - op.transform.position;
            float last = Mathf.Atan2(rel.z, rel.x);
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                yield return null;
                float d = Flat(partner.transform.position, op.transform.position);
                Assert.That(d, Is.InRange(1.8f, 2.6f), "partner should orbit close to the 2.2 m radius");
                rel = partner.transform.position - op.transform.position;
                float a = Mathf.Atan2(rel.z, rel.x);
                swept += Mathf.DeltaAngle(last * Mathf.Rad2Deg, a * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                last = a;
                maxLean = Mathf.Max(maxLean, (float)Get(follower, "LeanDegrees"));
            }
            Assert.Greater(swept, 1.4f * 2f * 0.75f, $"partner should sweep ~2.8 rad in 2 s around the operative (swept {swept:F2})");
            Assert.Greater(maxLean, 3f, "partner should lean into its orbital velocity");
        }

        [UnityTest]
        public IEnumerator Orbit_StaysInsideWalls_WhenOperativeHugsWallAndCorner()
        {
            // Wall inner face at x = 1.3, a second wall's inner face at z = 2.0 (a corner).
            Wall(new Vector3(1.5f, 1f, 0f), new Vector3(0.4f, 2f, 20f));
            Wall(new Vector3(0f, 1f, 2.2f), new Vector3(20f, 2f, 0.4f));
            GameObject op = Actor("Operative", new Vector3(0.5f, 0f, -3f), DamageDomain.Physical, 100f);
            GameObject partner = Partner(new Vector3(-1.5f, 0f, -3f), op.transform, false);

            // Slide along the wall, then sit in the corner.
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                float z = t < 3f ? Mathf.Lerp(-3f, 1.3f, t / 3f) : 1.3f;
                op.transform.position = new Vector3(0.6f, 0f, z);
                yield return null;
                Vector3 p = partner.transform.position;
                Assert.Less(p.x, 1.3f - 0.05f, $"partner clipped into/through the side wall at {p} (t={t:F2})");
                Assert.Less(p.z, 2.0f - 0.05f, $"partner clipped into/through the corner wall at {p} (t={t:F2})");
                if (t > 0.5f) Assert.Less(Flat(p, op.transform.position), 3f, "partner should stay close to the operative");
            }
        }

        [UnityTest]
        public IEnumerator Orbit_ShiftsTowardTarget_WhenFiring_ThenResumes()
        {
            GameObject op = Actor("Operative", Vector3.zero, DamageDomain.Physical, 100f);
            GameObject target = Actor("Target", new Vector3(8f, 0f, 0f), DamageDomain.Digital, 100f);
            GameObject partner = Partner(new Vector3(-2.2f, 0f, 0f), op.transform, false,
                (f, _) => SetF(f, "orbitAngularSpeed", 0f));
            Component follower = partner.GetComponent("PartnerFollower");
            yield return Wait(1f);
            float restX = partner.transform.position.x;

            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                Call(follower, "NotifyFired", target.transform);
                yield return null;
            }
            Assert.Greater((float)Get(follower, "TargetShiftWeight"), 0.6f);
            Assert.Greater(partner.transform.position.x, restX + 0.3f, "partner should drift toward the target it is shooting");

            yield return Wait(1.2f);
            Assert.Less((float)Get(follower, "TargetShiftWeight"), 0.05f, "shift should fade out");
            Assert.AreEqual(restX, partner.transform.position.x, 0.15f, "partner should resume its orbit slot");
        }

        // ---------------- Partner skills ----------------

        [UnityTest]
        public IEnumerator PulseNova_HitsAllDigitalInRange_WhenTwoOrMoreClose()
        {
            GameObject partner = Partner(Vector3.zero, null, true, (_, a) => { SetF(a, "damage", 0f); SetF(a, "pulseNovaInitialDelay", 0f); });
            Component attack = partner.GetComponent("PartnerAutoAttack");
            Health a1 = Actor("DigitalA", new Vector3(2f, 0f, 0f), DamageDomain.Digital, 100f).GetComponent<Health>();
            Health a2 = Actor("DigitalB", new Vector3(-2f, 0f, 1.5f), DamageDomain.Digital, 100f).GetComponent<Health>();
            Health far = Actor("DigitalFar", new Vector3(5.6f, 0f, 0f), DamageDomain.Digital, 100f).GetComponent<Health>();
            Health phys = Actor("Physical", new Vector3(1f, 0f, -1f), DamageDomain.Physical, 100f).GetComponent<Health>();
            yield return null;
            yield return null;

            Assert.AreEqual(1, (int)Get(attack, "PulseNovaCount"));
            Assert.AreEqual(2, (int)Get(attack, "LastPulseNovaHits"));
            Assert.AreEqual(70f, a1.CurrentHealth, 0.01f);
            Assert.AreEqual(70f, a2.CurrentHealth, 0.01f);
            Assert.AreEqual(100f, far.CurrentHealth, 0.01f, "outside 4.8 m");
            Assert.AreEqual(100f, phys.CurrentHealth, 0.01f, "Pulse Nova is Digital only");
            Assert.IsNotNull(GameObject.Find("FX_ExpandingRing"), "cyan shockwave ring should spawn");

            yield return Wait(1f);
            Assert.AreEqual(1, (int)Get(attack, "PulseNovaCount"), "7 s cooldown");
            Assert.Greater((float)Get(attack, "PulseNovaCooldownRemaining"), 5f);
        }

        [UnityTest]
        public IEnumerator PulseNova_NeedsTwoTargets_AndPausesWhileOffline()
        {
            GameObject partner = Partner(Vector3.zero, null, true, (_, a) => { SetF(a, "damage", 0f); SetF(a, "pulseNovaInitialDelay", 0f); });
            Component attack = partner.GetComponent("PartnerAutoAttack");
            Actor("DigitalA", new Vector3(2f, 0f, 0f), DamageDomain.Digital, 100f);
            yield return Wait(0.4f);
            Assert.AreEqual(0, (int)Get(attack, "PulseNovaCount"), "one digital enemy is not a crowd");

            Call(attack, "SetOffline", 5f);
            Actor("DigitalB", new Vector3(0f, 0f, 2f), DamageDomain.Digital, 100f);
            yield return Wait(0.4f);
            Assert.AreEqual(0, (int)Get(attack, "PulseNovaCount"), "no skills while offline");

            Call(attack, "SetOffline", 0f);
            yield return null;
            yield return null;
            Assert.AreEqual(1, (int)Get(attack, "PulseNovaCount"));
        }

        [UnityTest]
        public IEnumerator ChainArc_JumpsToSecondDigital_OnEveryFourthPrimaryShot()
        {
            GameObject partner = Partner(Vector3.zero, null, true, (_, a) =>
            {
                SetF(a, "damage", 1f);
                SetF(a, "attackInterval", 0.05f);
                SetF(a, "pulseNovaEnabled", false);
            });
            Component attack = partner.GetComponent("PartnerAutoAttack");
            Health first = Actor("DigitalNear", new Vector3(2f, 0f, 0f), DamageDomain.Digital).GetComponent<Health>();
            Health second = Actor("DigitalSecond", new Vector3(5.5f, 0f, 1.5f), DamageDomain.Digital).GetComponent<Health>();
            Health physical = Actor("Physical", new Vector3(3f, 0f, 1f), DamageDomain.Physical).GetComponent<Health>();

            float timeout = 3f;
            while ((int)Get(attack, "PrimaryShotCount") < 3 && (timeout -= Time.deltaTime) > 0f) yield return null;
            Assert.AreEqual(3, (int)Get(attack, "PrimaryShotCount"));
            Assert.AreEqual(0, (int)Get(attack, "ChainArcCount"));
            Assert.AreEqual(second.MaxHealth, second.CurrentHealth, "no arc before the 4th shot");

            while ((int)Get(attack, "PrimaryShotCount") < 4 && (timeout -= Time.deltaTime) > 0f) yield return null;
            Assert.AreEqual(1, (int)Get(attack, "ChainArcCount"));
            Assert.AreSame(second, Get(attack, "LastChainArcTarget"));
            Assert.AreEqual(second.MaxHealth - 22f, second.CurrentHealth, 0.01f, "Chain Arc deals 22 Digital bonus damage");
            Assert.AreEqual(first.MaxHealth - 4f, first.CurrentHealth, 0.01f, "primary target only takes the 4 beam hits");
            Assert.AreEqual(physical.MaxHealth, physical.CurrentHealth, "arc never touches physical enemies");
            Assert.IsTrue((bool)Get(attack, "IsChainArcVisible"), "arc line VFX should show");

            while ((int)Get(attack, "PrimaryShotCount") < 7 && (timeout -= Time.deltaTime) > 0f) yield return null;
            Assert.AreEqual(1, (int)Get(attack, "ChainArcCount"), "only every 4th shot arcs");
        }

        [UnityTest]
        public IEnumerator ChainArc_NeedsSecondTargetWithin5_5m()
        {
            GameObject partner = Partner(Vector3.zero, null, true, (_, a) =>
            {
                SetF(a, "damage", 1f);
                SetF(a, "attackInterval", 0.05f);
                SetF(a, "pulseNovaEnabled", false);
                SetF(a, "range", 6f);
            });
            Component attack = partner.GetComponent("PartnerAutoAttack");
            Actor("DigitalNear", new Vector3(-2f, 0f, 0f), DamageDomain.Digital);
            Health tooFar = Actor("DigitalTooFar", new Vector3(4.5f, 0f, 0f), DamageDomain.Digital).GetComponent<Health>(); // 6.5 m from the first
            float timeout = 3f;
            while ((int)Get(attack, "PrimaryShotCount") < 4 && (timeout -= Time.deltaTime) > 0f) yield return null;
            Assert.AreEqual(4, (int)Get(attack, "PrimaryShotCount"));
            Assert.AreEqual(0, (int)Get(attack, "ChainArcCount"));
            Assert.AreEqual(tooFar.MaxHealth, tooFar.CurrentHealth);
        }

        // ---------------- Homing missile ----------------

        HomingMissileHandle SpawnMissile(Vector3 position, Vector3 direction, Transform target)
        {
            GameObject go = Object.Instantiate(LoadPrefab(MissilePath), position, Quaternion.LookRotation(direction));
            SceneManager.MoveGameObjectToScene(go, _scene);
            Component m = go.GetComponent("HomingMissileProjectile");
            Call(m, "Launch", direction, target, null, 0f);
            return new HomingMissileHandle { Go = go, Missile = m, Health = go.GetComponent<Health>() };
        }

        sealed class HomingMissileHandle
        {
            public GameObject Go;
            public Component Missile;
            public Health Health;
            public bool Alive => Go != null;
            public string EndReason => (string)Get(Missile, "EndReason");
        }

        static IEnumerator WaitUntilGone(HomingMissileHandle h, float timeout)
        {
            for (float t = 0f; t < timeout && h.Alive; t += Time.deltaTime) yield return null;
        }

        [Test]
        public void MissilePrefab_IsConfigured()
        {
            GameObject prefab = LoadPrefab(MissilePath);
            Component m = prefab.GetComponent("HomingMissileProjectile");
            Assert.IsNotNull(m);
            Assert.AreEqual(7.5f, (float)Get(m, "Speed"), 0.001f);
            Assert.AreEqual(105f, (float)Get(m, "TurnRate"), 0.001f);
            Assert.AreEqual(3.6f, (float)Get(m, "Lifetime"), 0.001f);
            Assert.AreEqual(18f, (float)Get(m, "Damage"), 0.001f);
            Assert.AreEqual(DamageDomain.Physical, (DamageDomain)Get(m, "Domain"));
            Health h = prefab.GetComponent<Health>();
            Assert.IsNotNull(h);
            Assert.AreEqual(10f, h.MaxHealth);
            Assert.AreEqual(DamageDomain.Physical, h.Domain);
            Transform hit = prefab.transform.Find("HitCollider");
            Assert.IsNotNull(hit);
            Assert.AreEqual(2, hit.gameObject.layer, "hit collider on layer 2 (Ignore Raycast)");
            Assert.IsFalse(hit.GetComponent<Collider>().isTrigger, "player shots ignore triggers");
            Assert.IsNotNull(prefab.GetComponentInChildren<TrailRenderer>(), "smoke trail");
            Assert.IsNotNull(prefab.GetComponentInChildren<Light>(), "warhead glow");
        }

        [UnityTest]
        public IEnumerator Missile_SteersTowardOperative_AndHits()
        {
            Health op = Actor("Operative", new Vector3(0f, 0f, 10f), DamageDomain.Physical, 100f).GetComponent<Health>();
            HomingMissileHandle m = SpawnMissile(new Vector3(0f, 1.2f, 0f), Vector3.right, op.transform);
            float startAngle = Vector3.Angle(Vector3.right, op.transform.position - m.Go.transform.position);
            yield return Wait(0.4f);
            Vector3 heading = (Vector3)Get(m.Missile, "Direction");
            Vector3 toTarget = Vector3.ProjectOnPlane(op.transform.position - m.Go.transform.position, Vector3.up);
            Assert.Less(Vector3.Angle(heading, toTarget), startAngle - 15f, "missile should turn toward the operative");

            yield return WaitUntilGone(m, 4f);
            Assert.IsFalse(m.Alive);
            Assert.AreEqual("hit", m.EndReason);
            Assert.AreEqual(82f, op.CurrentHealth, 0.01f, "18 Physical damage");
        }

        [UnityTest]
        public IEnumerator Missile_DashIFrames_DodgeCleanly()
        {
            Health op = Actor("Operative", new Vector3(6f, 0f, 0f), DamageDomain.Physical, 100f).GetComponent<Health>();
            op.IsInvulnerable = true; // dashing for the whole flight
            HomingMissileHandle m = SpawnMissile(new Vector3(0f, 1.2f, 0f), Vector3.right, op.transform);
            yield return WaitUntilGone(m, 4.5f);
            Assert.IsFalse(m.Alive);
            Assert.AreEqual("expired", m.EndReason, "the missile flies through a dashing target and burns out");
            Assert.GreaterOrEqual((int)Get(m.Missile, "DodgeCount"), 1);
            Assert.AreEqual(100f, op.CurrentHealth, "no damage through dash i-frames");
        }

        [UnityTest]
        public IEnumerator Missile_CanBeShotDown_ByPlayerShot()
        {
            GameObject opGo = Actor("Operative", Vector3.zero, DamageDomain.Physical, 100f);
            Health op = opGo.GetComponent<Health>();
            HomingMissileHandle m = SpawnMissile(new Vector3(0f, 1.2f, 12f), Vector3.back, opGo.transform);
            bool died = false;
            m.Health.Died += _ => died = true;
            yield return Wait(0.2f);

            var shotGo = new GameObject("PlayerShot");
            SceneManager.MoveGameObjectToScene(shotGo, _scene);
            shotGo.transform.position = new Vector3(0f, 1.2f, 0.8f);
            var shot = shotGo.AddComponent<PlayerProjectile>();
            shot.Launch(opGo.transform, Vector3.forward, DamageDomain.Physical, 25f);

            yield return WaitUntilGone(m, 1.5f);
            Assert.IsTrue(died, "10 HP missile should die to one player shot");
            Assert.IsFalse(m.Alive);
            Assert.AreEqual("shot", m.EndReason);
            Assert.AreEqual(100f, op.CurrentHealth, "shot down before impact");
        }

        [UnityTest]
        public IEnumerator Missile_DetonatesOnWalls()
        {
            Health op = Actor("Operative", new Vector3(0f, 0f, 8f), DamageDomain.Physical, 100f).GetComponent<Health>();
            Wall(new Vector3(0f, 1f, 4f), new Vector3(6f, 2f, 0.4f));
            HomingMissileHandle m = SpawnMissile(new Vector3(0f, 1.2f, 0f), Vector3.forward, op.transform);
            yield return WaitUntilGone(m, 3f);
            Assert.IsFalse(m.Alive);
            Assert.AreEqual("wall", m.EndReason);
            Assert.AreEqual(100f, op.CurrentHealth);
        }

        [UnityTest]
        public IEnumerator Launcher_TelegraphsThenFiresTwoMissileSalvo()
        {
            GameObject op = Actor("Operative", new Vector3(0f, 0f, 10f), DamageDomain.Physical, 100f);
            GameObject mech = Actor("MissileMech", Vector3.zero, DamageDomain.Physical, 300f);
            mech.SetActive(false);
            Type audioType = GameType("TheBond.Combat.CombatAudio");
            Component audio = mech.AddComponent(audioType);
            Component launcher = mech.AddComponent(GameType("TheBond.Combat.MissileLauncherAttack"));
            Call(launcher, "SetMissilePrefab", LoadPrefab(MissilePath).GetComponent("HomingMissileProjectile"));
            Call(launcher, "SetTarget", op.transform);
            SetF(launcher, "firstAttackDelay", 0f);
            mech.SetActive(true);

            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(launcher, "IsTelegraphing"), "lock-on telegraph first");
            Assert.AreEqual(0.55f, (float)Get(launcher, "TelegraphTime"), 0.001f);
            Assert.IsTrue(mech.transform.Find("LockLaser_L").GetComponent<LineRenderer>().enabled, "lock laser shows");
            Assert.IsNotNull(GameObject.Find("FX_Telegraph_Circle"), "lock ring under the operative");

            yield return Wait(0.35f);
            Assert.AreEqual(0, (int)Get(launcher, "MissilesFired"), "nothing fires during the telegraph");

            float timeout = 1f;
            while ((int)Get(launcher, "MissilesFired") < 2 && (timeout -= Time.deltaTime) > 0f) yield return null;
            Assert.AreEqual(1, (int)Get(launcher, "SalvosFired"));
            Assert.AreEqual(2, (int)Get(launcher, "MissilesFired"));
            Assert.IsFalse((bool)Get(launcher, "IsTelegraphing"));
            Assert.AreEqual("MissileLaunch", Get(audio, "LastPlayed").ToString());

            var list = (IEnumerable)Get(launcher, "LastSalvo");
            var missiles = new List<Component>();
            foreach (object o in list) missiles.Add((Component)o);
            Assert.AreEqual(2, missiles.Count);
            Assert.Less(missiles[0].transform.position.x, 0f, "first missile from the left pod");
            Assert.Greater(missiles[1].transform.position.x, 0f, "second missile from the right pod");

            AudioClip clip = (AudioClip)audioType.GetMethod("GetClip").Invoke(null, new[] { Enum.Parse(GameType("TheBond.Combat.CombatSfx"), "MissileLaunch") });
            Assert.Greater(clip.length, 0.5f, "MissileLaunch is synthesized");
        }
    }
}
