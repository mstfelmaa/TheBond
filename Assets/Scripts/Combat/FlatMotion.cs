using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Small helpers for movement on the XZ arena plane. Height (Y) is never changed.
    /// </summary>
    public static class FlatMotion
    {
        public static Vector3 Flatten(Vector3 v) => new Vector3(v.x, 0f, v.z);

        public static float FlatDistance(Vector3 a, Vector3 b) => Flatten(b - a).magnitude;

        public static float FlatSqrDistance(Vector3 a, Vector3 b) => Flatten(b - a).sqrMagnitude;

        /// <summary>Moves <paramref name="self"/> towards <paramref name="destination"/> on XZ, stopping at <paramref name="stopDistance"/>.</summary>
        /// <returns>True if the mover is within stopDistance after the step.</returns>
        public static bool StepTowards(Transform self, Vector3 destination, float speed, float stopDistance, float deltaTime)
        {
            Vector3 position = self.position;
            Vector3 delta = Flatten(destination - position);
            float distance = delta.magnitude;
            if (distance <= stopDistance)
                return true;

            float step = Mathf.Min(speed * deltaTime, distance - stopDistance);
            self.position = position + delta / distance * step;
            return distance - step <= stopDistance + 0.001f;
        }

        /// <summary>Rotates <paramref name="self"/> around Y to face <paramref name="direction"/> (XZ only).</summary>
        public static void FaceDirection(Transform self, Vector3 direction, float degreesPerSecond, float deltaTime)
        {
            direction = Flatten(direction);
            if (direction.sqrMagnitude < 0.0001f)
                return;

            Quaternion goal = Quaternion.LookRotation(direction, Vector3.up);
            self.rotation = Quaternion.RotateTowards(self.rotation, goal, degreesPerSecond * deltaTime);
        }
    }
}
