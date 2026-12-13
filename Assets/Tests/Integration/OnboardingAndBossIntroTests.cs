using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace TheBond.Integration.Tests
{
    /// <summary>
    /// Sector 1 COMBAT BASICS checklist (ticks off from CORE's fire / skill, Soul Dash and Bond Sync events, then fades)
    /// and the once-per-sector boss entry banner.
    /// </summary>
    public class OnboardingAndBossIntroTests
    {
        static readonly Type Run = Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true);
        public static readonly string[] Arenas = { "FirstArena", "SecondArena", "ThirdArena", "FourthArena", "FifthArena" };
        static readonly string[] Titles =
        {
            "APEX THREAT // SAND WORM", "APEX THREAT // CYBER SPIDER", "APEX THREAT // TWIN VANGUARD",
            "APEX THREAT // IRON WARDEN MECHA", "FINAL MIRROR // REPLICA",
        };

        [UnitySetUp]
        public IEnumerator FreshRun()
        {
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            Run.GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
        }

        static IEnumerator Load(string scene)
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Scenes/Game/{scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();
            yield return null;
            yield return null;
        }

        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static Component Hud() => OnFlow("ArenaHud");
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static T F<T>(object o, string name) => (T)o.GetType().GetField(name).GetValue(o);
        static object[] Zones() => ((IEnumerable)Get(OnFlow("ZoneDirector"), "Zones")).Cast<object>().ToArray();
        static GameObject Player() => GameObject.Find("Player");
        static int Done() => (int)Get(Hud(), "OnboardingCompletedCount");

        /// <summary>Raises a CORE component's event as if the player had done it (field-like event backing delegate).</summary>
        static void Raise(Component source, string evt, params object[] args)
        {
            FieldInfo field = source.GetType().GetField(evt, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"{source.GetType().Name}.{evt}");
            var handler = (Delegate)field.GetValue(source);
            Assert.IsNotNull(handler, $"the HUD listens to {source.GetType().Name}.{evt}");
            handler.DynamicInvoke(args);
        }

        static void Teleport(Vector3 position)
        {
            var controller = Player().GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            Player().transform.position = position;
            if (controller != null) controller.enabled = true;
        }

        static IEnumerator KillZone(int index)
        {
            foreach (Health enemy in F<Health[]>(Zones()[index], "enemies"))
                if (!enemy.IsDead) enemy.TryDamage(100000f, enemy.Domain);
            yield return null;
            yield return null;
        }

        static IEnumerator StartBossFight()
        {
            yield return KillZone(0);
            yield return KillZone(1);
            Teleport(new Vector3(66f, 0f, 0f));   // past the Boss Climax trigger
            yield return null;
            yield return null;
            Assert.IsTrue((bool)Get(Hud(), "BossBarVisible"), "the boss fight started");
        }

        // ---------------------------------------------------------------- Onboarding
        [UnityTest]
        public IEnumerator Onboarding_SectorOneTicksOffEachStepThenFadesOut()
        {
            yield return Load("FirstArena");
            Component hud = Hud();
            Assert.IsTrue((bool)Get(hud, "MicroOnboardingVisible"), "Sector 1 shows COMBAT BASICS");
            Assert.AreEqual(0, Done());
            Transform panel = ((Component)hud).GetComponentsInChildren<Transform>(true).First(t => t.name == "Combat Basics");
            Assert.IsTrue(panel.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), "never blocks aiming or clicks");
            StringAssert.Contains("COMBAT BASICS", string.Join("|", panel.GetComponentsInChildren<Text>(true).Select(t => t.text)));

            GameObject player = Player();
            Raise(player.GetComponent<PlayerShooter>(), "Fired", new object[] { null });
            Assert.AreEqual(1, Done());
            Assert.IsTrue((bool)Call(hud, "IsOnboardingStepDone", 0));
            Raise(player.GetComponent<PlayerAltFire>(), "SkillUsed", AltSkill.RailPiercer);
            Assert.AreEqual(1, Done(), "fire and skill share step 1");

            Raise(player.GetComponent<PlayerSoulLink>(), "SoulDashTriggered");
            Assert.AreEqual(2, Done());
            Assert.IsTrue((bool)Call(hud, "IsOnboardingStepDone", 1));
            Assert.IsFalse((bool)Call(hud, "IsOnboardingStepDone", 2));

            Raise(player.GetComponent<PlayerBondSync>(), "SyncTriggered", BondSyncTier.Mid);
            Assert.AreEqual(3, Done());
            yield return null;
            Assert.IsTrue((bool)Get(hud, "MicroOnboardingVisible"), "holds so all three ticks are seen");

            // 1.2 s hold with all three ticks, then a 0.6 s fade (unscaled).
            float start = Time.realtimeSinceStartup;
            bool sawFade = false;
            while ((bool)Get(hud, "MicroOnboardingVisible") && Time.realtimeSinceStartup - start < 4f)
            {
                float alpha = (float)Get(hud, "MicroOnboardingAlpha");
                if (alpha > 0f && alpha < 1f) sawFade = true;
                yield return null;
            }
            float shown = Time.realtimeSinceStartup - start;
            Assert.IsFalse((bool)Get(hud, "MicroOnboardingVisible"), "hidden after the fade");
            Assert.GreaterOrEqual(shown, 1.2f, "held long enough to see all three ticks");
            Assert.IsTrue(sawFade, "fades out rather than popping off");
        }

        [UnityTest]
        public IEnumerator Onboarding_HidesWhenTheBossFightStarts()
        {
            yield return Load("FirstArena");
            Assert.IsTrue((bool)Get(Hud(), "MicroOnboardingVisible"));
            yield return StartBossFight();
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.IsFalse((bool)Get(Hud(), "MicroOnboardingVisible"), "the boss fight stays unobstructed");
            Assert.AreEqual(0, Done());
        }

        [UnityTest]
        public IEnumerator Onboarding_OnlyInSectorOne([ValueSource(nameof(LaterArenas))] string arena)
        {
            yield return Load(arena);
            yield return null;
            Assert.IsFalse((bool)Get(Hud(), "MicroOnboardingVisible"));
        }

        static readonly string[] BossComms =
        {
            "Tremors under the slab—something buried is surfacing!",
            "Network sentinel inbound—watch the webbing on the floor!",
            "Twin Vanguard—they're split just like us, only obedient!",
            "Heavy warden locking the vault. Break its shield and push through.",
            "Same stance, zero pulse. It's my own replica.",
        };

        public static readonly string[] LaterArenas = { "SecondArena", "FifthArena" };

        // ---------------------------------------------------------------- Boss intro
        [UnityTest]
        public IEnumerator BossIntro_PlaysOncePerSectorWithItsTitle([ValueSource(nameof(Arenas))] string arena)
        {
            yield return Load(arena);
            Component hud = Hud();
            Assert.IsFalse((bool)Get(hud, "BossIntroVisible"));
            Assert.AreEqual(0, (int)Get(hud, "BossIntroTriggerCount"));

            yield return StartBossFight();
            Assert.IsTrue((bool)Get(hud, "BossIntroVisible"));
            Assert.AreEqual(Titles[Array.IndexOf(Arenas, arena)], Get(hud, "BossIntroText"));
            Assert.AreEqual(1, (int)Get(hud, "BossIntroTriggerCount"));
            // STILL ME: each sector's boss gets its own contact line on the comms banner.
            var comms = (System.Collections.Generic.List<string>)Get(hud, "CommsHistory");
            Assert.Contains(BossComms[Array.IndexOf(Arenas, arena)], comms);
            Transform strip = ((Component)hud).GetComponentsInChildren<Transform>(true).First(t => t.name == "Boss Intro");
            Assert.IsTrue(strip.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget));

            // Twin Vanguard: losing one twin swaps the bar's target; the banner does not replay.
            Health[] bosses = UnityEngine.Object.FindObjectsByType<Health>(FindObjectsSortMode.None)
                .Where(h => h.GetComponent("EnemyBoss") != null && !h.IsDead).ToArray();
            if (bosses.Length > 1) bosses[0].TryDamage(100000f, bosses[0].Domain);

            yield return new WaitForSecondsRealtime(1.35f);
            Assert.IsFalse((bool)Get(hud, "BossIntroVisible"), "gone after ~1.2 s");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(1, (int)Get(hud, "BossIntroTriggerCount"), "never re-triggers in the same sector");
            Assert.IsFalse((bool)Get(hud, "BossIntroVisible"));
        }

        [Test]
        public void BossIntro_FallbackTitleUsesTheBossName()
        {
            MethodInfo title = Type.GetType("TheBond.Managers.ArenaHud, Assembly-CSharp", true).GetMethod("BossIntroTitle");
            Assert.AreEqual("APEX THREAT // TEST HULK", title.Invoke(null, new object[] { 0, "Test Hulk" }));
            Assert.AreEqual("FINAL MIRROR // REPLICA", title.Invoke(null, new object[] { 5, "Mirror Operative" }));
        }
    }
}
