using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheBond.Managers
{
    public class ArenaFlow : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] Health[] enemies;
        bool gameOver;
        bool clear;

        public bool IsGameOver => gameOver;
        public bool IsClear => clear;

        public void Configure(Health playerHealth, Health[] enemyHealth)
        {
            player = playerHealth;
            enemies = enemyHealth;
        }

        void Update()
        {
            if (gameOver || clear) return;
            if (player == null || player.IsDead)
            {
                gameOver = true;
                return;
            }
            if (enemies == null || enemies.Length == 0) return;
            foreach (Health enemy in enemies)
                if (enemy != null && !enemy.IsDead) return;
            clear = true;
        }

        void OnGUI()
        {
            if (player != null)
                GUI.Label(new Rect(16, 16, 260, 28), $"Health: {Mathf.CeilToInt(player.CurrentHealth)} / {Mathf.CeilToInt(player.MaxHealth)}");
            if (!gameOver && !clear) return;
            string message = gameOver ? "Game Over" : "Clear";
            var box = new Rect(Screen.width / 2f - 120, Screen.height / 2f - 48, 240, 96);
            GUI.Box(box, message);
            if (GUI.Button(new Rect(box.x + 70, box.y + 48, 100, 32), "Restart"))
                Restart();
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
