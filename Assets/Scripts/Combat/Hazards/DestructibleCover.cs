using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Destructible cover (50 HP Physical). Blocks movement and carves the NavMesh until destroyed; a taller
    /// child HitVolume on the Ignore Raycast layer (2) catches level shots and close melee like
    /// <see cref="ExplosiveNode"/> / <see cref="LootCache"/>, and the player's CharacterController ignores it.
    /// On death it shatters: debris pieces fly, sparks, SFX, colliders and the NavMeshObstacle switch off
    /// (the path opens), and <see cref="Destroyed"/> fires.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DestructibleCover : MonoBehaviour
    {
        public static event Action<DestructibleCover> Destroyed;

        [SerializeField] GameObject visualRoot;
        [SerializeField] Collider hitVolume;
        [SerializeField] ParticleSystem sparkBurst;
        [SerializeField] CombatSfx breakSound = CombatSfx.MetalShatter;
        [SerializeField, Min(0f)] float debrisSpeed = 5f;
        [SerializeField, Min(0f)] float removeDelay = 1.4f;

        Health _health;
        public bool IsDestroyed { get; private set; }
        public Collider HitVolume => hitVolume;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (visualRoot == null) { Transform v = transform.Find("Visual"); if (v != null) visualRoot = v.gameObject; }
            if (hitVolume == null) { Transform hv = transform.Find("HitVolume"); if (hv != null) hitVolume = hv.GetComponent<Collider>(); }
        }

        void Start()
        {
            if (hitVolume == null) return;
            foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                Physics.IgnoreCollision(hitVolume, cc, true);
        }

        void OnEnable() { if (_health != null) _health.Died += OnDied; }
        void OnDisable() { if (_health != null) _health.Died -= OnDied; }
        void OnDied(Health _) => Shatter();

        void Update() { if (!IsDestroyed && _health.IsDead) Shatter(); }

        public void Shatter()
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            Vector3 at = transform.position;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            var obstacle = GetComponent<UnityEngine.AI.NavMeshObstacle>();
            if (obstacle != null) obstacle.enabled = false;
            if (sparkBurst != null)
            {
                ParticleSystem b = Instantiate(sparkBurst, at + Vector3.up * 0.8f, Quaternion.identity);
                var main = b.main; main.stopAction = ParticleSystemStopAction.Destroy;
                b.Play(true);
            }
            CombatAudio.PlayDetached(breakSound, at, 0.8f);
            if (visualRoot != null)
            {
                // Throw the visual pieces outward as debris.
                foreach (Transform piece in visualRoot.transform)
                {
                    var rb = piece.gameObject.AddComponent<Rigidbody>();
                    rb.mass = 0.5f;
                    Vector3 outward = piece.position - at; outward.y = 0f;
                    if (outward.sqrMagnitude < 0.01f) outward = UnityEngine.Random.insideUnitSphere;
                    rb.linearVelocity = outward.normalized * debrisSpeed * UnityEngine.Random.Range(0.6f, 1f) + Vector3.up * UnityEngine.Random.Range(2f, 4f);
                    rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
                    piece.localScale *= 0.8f;
                }
            }
            Destroyed?.Invoke(this);
            Destroy(gameObject, removeDelay);
        }
    }
}
