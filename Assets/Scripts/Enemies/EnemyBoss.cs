using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>Marks an enemy as a sector boss for the HUD (boss bar, name). No behaviour of its own.</summary>
    public class EnemyBoss : MonoBehaviour
    {
        [Tooltip("Placeholder label shown on the HUD until the director names the boss.")]
        [SerializeField] string bossDisplayName = "SECTOR BOSS";

        public bool IsBoss => true;
        public string BossDisplayName => bossDisplayName;
    }
}
