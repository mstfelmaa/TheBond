using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Saved player settings shared by the main menu and the Esc pause menu: master volume (the same
    /// "TheBond.MasterVolume" key <see cref="ArenaHud.MasterVolume"/> uses) and fullscreen / windowed display.
    /// </summary>
    public static class GameDisplaySettings
    {
        public const string FullscreenKey = "TheBond.Fullscreen";

        /// <summary>Saved master volume (0-1); setting it saves and applies it to AudioListener.volume.</summary>
        public static float MasterVolume
        {
            get => ArenaHud.MasterVolume;
            set => ArenaHud.MasterVolume = value;
        }

        /// <summary>Saved display mode (default fullscreen); setting it saves and applies it to the window.</summary>
        public static bool IsFullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                PlayerPrefs.Save();
                ApplyDisplay(value);
            }
        }

        /// <summary>"FULLSCREEN" or "WINDOWED" for the saved mode.</summary>
        public static string DisplayModeName => IsFullscreen ? "FULLSCREEN" : "WINDOWED";

        /// <summary>Applies the saved volume and display mode (menu and sector start).</summary>
        public static void ApplySaved()
        {
            AudioListener.volume = MasterVolume;
            ApplyDisplay(IsFullscreen);
        }

        /// <summary>Flips fullscreen / windowed, saves it and returns the new state.</summary>
        public static bool ToggleFullscreen()
        {
            IsFullscreen = !IsFullscreen;
            return IsFullscreen;
        }

        static void ApplyDisplay(bool fullscreen)
        {
            // Batch mode and the editor have no player window to resize; only builds change the display.
            if (Application.isBatchMode || Application.isEditor) return;
            Screen.fullScreenMode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Screen.fullScreen = fullscreen;
        }
    }
}
