using System.Collections;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.TestTools;

namespace TheBond.Tests.Core
{
    public class PlayerCorePlayModeTests
    {
        private readonly System.Collections.Generic.List<GameObject> spawned = new System.Collections.Generic.List<GameObject>();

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
        }

        private Health Target(string name, Vector3 position, DamageDomain domain)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = new Vector3(1f, 2f, 1f);
            var h = go.AddComponent<Health>();
            JsonUtility.FromJsonOverwrite("{\"maxHealth\":100,\"domain\":" + (int)domain + "}", h);
            spawned.Add(go);
            CoreTestScene.SyncPhysics();
            return h;
        }

        private void Fire(Vector3 from, Vector3 direction, DamageDomain domain, float damage)
        {
            var go = new GameObject("TestProjectile");
            go.transform.position = from;
            spawned.Add(go);
            go.AddComponent<PlayerProjectile>().Launch(null, direction, domain, damage);
        }

        [Test]
        public void Health_RejectsOtherDomain_ClampsAndDiesOnce()
        {
            var h = Target("H", new Vector3(100f, 0f, 0f), DamageDomain.Physical);
            int died = 0;
            h.Died += _ => died++;
            Assert.IsFalse(h.TryDamage(10f, DamageDomain.Digital));
            Assert.IsFalse(h.TryDamage(0f, DamageDomain.Physical));
            Assert.IsTrue(h.TryDamage(30f, DamageDomain.Physical));
            Assert.AreEqual(70f, h.CurrentHealth, 0.001f);
            Assert.IsTrue(h.TryDamage(500f, DamageDomain.Physical));
            Assert.AreEqual(0f, h.CurrentHealth);
            Assert.IsTrue(h.IsDead);
            Assert.IsFalse(h.TryDamage(5f, DamageDomain.Physical));
            Assert.AreEqual(1, died);
        }

        [UnityTest]
        public IEnumerator PhysicalShot_DamagesPhysicalTarget()
        {
            var target = Target("Physical", new Vector3(0f, 1f, 5f), DamageDomain.Physical);
            Fire(new Vector3(0f, 1f, 0f), Vector3.forward, DamageDomain.Physical, 25f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(75f, target.CurrentHealth, 0.001f);
        }

        [UnityTest]
        public IEnumerator PhysicalShot_CannotDamageDigital_AndPassesThroughIt()
        {
            var digital = Target("Digital", new Vector3(20f, 1f, 4f), DamageDomain.Digital);
            var behind = Target("PhysicalBehind", new Vector3(20f, 1f, 8f), DamageDomain.Physical);
            Fire(new Vector3(20f, 1f, 0f), Vector3.forward, DamageDomain.Physical, 25f);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(100f, digital.CurrentHealth, 0.001f);
            Assert.AreEqual(75f, behind.CurrentHealth, 0.001f);
        }

        [UnityTest]
        public IEnumerator Dash_MovesNominalDistance_AndRespectsCooldown()
        {
            var go = new GameObject("TestPlayer");
            go.transform.position = new Vector3(-40f, 0f, 0f);
            go.AddComponent<CharacterController>();
            var motor = go.AddComponent<PlayerMotor>();
            spawned.Add(go);
            yield return null;

            Assert.AreEqual(2.4f, motor.DashDistance, 1e-4f, "16 m/s x 0.15 s dash");
            Assert.AreEqual(1.25f, motor.DashCooldown, 1e-4f);

            Vector3 start = go.transform.position;
            Assert.IsTrue(motor.TryDash(Vector3.right));
            Assert.IsFalse(motor.TryDash(Vector3.right), "Second dash must be blocked while dashing/cooling down");
            Assert.Greater(motor.DashCooldownRemaining, 0f);
            yield return new WaitForSeconds(0.4f);

            float moved = go.transform.position.x - start.x;
            Assert.AreEqual(motor.DashDistance, moved, 0.05f);
            Assert.IsFalse(motor.IsDashing);

            yield return new WaitForSeconds(motor.DashCooldown);
            Assert.IsTrue(motor.CanDash);
        }
    }
}
