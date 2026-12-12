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
        [Tooltip("Pieces thrown outward on break (ENV_DestructibleBarricade Chunk_L/M/R). Empty = every child of visualRoot.")]
        [SerializeField] Transform[] chunks;
        [Tooltip("Hidden the moment the cover breaks (e.g. the glowing WeakPoints).")]
        [SerializeField] GameObject[] hideOnBreak;
        [SerializeField, Min(0f)] float debrisGravity = 14f;
        [SerializeField] Collider hitVolume;
        [SerializeField] ParticleSystem sparkBurst;
        [SerializeField] CombatSfx breakSound = CombatSfx.MetalShatter;
        [SerializeField, Min(0f)] float debrisSpeed = 5f;
        [SerializeField, Min(0f)] float removeDelay = 1.4f;

        Health _health;
        Vector3[] _vel, _spin, _scale0;
        float _breakTime;
        public bool IsDestroyed { get; private set; }
        public int ChunksScattered { get; private set; }
        public Transform[] Chunks => chunks;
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

        void Update()
        {
            if (!IsDestroyed) { if (_health.IsDead) Shatter(); return; }
            if (_vel == null) return;
            // Debris: ballistic flight, spin and shrink; hidden before the object is removed.
            float dt = Time.deltaTime;
            float k = 1f - Mathf.Clamp01((Time.time - _breakTime) / Mathf.Max(0.05f, removeDelay * 0.9f));
            for (int i = 0; i < chunks.Length; i++)
            {
                Transform c = chunks[i];
                if (c == null || !c.gameObject.activeSelf) continue;
                _vel[i].y -= debrisGravity * dt;
                c.position += _vel[i] * dt;
                if (c.position.y < transform.position.y - 0.4f) { c.position = new Vector3(c.position.x, transform.position.y - 0.4f, c.position.z); _vel[i] *= 0.4f; }
                c.Rotate(_spin[i] * dt, Space.World);
                c.localScale = _scale0[i] * Mathf.Max(0.001f, k);
                if (k <= 0.001f) c.gameObject.SetActive(false);
            }
        }

        void ScatterChunks(Vector3 at)
        {
            if (hideOnBreak != null) foreach (var g in hideOnBreak) if (g != null) g.SetActive(false);
            if ((chunks == null || chunks.Length == 0) && visualRoot != null)
            {
                var list = new System.Collections.Generic.List<Transform>();
                foreach (Transform t in visualRoot.transform) list.Add(t);
                chunks = list.ToArray();
            }
            if (chunks == null) return;
            _vel = new Vector3[chunks.Length];
            _spin = new Vector3[chunks.Length];
            _scale0 = new Vector3[chunks.Length];
            _breakTime = Time.time;
            for (int i = 0; i < chunks.Length; i++)
            {
                Transform c = chunks[i];
                if (c == null) continue;
                Vector3 outward = c.position - at; outward.y = 0f;
                if (outward.sqrMagnitude < 0.01f) outward = transform.forward * (i % 2 == 0 ? 1f : -1f);
                _vel[i] = outward.normalized * debrisSpeed * UnityEngine.Random.Range(0.6f, 1f) + Vector3.up * UnityEngine.Random.Range(2.5f, 4.5f);
                _spin[i] = UnityEngine.Random.insideUnitSphere * 220f;
                _scale0[i] = c.localScale;
                ChunksScattered++;
            }
        }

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
            ScatterChunks(at);
            Destroyed?.Invoke(this);
            Destroy(gameObject, removeDelay);
        }
    }
}
