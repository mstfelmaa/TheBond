using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Side-room loot cache: a glowing cyber-vault crate with a small Physical Health. When it breaks
    /// it plays a spark burst and a break-open sound, then sprays RAM chips, a guaranteed CPU core and a
    /// med-cell (<see cref="LootKind.Health"/>, +25 HP).
    ///
    /// Same reach setup as <see cref="ExplosiveNode"/>: the root box collider matches the crate and
    /// blocks movement, and a taller child <c>HitVolume</c> on the built-in Ignore Raycast layer (2)
    /// catches level player shots at hand height (1.3 to 1.6 m) and close melee overlaps. Enemy and
    /// partner casts (DefaultRaycastLayers) skip it, and collisions with CharacterControllers (the
    /// player) are ignored, so it adds no extra blocking.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class LootCache : MonoBehaviour
    {
        /// <summary>Raised when a cache breaks open: world position.</summary>
        public static event Action<Vector3> Opened;

        [Header("Loot")]
        [SerializeField] LootPickup ramPickup;
        [SerializeField, Min(0)] int ramAmount = 40;
        [Tooltip("RAM chips sprayed (3 to 4).")]
        [SerializeField, Range(1, 8)] int ramChips = 4;
        [SerializeField] LootPickup cpuPickup;
        [SerializeField, Min(0)] int cpuCount = 1;
        [Tooltip("Med-cell pickup (LootKind.Health).")]
        [SerializeField] LootPickup healthPickup;
        [SerializeField, Min(0)] int healthCount = 1;
        [Tooltip("HP each med-cell restores.")]
        [SerializeField, Min(1)] int healthAmount = 25;
        [SerializeField, Min(0f)] float sprayRadius = 1.6f;

        [Header("Feedback")]
        [SerializeField] ParticleSystem sparkBurst;
        [SerializeField] Vector3 burstOffset = new Vector3(0f, 0.6f, 0f);
        [SerializeField] CombatSfx breakSound = CombatSfx.CacheBreak;
        [SerializeField, Range(0f, 1f)] float breakVolume = 0.8f;
        [SerializeField] GameObject visualRoot;
        [SerializeField, Min(0f)] float removeDelay = 0.3f;

        [Header("Reach")]
        [SerializeField] Collider hitVolume;

        Health _health;
        bool _opened;

        public bool IsOpened => _opened;
        public Collider HitVolume => hitVolume;
        public int RamAmount => ramAmount;
        public int CpuCount => cpuCount;
        public int HealthCount => healthCount;
        public int HealthAmount => healthAmount;
        public LootPickup HealthPickupPrefab => healthPickup;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (visualRoot == null) { Transform v = transform.Find("Visual"); if (v != null) visualRoot = v.gameObject; }
            if (hitVolume == null) { Transform hv = transform.Find("HitVolume"); if (hv != null) hitVolume = hv.GetComponent<Collider>(); }
        }

        void Start() => IgnoreMovers();

        /// <summary>Lets every CharacterController (the player) walk through the hit volume.</summary>
        public void IgnoreMovers()
        {
            if (hitVolume == null) return;
            foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                Physics.IgnoreCollision(hitVolume, cc, true);
        }

        void OnEnable() { if (_health != null) _health.Died += OnDied; }
        void OnDisable() { if (_health != null) _health.Died -= OnDied; }

        void OnDied(Health _) => Open();

        void Update()
        {
            // Safety net, as ExplosiveNode: a Health that died while we were disabled still opens.
            if (!_opened && _health != null && _health.IsDead) Open();
        }

        public void Open()
        {
            if (_opened) return;
            _opened = true;
            Vector3 at = transform.position;

            if (sparkBurst != null)
            {
                ParticleSystem b = Instantiate(sparkBurst, at + burstOffset, Quaternion.identity);
                var main = b.main; main.stopAction = ParticleSystemStopAction.Destroy;
                b.Play(true);
            }
            CombatAudio.PlayDetached(breakSound, at, breakVolume);

            LootPickup.SpawnBurst(ramPickup, at, ramAmount, ramChips, sprayRadius);
            for (int i = 0; i < cpuCount && cpuPickup != null; i++)
            {
                float angle = (i * 137f + UnityEngine.Random.Range(0f, 360f)) * Mathf.Deg2Rad;
                LootPickup.Spawn(cpuPickup, at, at + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * sprayRadius * 0.5f, 1);
            }
            for (int i = 0; i < healthCount && healthPickup != null; i++)
            {
                float angle = (i * 151f + UnityEngine.Random.Range(0f, 360f)) * Mathf.Deg2Rad;
                LootPickup.Spawn(healthPickup, at, at + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * sprayRadius * 0.7f, healthAmount);
            }

            if (visualRoot != null) visualRoot.SetActive(false);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Opened?.Invoke(at);
            Destroy(gameObject, removeDelay);
        }
    }
}
