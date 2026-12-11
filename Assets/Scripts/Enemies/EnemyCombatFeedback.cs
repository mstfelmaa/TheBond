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

        Health _health;
        float _lastHealth;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            _lastHealth = _health.CurrentHealth;
            _health.Died += OnDied;
        }

        void OnDestroy()
        {
            if (_health != null) _health.Died -= OnDied;
        }

        void LateUpdate()
        {
            float current = _health.CurrentHealth;
            if (current < _lastHealth && !_health.IsDead && combatAudio != null)
                combatAudio.Play(hitSound);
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
