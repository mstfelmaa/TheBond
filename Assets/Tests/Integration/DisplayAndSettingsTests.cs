using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace TheBond.Integration.Tests
{
    /// <summary>Saved master volume + fullscreen / windowed: the main menu SETTINGS overlay and the Esc pause menu toggle.</summary>
    public class DisplayAndSettingsTests
    {
        const string VolumeKey = "TheBond.MasterVolume", FullscreenKey = "TheBond.Fullscreen";
        static readonly Type Settings = Type.GetType("TheBond.Managers.GameDisplaySettings, Assembly-CSharp", true);
        float savedVolume;
        int savedFullscreen;

        [SetUp]
        public void Remember()
        {
            savedVolume = PlayerPrefs.GetFloat(VolumeKey, 1f);
            savedFullscreen = PlayerPrefs.GetInt(FullscreenKey, 1);
            PlayerPrefs.DeleteKey(FullscreenKey);
            PlayerPrefs.SetFloat(VolumeKey, 1f);
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = 1f;
            PlayerPrefs.SetFloat(VolumeKey, savedVolume);
            PlayerPrefs.SetInt(FullscreenKey, savedFullscreen);
            AudioListener.volume = savedVolume;
        }

        static object Get(Component c, string property) => c.GetType().GetProperty(property).GetValue(c);
        static void Call(Component c, string method) => c.GetType().GetMethod(method, Type.EmptyTypes).Invoke(c, null);
        static bool IsFullscreen() => (bool)Settings.GetProperty("IsFullscreen").GetValue(null);

        [UnityTest]
        public IEnumerator MainMenu_SettingsOverlaySavesVolumeAndDisplayMode()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Game/MainMenu.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Component menu = GameObject.Find("Main Menu").GetComponent("MainMenu");
            foreach (string button in new[] { "PlayButton", "ArmoryButton", "ControlsButton", "QuitButton", "SettingsButton" })
                Assert.IsNotNull(Get(menu, button), button);
            Assert.IsTrue(IsFullscreen(), "fullscreen by default");

            Assert.IsFalse((bool)Get(menu, "SettingsVisible"));
            Call(menu, "ToggleSettings");
            Assert.IsTrue((bool)Get(menu, "SettingsVisible"));
            var slider = (Slider)Get(menu, "SettingsVolumeSlider");
            Assert.AreEqual(1f, slider.value, 0.001f);
            Assert.AreEqual("100%", Get(menu, "SettingsVolumeText"));
            Assert.AreEqual("FULLSCREEN", Get(menu, "SettingsDisplayLabel"));

            slider.value = 0.4f;   // fires onValueChanged like a drag
            Assert.AreEqual(0.4f, PlayerPrefs.GetFloat(VolumeKey), 0.001f, "saved");
            Assert.AreEqual(0.4f, AudioListener.volume, 0.001f, "applied");
            Assert.AreEqual("40%", Get(menu, "SettingsVolumeText"));

            Call(menu, "ToggleSettingsFullscreen");
            Assert.AreEqual("WINDOWED", Get(menu, "SettingsDisplayLabel"));
            Assert.IsFalse(IsFullscreen());
            Assert.AreEqual(0, PlayerPrefs.GetInt(FullscreenKey), "saved");

            Call(menu, "ToggleSettings");
            Assert.IsFalse((bool)Get(menu, "SettingsVisible"));
            Call(menu, "ToggleSettings");   // reopening shows the saved values
            Assert.AreEqual(0.4f, ((Slider)Get(menu, "SettingsVolumeSlider")).value, 0.001f);
            Assert.AreEqual("WINDOWED", Get(menu, "SettingsDisplayLabel"));
        }

        [UnityTest]
        public IEnumerator PauseMenu_DisplayToggleSitsBesideVolumeAndFlipsMode()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Game/FirstArena.unity", new LoadSceneParameters(LoadSceneMode.Single));
            ReplicaRebirth.Skip();
            yield return null;
            yield return null;
            Component hud = GameObject.Find("Arena Flow").GetComponent("ArenaHud");
            PlayerPrefs.SetInt(FullscreenKey, 0);   // changed elsewhere (main menu) while the sector runs
            Assert.IsTrue((bool)hud.GetType().GetMethod("OpenPauseMenu").Invoke(hud, null));
            Assert.IsTrue((bool)Get(hud, "PauseMenuVisible"));
            Assert.AreEqual("DISPLAY: WINDOWED", Get(hud, "PauseDisplayButtonLabel"), "relabels when the menu opens");
            Assert.AreEqual(1f, (float)Get(hud, "MasterVolumeSlider"), 0.001f, "volume slider intact");

            Call(hud, "TogglePauseFullscreen");
            Assert.AreEqual("DISPLAY: FULLSCREEN", Get(hud, "PauseDisplayButtonLabel"));
            Assert.IsTrue(IsFullscreen());
            Call(hud, "TogglePauseFullscreen");
            Assert.AreEqual("DISPLAY: WINDOWED", Get(hud, "PauseDisplayButtonLabel"));
            Assert.IsFalse(IsFullscreen());

            // The button shares the volume row and overlaps none of it.
            RectTransform button = null, slider = null, value = null;
            foreach (RectTransform r in ((Component)hud).GetComponentsInChildren<RectTransform>(true))
            {
                if (r.name == "Pause Display Button") button = r;
                else if (r.name == "Master Volume Slider" && r.parent.name == "Card") slider = r;
                else if (r.name == "Volume Value" && r.parent.name == "Card") value = r;
            }
            Assert.IsNotNull(button);
            Assert.IsNotNull(slider);
            Assert.IsNotNull(value);
            Assert.AreSame(slider.parent, button.parent);
            Rect b = World(button), s = World(slider), v = World(value);
            Assert.IsFalse(b.Overlaps(s), "button clear of the slider");
            Assert.IsFalse(b.Overlaps(v), "button clear of the readout");
            Assert.Less(Mathf.Abs(b.center.y - s.center.y), b.height, "same row as the slider");
            Assert.IsNotNull(button.GetComponent<Button>());

            hud.GetType().GetMethod("ResumeFromPauseMenu").Invoke(hud, null);
            Assert.IsFalse((bool)Get(hud, "PauseMenuVisible"));
        }

        static Rect World(RectTransform rect)
        {
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        }
    }
}
