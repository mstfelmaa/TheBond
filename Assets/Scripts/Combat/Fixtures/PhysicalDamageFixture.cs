using TheBond.Shared;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TheBond.Combat.Fixtures
{
    /// <summary>
    /// TEST FIXTURE ONLY: stands in for CORE's player shooting in CombatTest so physical enemies can be cleared.
    /// Deals Physical damage to the nearest living Physical Health in range (never itself).
    /// Fires automatically when autoFire is on, or with the F key.
    /// </summary>
    public class PhysicalDamageFixture : MonoBehaviour
    {
        [SerializeField] Health ownHealth;
        [SerializeField] bool autoFire = true;
        [SerializeField, Min(0f)] float range = 8f;
        [SerializeField, Min(0f)] float damage = 10f;
        [SerializeField, Min(0.05f)] float interval = 0.4f;

        readonly Collider[] _buffer = new Collider[32];
        float _nextShot;

        void Awake()
        {
            if (ownHealth == null) ownHealth = GetComponent<Health>();
        }

        bool IsValid(Health h) => h != ownHealth && !h.IsDead && h.Domain == DamageDomain.Physical;

        void Update()
        {
            bool manual = false;
#if ENABLE_INPUT_SYSTEM
            manual = Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
#endif
            if (!(autoFire || manual) || Time.time < _nextShot)
                return;

            Health target = CombatTargeting.FindNearest<Health>(transform.position, range, _buffer, IsValid);
            if (target == null)
                return;

            _nextShot = Time.time + interval;
            target.TryDamage(damage, DamageDomain.Physical);
        }
    }
}
