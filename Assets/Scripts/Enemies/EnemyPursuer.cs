using TheBond.Combat;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Moves an enemy straight towards a configurable target Transform on the XZ plane and
    /// stops at <see cref="StoppingDistance"/>. Physical enemies target the player,
    /// digital enemies target the partner. Disable the component to stop it acting.
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyPursuer : MonoBehaviour
    {
        [Tooltip("What this enemy chases. Physical enemy: player. Digital enemy: partner.")]
        [SerializeField] Transform target;

        [SerializeField, Min(0f)] float moveSpeed = 3.5f;

        [Tooltip("Flat distance to the target at which the enemy stops and is considered in range.")]
        [SerializeField, Min(0f)] float stoppingDistance = 1.3f;

        [SerializeField, Min(0f)] float turnSpeed = 540f;

        public Transform Target => target;
        public float StoppingDistance => stoppingDistance;

        /// <summary>True while a target exists and is within stopping distance.</summary>
        public bool IsInRange =>
            target != null && FlatMotion.FlatDistance(transform.position, target.position) <= stoppingDistance + 0.05f;

        public void SetTarget(Transform newTarget) => target = newTarget;

        void Update()
        {
            if (target == null || !target.gameObject.activeInHierarchy)
                return;

            float dt = Time.deltaTime;
            Vector3 toTarget = target.position - transform.position;
            FlatMotion.StepTowards(transform, target.position, moveSpeed, stoppingDistance, dt);
            FlatMotion.FaceDirection(transform, toTarget, turnSpeed, dt);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.1f);
            Gizmos.DrawWireSphere(transform.position, stoppingDistance);
        }
    }
}
