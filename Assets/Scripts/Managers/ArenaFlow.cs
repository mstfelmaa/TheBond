using TheBond.Shared;
using UnityEngine;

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
            GUI.Box(new Rect(Screen.width / 2f - 120, Screen.height / 2f - 32, 240, 64), message);
        }
    }
}
