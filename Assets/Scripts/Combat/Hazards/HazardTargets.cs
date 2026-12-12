using TheBond.Player;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Finds who arena hazards hurt: the player (Health next to a PlayerMotor), found once and cached.
    /// Damage always goes through Health.TryDamage, so Dash i-frames (Health.IsInvulnerable) pass through.
    /// </summary>
    public static class HazardTargets
    {
        static Health s_player;
        static float s_nextSearch;

        /// <summary>The living player Health, or null.</summary>
        public static Health Player
        {
            get
            {
                if (s_player == null && Time.unscaledTime >= s_nextSearch)
                {
                    var motor = Object.FindAnyObjectByType<PlayerMotor>();
                    s_player = motor != null ? motor.GetComponent<Health>() : null;
                    if (s_player == null) s_nextSearch = Time.unscaledTime + 0.25f;
                }
                return s_player != null && s_player.isActiveAndEnabled && !s_player.IsDead ? s_player : null;
            }
        }

        public static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        public static float FlatDistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0f;
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }
    }
}
