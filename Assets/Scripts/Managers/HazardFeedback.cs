using TheBond.Combat;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>Wires COMBAT's ExplosiveNode.Detonated to a global camera shake.</summary>
    public class HazardFeedback : MonoBehaviour
    {
        public const float ShakeAmplitude = 0.32f, ShakeDuration = 0.28f;

        /// <summary>Detonations seen by this sector (for tests and tuning).</summary>
        public int Detonations { get; private set; }
        /// <summary>Shakes that reached a camera rig.</summary>
        public int Shakes { get; private set; }

        void OnEnable() => ExplosiveNode.Detonated += OnDetonated;
        void OnDisable() => ExplosiveNode.Detonated -= OnDetonated;

        void OnDetonated(Vector3 position, float radius)
        {
            Detonations++;
            if (PlayerCameraShake.TriggerGlobalShake(ShakeAmplitude, ShakeDuration)) Shakes++;
        }
    }
}
