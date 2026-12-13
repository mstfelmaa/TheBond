using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TheBond.Combat.Tests
{
    /// <summary>
    /// Boss death feedback: only an enemy with EnemyBoss triggers BossDeathShowcase; the last boss gets the grand
    /// burst and a 0.35 s unscaled slow-mo that always restores Time.timeScale to 1 (even after the boss object is
    /// destroyed); an S3 twin dying while its partner lives gets only the medium burst; a pause (timeScale 0) is
    /// never overwritten. COMBAT scripts live in Assembly-CSharp, so they are reached by reflection.
    /// </summary>
    public class CombatBossDeathFeedbackTests
    {
        Scene _scene;
        static Type T(string name) => Type.GetType(name + ", Assembly-CSharp");
        static Type Showcase => T("TheBond.Enemies.BossDeathShowcase");

        static object S(string prop)
        {
            var p = Showcase.GetProperty(prop, BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(p, "BossDeathShowcase." + prop);
            return p.GetValue(null);
        }
        static int BurstCount => (int)S("BossDeathBurstCount");
        static int TwinCount => (int)S("TwinBurstCount");
        static bool SlowMoActive => (bool)S("IsSlowMoActive");
        static bool FullSlowMo => (bool)S("IsFullSlowMoActive");
        static Vector3 LastPos => (Vector3)S("LastBurstPosition");
        static void ResetShowcase() => Showcase.GetMethod("ResetForTests", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);

        [UnitySetUp]
        public IEnumerator FreshScene()
        {
            Assert.IsNotNull(Showcase, "BossDeathShowcase type");
            Time.timeScale = 1f;
            ResetShowcase();
            _scene = SceneManager.CreateScene("BossDeath_" + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(_scene);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            ResetShowcase();
            Time.timeScale = 1f;
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
            Time.timeScale = 1f;
        }

        GameObject Enemy(string name, Vector3 at, bool boss)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.position = at;
            if (boss) go.AddComponent(T("TheBond.Enemies.EnemyBoss"));
            go.AddComponent(T("TheBond.Enemies.EnemyDeathHandler")); // adds Health (RequireComponent)
            Assert.IsNotNull(go.GetComponent<Health>());
            return go;
        }

        static void Kill(GameObject go)
        {
            Assert.IsTrue(go.GetComponent<Health>().TryDamageAnyDomain(100000f), go.name + " takes the killing blow");
            Assert.IsTrue(go.GetComponent<Health>().IsDead);
        }

        static IEnumerator Real(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

        static int Count(string name)
        {
            int n = 0;
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                if (go.name == name) n++;
            return n;
        }

        [UnityTest]
        public IEnumerator NormalEnemyDeath_TriggersNoBossSlowMoOrBurst()
        {
            var mob = Enemy("Mob", new Vector3(500f, 0f, 0f), false);
            yield return null;
            Kill(mob);
            yield return null;
            Assert.AreEqual(0, BurstCount, "no grand burst for a normal mob");
            Assert.AreEqual(0, TwinCount, "no twin burst for a normal mob");
            Assert.IsFalse(SlowMoActive);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f, "mobs never slow time");
            Assert.AreEqual(0, Count("FX_BossDeathFlash"));
        }

        [UnityTest]
        public IEnumerator FinalBossDeath_BurstAndSlowMo_RestoresTimeScaleAfterBossIsDestroyed()
        {
            Vector3 at = new Vector3(520f, 0f, 0f);
            var boss = Enemy("Boss", at, true);
            yield return null;
            Kill(boss);
            Assert.AreEqual(1, BurstCount, "grand burst on the final boss");
            Assert.AreEqual(0, TwinCount);
            Assert.Less(Vector3.Distance(at + Vector3.up * 1.2f, LastPos), 0.01f, "burst at the boss's chest");
            Assert.Less(Time.timeScale, 0.5f, "dramatic slow-mo");
            Assert.AreEqual(0.22f, Time.timeScale, 1e-4f);
            Assert.IsTrue(SlowMoActive);
            Assert.IsTrue(FullSlowMo);
            Assert.AreEqual(1, Count("FX_BossDeathFlash"), "white-hot flash core");
            Assert.GreaterOrEqual(Count("FX_BossDeathShard"), 14, "radial energy shards");
            Assert.GreaterOrEqual(Count("FX_ExpandingRing"), 1, "first ring is immediate");
            yield return Real(0.15f);
            Assert.GreaterOrEqual(Count("FX_ExpandingRing"), 3, "three staggered rings");
            Assert.Less(Time.timeScale, 0.5f, "still slow inside the 0.35 s window");
            yield return Real(0.15f);
            Assert.Less(Time.timeScale, 0.5f, "still slow at 0.3 s");

            // The boss object is destroyed (0.2 s scaled) while the slow-mo is still running; it must still end cleanly.
            for (float t = 0f; boss != null && t < 3f; t += Time.unscaledDeltaTime) yield return null;
            Assert.IsTrue(boss == null, "boss object removed");
            yield return Real(0.6f);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f, "time scale restored to 1");
            Assert.IsFalse(SlowMoActive);
        }

        [UnityTest]
        public IEnumerator DuoBosses_FirstTwinGetsMediumBurstOnly_LastTwinGetsFullSlowMo()
        {
            var a = Enemy("TwinPhysical", new Vector3(540f, 0f, 0f), true);
            var b = Enemy("TwinDigital", new Vector3(544f, 0f, 0f), true);
            yield return null;

            Kill(a);
            Assert.AreEqual(0, BurstCount, "no grand burst while the other twin lives");
            Assert.AreEqual(1, TwinCount, "medium burst for the first twin");
            Assert.IsFalse(FullSlowMo, "no full slow-mo yet");
            Assert.Greater(Time.timeScale, 0.22f + 0.1f, "at most a short mini hitstop, not the 0.22 slow-mo");
            yield return Real(0.3f);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f, "the mini hitstop is over after ~0.17 s");
            Assert.IsFalse(SlowMoActive);

            Kill(b);
            Assert.AreEqual(1, BurstCount, "grand burst for the last twin");
            Assert.AreEqual(1, TwinCount);
            Assert.IsTrue(FullSlowMo);
            Assert.Less(Time.timeScale, 0.5f);
            Assert.Less(Vector3.Distance(new Vector3(544f, 1.2f, 0f), LastPos), 0.01f);
            yield return Real(0.7f);
            Assert.AreEqual(1f, Time.timeScale, 1e-5f);
            Assert.IsFalse(SlowMoActive);
        }

        [UnityTest]
        public IEnumerator PauseDuringSlowMo_IsNeverOverwritten()
        {
            var boss = Enemy("Boss", new Vector3(560f, 0f, 0f), true);
            yield return null;
            Kill(boss);
            Assert.Less(Time.timeScale, 0.5f);
            yield return Real(0.1f);
            Time.timeScale = 0f; // ESC / buff picker pauses mid slow-mo
            yield return Real(0.6f);
            Assert.AreEqual(0f, Time.timeScale, "the slow-mo never unpauses the game");
            Assert.IsFalse(SlowMoActive, "slow-mo window finished");
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator BossDyingWhilePaused_SkipsSlowMo_KeepsPause()
        {
            var boss = Enemy("Boss", new Vector3(580f, 0f, 0f), true);
            yield return null;
            Time.timeScale = 0f;
            Kill(boss);
            Assert.AreEqual(1, BurstCount, "the burst still plays");
            Assert.AreEqual(1, (int)S("SkippedWhilePaused"));
            Assert.IsFalse(SlowMoActive);
            yield return Real(0.2f);
            Assert.AreEqual(0f, Time.timeScale);
            Time.timeScale = 1f;
        }
    }
}
