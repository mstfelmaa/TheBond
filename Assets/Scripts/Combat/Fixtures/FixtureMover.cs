using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TheBond.Combat.Fixtures
{
    /// <summary>
    /// TEST FIXTURE ONLY (stands in for CORE's player in CombatTest).
    /// Moves on the XZ plane with WASD/arrow keys; when no key is held it can orbit
    /// the arena centre so following and pursuit can be observed hands-free.
    /// </summary>
    public class FixtureMover : MonoBehaviour
    {
        [SerializeField, Min(0f)] float moveSpeed = 5f;
        [SerializeField] bool orbitWhenIdle = true;
        [SerializeField] Vector3 orbitCenter = Vector3.zero;
        [SerializeField, Min(0f)] float orbitRadius = 5f;
        [SerializeField] float orbitDegreesPerSecond = 25f;
        [SerializeField, Min(0f)] float arenaHalfExtent = 9.5f;

        float _angle;

        void Start()
        {
            Vector3 offset = transform.position - orbitCenter;
            _angle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
        }

        void Update()
        {
            Vector2 input = ReadInput();
            Vector3 pos = transform.position;

            if (input.sqrMagnitude > 0.01f)
            {
                Vector3 move = new Vector3(input.x, 0f, input.y);
                pos += Vector3.ClampMagnitude(move, 1f) * (moveSpeed * Time.deltaTime);
                transform.rotation = Quaternion.LookRotation(move.normalized, Vector3.up);
                Vector3 offset = pos - orbitCenter;
                _angle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
            }
            else if (orbitWhenIdle)
            {
                _angle += orbitDegreesPerSecond * Time.deltaTime;
                float rad = _angle * Mathf.Deg2Rad;
                Vector3 goal = orbitCenter + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * orbitRadius;
                goal.y = pos.y;
                Vector3 step = Vector3.MoveTowards(pos, goal, moveSpeed * Time.deltaTime) - pos;
                if (step.sqrMagnitude > 0.000001f)
                    transform.rotation = Quaternion.LookRotation(step.normalized, Vector3.up);
                pos += step;
            }

            pos.x = Mathf.Clamp(pos.x, -arenaHalfExtent, arenaHalfExtent);
            pos.z = Mathf.Clamp(pos.z, -arenaHalfExtent, arenaHalfExtent);
            transform.position = pos;
        }

        static Vector2 ReadInput()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return Vector2.zero;
            float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
#else
            return Vector2.zero;
#endif
        }
    }
}
