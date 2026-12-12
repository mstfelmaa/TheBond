using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Hit and death feedback for an enemy: a hit sound when Health accepts damage, and on death a
    /// detached death sound plus a self-cleaning particle burst. Health has no damage event, so a drop in
    /// CurrentHealth is detected each frame; Died is subscribed for the object's lifetime because
    /// EnemyDeathHandler disables behaviours on death.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class EnemyCombatFeedback : MonoBehaviour
    {
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] CombatSfx hitSound = CombatSfx.MetalHit;
        [SerializeField] CombatSfx deathSound = CombatSfx.MetalShatter;
        [Tooltip("Particle burst prefab spawned at death. It must clean itself up (Stop Action: Destroy).")]
        [SerializeField] ParticleSystem deathBurst;
        [SerializeField] Vector3 burstOffset = new Vector3(0f, 1f, 0f);

        [Header("On hit")]
        [Tooltip("Small particle burst spawned on each accepted, non-lethal hit. Must clean itself up.")]
        [SerializeField] ParticleSystem hitBurst;
        [Tooltip("Visual child that recoils on hit (the Model's ProceduralModelMotion).")]
        [SerializeField] ProceduralModelMotion recoilTarget;
        [SerializeField, Min(0f)] float recoilDistance = 0.18f;
        [SerializeField, Min(0.01f)] float recoilDuration = 0.12f;

        Health _health;
        float _lastHealth;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            _lastHealth = _health.CurrentHealth;
            _health.Died += OnDied;
            _pursuer = GetComponent<EnemyPursuer>();
            if (recoilTarget == null) recoilTarget = GetComponentInChildren<ProceduralModelMotion>();
        }

        EnemyPursuer _pursuer;

        /// <summary>Number of hit reactions played (for tests and debugging).</summary>
        public int HitReactions { get; private set; }

        /// <summary>Away from whoever this enemy is fighting: shots come from the player, zaps from the partner.</summary>
        Vector3 RecoilDirection()
        {
            Transform target = _pursuer != null ? _pursuer.Target : null;
            Vector3 away = target != null ? transform.position - target.position : -transform.forward;
            away.y = 0f;
            return away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
        }

        void PlayHitReaction()
        {
            HitReactions++;
            if (combatAudio != null) combatAudio.Play(hitSound);
            Vector3 away = RecoilDirection();
            if (recoilTarget != null) recoilTarget.Punch(away, recoilDistance, recoilDuration);
            if (hitBurst != null)
            {
                // Spray back towards the attacker, from the side that was hit.
                Vector3 position = transform.position + burstOffset - away * 0.35f;
                ParticleSystem burst = Instantiate(hitBurst, position, Quaternion.LookRotation(-away, Vector3.up));
                var main = burst.main;
                main.stopAction = ParticleSystemStopAction.Destroy;
                burst.Play(true);
            }
        }

        void OnDestroy()
        {
            if (_health != null) _health.Died -= OnDied;
        }

        void LateUpdate()
        {
            float current = _health.CurrentHealth;
            if (current < _lastHealth && !_health.IsDead)
                PlayHitReaction();
            _lastHealth = current;
        }

        void OnDied(Health _)
        {
            _lastHealth = 0f;
            Vector3 position = transform.position + burstOffset;
            CombatAudio.PlayDetached(deathSound, position);
            if (deathBurst != null)
            {
                ParticleSystem burst = Instantiate(deathBurst, position, Quaternion.identity);
                var main = burst.main;
                main.stopAction = ParticleSystemStopAction.Destroy;
                burst.Play(true);
            }
        }
    }
}
