using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Katana deflect: a Melee Blade slash in front of an incoming EnemyProjectile sends it back gold, faster and
    /// harder into its (Digital) shooter through TryDamageAnyDomain, grants Bond Sync charge and raises
    /// KatanaDeflectListener.Deflected; a deflected shot cannot be deflected twice and flies through the operative.
    /// COMBAT scripts live in Assembly-CSharp, so they are reached by reflection.
    /// </summary>
    public class CombatKatanaDeflectTests
    {
        Scene _scene;
        static Type T(string name) => Type.GetType(name + ", Assembly-CSharp");
        static Type ProjectileType => T("TheBond.Enemies.EnemyProjectile");
        static Type ListenerType => T("TheBond.Combat.KatanaDeflectListener");

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            Assert.IsNotNull(ProjectileType, "EnemyProjectile type");
            Assert.IsNotNull(ListenerType, "KatanaDeflectListener type");
            Time.timeScale = 1f;
            _scene = SceneManager.CreateScene("KatanaDeflect_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "TestFloor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        static Health AddHealth(GameObject go, DamageDomain domain)
        {
            var h = go.AddComponent<Health>();
            typeof(Health).GetField("domain", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(h, domain);
            return h;
        }

        static GameObject Operative(Vector3 at, Vector3 facing)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "TestOperative";
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
            AddHealth(go, DamageDomain.Physical);
            go.AddComponent<PlayerBondSync>();
            var shooter = go.AddComponent<PlayerShooter>();
            shooter.SetWeapon(WeaponId.MeleeBlade);
            return go;
        }

        static GameObject Enemy(Vector3 at, DamageDomain domain)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "TestShooterEnemy";
            go.transform.position = at;
            AddHealth(go, domain);
            go.AddComponent(T("TheBond.Enemies.EnemyPursuer"));
            return go;
        }

        static Component Projectile(Vector3 at, Vector3 dir, Health owner)
        {
            var go = new GameObject("TestEnemyBolt");
            go.transform.position = at;
            Component p = go.AddComponent(ProjectileType);
            ProjectileType.GetMethod("Launch", new[] { typeof(Vector3), typeof(Health) }).Invoke(p, new object[] { dir, owner });
            return p;
        }

        static object Get(Component c, string prop) => c.GetType().GetProperty(prop).GetValue(c);
        static bool IsDeflected(Component p) => (bool)Get(p, "IsDeflected");
        static bool TryDeflect(Component p, Vector3 dir, Health by) =>
            (bool)ProjectileType.GetMethod("TryDeflect").Invoke(p, new object[] { dir, by });
        static void RefreshListener() => ListenerType.GetMethod("RefreshNow", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);

        [UnityTest]
        public IEnumerator Slash_DeflectsIncomingBolt_BackIntoDigitalShooter_ChargesBond_RaisesEvent()
        {
            var player = Operative(new Vector3(0f, 1f, 0f), Vector3.forward);
            var enemy = Enemy(new Vector3(0f, 1f, 9f), DamageDomain.Digital);
            Health enemyHealth = enemy.GetComponent<Health>();
            Health playerHealth = player.GetComponent<Health>();
            var bond = player.GetComponent<PlayerBondSync>();
            RefreshListener();
            yield return null;

            int raised = 0, raisedCount = 0;
            Vector3 raisedAt = Vector3.zero;
            var ev = ListenerType.GetEvent("Deflected", BindingFlags.Public | BindingFlags.Static);
            Action<Vector3, int> handler = (at, n) => { raised++; raisedCount += n; raisedAt = at; };
            ev.AddEventHandler(null, handler);
            try
            {
                // A physical bolt from the digital shooter, 2 m in front of the operative and flying at her.
                Component bolt = Projectile(new Vector3(0f, 1f, 2f), Vector3.back, enemyHealth);
                float speedBefore = (float)Get(bolt, "Speed");
                float damageBefore = (float)Get(bolt, "Damage");
                float chargeBefore = bond.BondSyncCharge01;
                float enemyBefore = enemyHealth.CurrentHealth;
                float playerBefore = playerHealth.CurrentHealth;

                Assert.IsTrue(player.GetComponent<PlayerShooter>().TrySlash(), "blade slashed");

                Assert.IsTrue(IsDeflected(bolt), "slash deflected the bolt");
                Assert.AreEqual(1, raised, "Deflected raised once for the swing");
                Assert.AreEqual(1, raisedCount, "one projectile reported");
                Assert.Less(Vector3.Distance(new Vector3(raisedAt.x, 0f, raisedAt.z), new Vector3(0f, 0f, 2f)), 0.6f, "event at the bolt");
                Assert.Greater(bond.BondSyncCharge01, chargeBefore + 0.09f, "Bond Sync charge granted");
                Assert.AreEqual(speedBefore * 1.65f, (float)Get(bolt, "Speed"), 0.01f, "deflect speed x1.65");
                Assert.AreEqual(damageBefore * 2.2f, (float)Get(bolt, "Damage"), 0.01f, "deflect damage x2.2");
                Assert.Greater(((Vector3)Get(bolt, "Direction")).z, 0.95f, "aimed back at the shooter");
                Assert.AreSame(playerHealth, Get(bolt, "Owner"), "deflector owns the shot");

                float expected = damageBefore * 2.2f;
                float t = 0f;
                while (bolt != null && t < 2f) { t += Time.deltaTime; yield return null; }
                Assert.AreEqual(enemyBefore - expected, enemyHealth.CurrentHealth, 0.01f,
                    "deflected physical bolt damaged the Digital enemy (TryDamageAnyDomain)");
                Assert.AreEqual(playerBefore, playerHealth.CurrentHealth, 0.01f, "operative untouched");
            }
            finally { ev.RemoveEventHandler(null, handler); }
        }

        [UnityTest]
        public IEnumerator DeflectedBolt_CannotBeDeflectedTwice_AndNeverHitsThePlayer()
        {
            var player = Operative(new Vector3(0f, 1f, 0f), Vector3.forward);
            Health playerHealth = player.GetComponent<Health>();
            var enemy = Enemy(new Vector3(6f, 1f, 9f), DamageDomain.Physical);
            Health enemyHealth = enemy.GetComponent<Health>();
            yield return null;
            float playerBefore = playerHealth.CurrentHealth;
            float enemyBefore = enemyHealth.CurrentHealth;

            // Deflected by "someone" with the shooter gone from its line: the fallback sends it straight through
            // the operative. It must fly through her and never hit her.
            Component bolt = Projectile(new Vector3(0f, 1f, 3f), Vector3.forward, null);
            Assert.IsTrue(TryDeflect(bolt, Vector3.back, null), "first deflect accepted");
            Assert.IsTrue(IsDeflected(bolt));
            float damage = (float)Get(bolt, "Damage");
            Assert.IsFalse(TryDeflect(bolt, Vector3.forward, playerHealth), "second deflect refused");
            Assert.AreEqual(damage, (float)Get(bolt, "Damage"), 0.001f, "no second damage boost");
            Assert.Less(((Vector3)Get(bolt, "Direction")).z, -0.95f, "direction unchanged by the refused deflect");

            float t = 0f;
            while (bolt != null && t < 3f) { t += Time.deltaTime; yield return null; }
            Assert.AreEqual(playerBefore, playerHealth.CurrentHealth, 0.01f, "deflected bolt never damages the player");
            Assert.AreEqual(enemyBefore, enemyHealth.CurrentHealth, 0.01f, "enemy off the line untouched");
        }
    }
}
