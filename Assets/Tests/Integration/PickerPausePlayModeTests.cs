using System.Collections;
using System.Linq;
using NUnit.Framework;
using TheBond.Player;
using TheBond.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TheBond.Integration.Tests
{
    /// <summary>The buff terminal picker pauses the game and always gives time and controls back.</summary>
    public class PickerPausePlayModeTests
    {
        static object Get(object o, string property) => o.GetType().GetProperty(property).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
        static Component OnFlow(string type) => GameObject.Find("Arena Flow").GetComponent(type);
        static GameObject Player() => GameObject.Find("Player");
        static Behaviour[] Controls() => new Behaviour[]
        {
            Player().GetComponent<PlayerMotor>(), Player().GetComponent<PlayerShooter>(), Player().GetComponent<PlayerAltFire>(),
            Player().GetComponent<PlayerBondSync>(), Player().GetComponent<PlayerAim>()
        }.Where(b => b != null).ToArray();

        [SetUp]
        public void SetUp()
        {
            System.Type.GetType("TheBond.Managers.NarrativeRun, Assembly-CSharp", true).GetMethod("ResetRun").Invoke(null, null);
            RunEconomy.ResetMetaForTests();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            PlayerUpgradeRun.Reset();
        }

        static IEnumerator LoadAndOpenPicker()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Game/FirstArena.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            Assert.AreEqual(1f, Time.timeScale, "a fresh arena runs at normal speed");
            Component zones = OnFlow("ZoneDirector");
            Call(zones, "OpenGate", 0);   // lights terminal 1 while zone 1's enemies are still alive
            object zone = ((IEnumerable)Get(zones, "Zones")).Cast<object>().First();
            var terminal = (Component)zone.GetType().GetField("terminal").GetValue(zone);
            Call(terminal, "RequestOpen");
            yield return null;
        }

        [UnityTest]
        public IEnumerator OpeningThePicker_FreezesTime_AndPickingRestoresIt()
        {
            yield return LoadAndOpenPicker();
            Component hud = OnFlow("ArenaHud");
            Assert.IsTrue((bool)Get(hud, "TerminalPickerVisible"));
            Assert.AreEqual(0f, Time.timeScale, "the picker pauses the game");
            Assert.IsTrue((bool)Get(hud, "PausedForPicker"));
            Assert.IsTrue(Controls().Length >= 4);
            Assert.IsTrue(Controls().All(c => !c.enabled), "move / dash / fire / alt-fire / sync / aim are off while choosing");

            Health[] enemies = GameObject.Find("Enemies").GetComponentsInChildren<Health>().Where(h => !h.IsDead).ToArray();
            Assert.IsNotEmpty(enemies);
            Vector3[] before = enemies.Select(e => e.transform.position).ToArray();
            Vector3 playerBefore = Player().transform.position;
            for (int i = 0; i < 20; i++) yield return null;
            for (int i = 0; i < enemies.Length; i++)
                Assert.Less(Vector3.Distance(before[i], enemies[i].transform.position), 0.001f, $"{enemies[i].name} does not move while paused");
            Assert.Less(Vector3.Distance(playerBefore, Player().transform.position), 0.001f, "the player does not move while paused");
            Assert.AreEqual(0f, Time.timeScale);

            string[] titles = (string[])Get(hud, "TerminalCardTitles");
            Call(hud, "PickTerminalCard", 0);
            Assert.IsFalse((bool)Get(hud, "TerminalPickerVisible"));
            Assert.AreEqual(1, PlayerUpgradeRun.Count, "the picked card is installed");
            Assert.IsTrue(PlayerStatusPresets.Catalog.Any(c => c.Label == titles[0] && PlayerUpgradeRun.Contains(c.Id)));
            Assert.AreEqual(1f, Time.timeScale, "picking a card restores time");
            Assert.IsFalse((bool)Get(hud, "PausedForPicker"));
            Assert.IsTrue(Controls().All(c => !c.enabled), "controls stay off on the click frame, so the click is not a shot");
            yield return null;
            yield return null;
            Assert.IsTrue(Controls().All(c => c.enabled), "controls come back the frame after");
        }

        [UnityTest]
        public IEnumerator ClosingThePicker_RestoresTimeAndControls()
        {
            yield return LoadAndOpenPicker();
            Component hud = OnFlow("ArenaHud");
            Assert.AreEqual(0f, Time.timeScale);
            Call(hud, "ClosePicker");
            Assert.AreEqual(1f, Time.timeScale);
            yield return null;
            yield return null;
            Assert.IsTrue(Controls().All(c => c.enabled));
            Assert.AreEqual(0, PlayerUpgradeRun.Count, "closing installs nothing");
        }

        [UnityTest]
        public IEnumerator DestroyingTheHud_RestoresTimeAndControls()
        {
            yield return LoadAndOpenPicker();
            Assert.AreEqual(0f, Time.timeScale);
            Object.Destroy(OnFlow("ArenaHud"));
            yield return null;
            Assert.AreEqual(1f, Time.timeScale, "OnDestroy never leaves time frozen");
            Assert.IsTrue(Controls().All(c => c.enabled), "OnDestroy gives the player controls back");
        }

        [UnityTest]
        public IEnumerator ReloadingTheScene_WhilePaused_StartsAtNormalSpeed()
        {
            yield return LoadAndOpenPicker();
            Assert.AreEqual(0f, Time.timeScale);
            Call(OnFlow("ArenaFlow"), "Restart");
            yield return null;
            yield return null;
            Assert.AreEqual(1f, Time.timeScale, "a restart never leaks a frozen timeScale");
            Assert.IsFalse((bool)Get(OnFlow("ArenaHud"), "TerminalPickerVisible"));
        }
    }
}
