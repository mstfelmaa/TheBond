using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheBond.Managers
{
    /// <summary>
    /// Arena win/lose state. The arena is clear when every listed enemy is dead or removed;
    /// the game is over when the player dies. Presentation lives in ArenaHud and ArenaAudio.
    /// </summary>
    public class ArenaFlow : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] Health[] enemies;
        [Header("Sector")]
        [SerializeField] string sectorTitle = "";
        [Tooltip("Scene loaded by LoadNextSector (Build Settings name). The final sector points back to the first.")]
        [SerializeField] string nextScene = "";
        [Tooltip("Final sector: clearing it completes the mission.")]
        [SerializeField] bool finalSector;
        bool gameOver;
        bool clear;

        public bool IsGameOver => gameOver;
        public bool IsClear => clear;
        public Health Player => player;
        public string SectorTitle => sectorTitle;
        public string NextScene => nextScene;
        public bool IsFinalSector => finalSector;

        /// <summary>Raised once when every enemy is down.</summary>
        public event Action Cleared;
        /// <summary>Raised once when the player dies.</summary>
        public event Action GameOver;

        public void Configure(Health playerHealth, Health[] enemyHealth)
        {
            player = playerHealth;
            enemies = enemyHealth;
        }

        public void ConfigureSector(string title, string next, bool isFinal)
        {
            sectorTitle = title;
            nextScene = next;
            finalSector = isFinal;
        }

        /// <summary>Living enemies of the given domain (destroyed enemies count as dead).</summary>
        public int RemainingEnemies(DamageDomain domain)
        {
            if (enemies == null) return 0;
            int count = 0;
            foreach (Health enemy in enemies)
                if (enemy != null && !enemy.IsDead && enemy.Domain == domain) count++;
            return count;
        }

        void Update()
        {
            if (gameOver || clear) return;
            if (player == null || player.IsDead)
            {
                gameOver = true;
                GameOver?.Invoke();
                return;
            }
            if (enemies == null || enemies.Length == 0) return;
            foreach (Health enemy in enemies)
                if (enemy != null && !enemy.IsDead) return;
            clear = true;
            Cleared?.Invoke();
        }

        /// <summary>Loads the next sector (or the first sector again after the final one).</summary>
        public void LoadNextSector()
        {
            if (string.IsNullOrEmpty(nextScene)) return;
            SceneManager.LoadScene(nextScene);
        }

        /// <summary>Reloads the active scene.</summary>
        public void Restart()
        {
            Scene active = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // Scenes outside Build Settings (FirstArena for now) can only be reloaded by path in the editor.
            if (active.buildIndex < 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(active.path, new LoadSceneParameters(LoadSceneMode.Single));
                return;
            }
#endif
            SceneManager.LoadScene(active.buildIndex);
        }
    }
}
