using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheBond.Tests.Core
{
    /// <summary>
    /// Gives each Core Play Mode test a fresh, empty active scene, so objects left loaded by earlier
    /// fixtures (e.g. FirstArena from Integration/Combat tests) cannot collide with, damage or be hit by
    /// the objects a Core test creates. Mirrors LoadSceneMode.Single without needing a scene asset.
    /// </summary>
    internal static class CoreTestScene
    {
        private static int counter;

        public static IEnumerator LoadIsolated()
        {
            // A saved loadout (e.g. Shotgun equipped while playing) must not leak into tests that expect the Handgun.
            TheBond.Shared.RunEconomy.ResetMetaForTests();
            // Core tests assert the weapons' full (serialized) damage, which is weapon Lv 5.
            SetAllWeaponLevels(TheBond.Shared.RunEconomy.MaxWeaponLevel);
            Scene isolated = SceneManager.CreateScene("CoreTest_Isolated_" + (++counter));
            SceneManager.SetActiveScene(isolated);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene s = SceneManager.GetSceneAt(i);
                // Keep the test runner's own InitTestScene: it hosts the runner when a Core fixture runs first.
                if (s != isolated && s.isLoaded && !s.name.StartsWith("InitTestScene"))
                {
                    AsyncOperation op = SceneManager.UnloadSceneAsync(s);
                    if (op != null) yield return op;
                }
            }
            yield return null;
            Physics.SyncTransforms();
        }

        /// <summary>Sets every weapon to this level (1..5) via RunEconomy.SetWeaponLevelForTests.</summary>
        public static void SetAllWeaponLevels(int level)
        {
            foreach (TheBond.Shared.WeaponId w in System.Enum.GetValues(typeof(TheBond.Shared.WeaponId)))
                TheBond.Shared.RunEconomy.SetWeaponLevelForTests(w, level);
        }

        /// <summary>Call after creating or moving test colliders so queries see them before the next physics step.</summary>
        public static void SyncPhysics() => Physics.SyncTransforms();
    }
}
