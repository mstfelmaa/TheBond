using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>Ram and Cpu are run currency; Health is a med-cell that heals its collector by its amount.</summary>
    public enum LootKind { Ram, Cpu, Health }

    /// <summary>
    /// A loot chip dropped by enemies and caches. It pops out on a short arc, spins and bobs, is pulled
    /// smoothly toward the player once within <see cref="MagnetRadius"/>, and is collected within
    /// <see cref="CollectRadius"/>. Collection only raises <see cref="Collected"/>: the run economy
    /// (CORE / integration) subscribes to it, so COMBAT does not depend on any economy type.
    /// A <see cref="LootKind.Health"/> med-cell also heals the collector directly (Health.TryHeal(amount))
    /// before raising the event. No collider: it never blocks shots or movement.
    /// </summary>
    [DisallowMultipleComponent]
    public class LootPickup : MonoBehaviour
    {
        /// <summary>Raised once per pickup when collected: kind, amount and world position.</summary>
        public static event Action<LootKind, int, Vector3> Collected;

        [SerializeField] LootKind kind = LootKind.Ram;
        [SerializeField, Min(1)] int amount = 12;

        [Header("Magnet")]
        [Tooltip("Who collects it. Empty = the player (found once, by its PlayerMotor).")]
        [SerializeField] Transform collector;
        [SerializeField, Min(0f)] float magnetRadius = 3.8f;
        [SerializeField, Min(0f)] float collectRadius = 0.9f;
        [SerializeField, Min(0f)] float magnetStartSpeed = 3f;
        [SerializeField, Min(0f)] float magnetAcceleration = 26f;
        [SerializeField, Min(0f)] float magnetMaxSpeed = 16f;

        [Header("Spawn pop")]
        [SerializeField, Min(0.01f)] float popDuration = 0.45f;
        [SerializeField, Min(0f)] float popHeight = 1.1f;
        [SerializeField, Min(0f)] float restHeight = 0.45f;

        [Header("Idle")]
        [SerializeField] Transform visual;
        [SerializeField] float spinDegreesPerSecond = 220f;
        [SerializeField, Min(0f)] float bobAmplitude = 0.08f;
        [SerializeField, Min(0f)] float bobFrequency = 1.6f;

        [Header("Audio")]
        [SerializeField] CombatSfx collectSound = CombatSfx.LootChimeRam;
        [SerializeField, Range(0f, 1f)] float collectVolume = 0.55f;

        static Transform s_player;
        static float s_nextPlayerSearch;

        Vector3 _popFrom, _popTo;
        float _popStart = -1f;
        float _magnetSpeed;
        bool _magnetized;
        bool _collected;
        float _phase;

        public LootKind Kind => kind;
        public int Amount => amount;
        public bool IsCollected => _collected;
        public bool IsMagnetized => _magnetized;
        /// <summary>Health actually restored by the last collect of a Health med-cell (0 for RAM/CPU or a full-health collector).</summary>
        public float HealedAmount { get; private set; }
        public float MagnetRadius => magnetRadius;
        public float CollectRadius => collectRadius;

        public void SetAmount(int value) => amount = Mathf.Max(1, value);
        public void SetCollector(Transform target) => collector = target;

        /// <summary>Spawns a pickup at <paramref name="origin"/> that pops out to <paramref name="landing"/>.</summary>
        public static LootPickup Spawn(LootPickup prefab, Vector3 origin, Vector3 landing, int amount)
        {
            if (prefab == null) return null;
            LootPickup p = Instantiate(prefab, origin, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            p.SetAmount(amount);
            p.Pop(origin, landing);
            return p;
        }

        /// <summary>
        /// Sprays <paramref name="totalAmount"/> over <paramref name="chips"/> pickups in a ring around
        /// <paramref name="origin"/> (amounts split as evenly as possible; the sum is exact).
        /// </summary>
        public static int SpawnBurst(LootPickup prefab, Vector3 origin, int totalAmount, int chips, float radius)
        {
            if (prefab == null || totalAmount <= 0 || chips <= 0) return 0;
            chips = Mathf.Min(chips, totalAmount);
            float start = UnityEngine.Random.Range(0f, 360f);
            int left = totalAmount;
            for (int i = 0; i < chips; i++)
            {
                int share = left / (chips - i);
                left -= share;
                float angle = (start + i * 360f / chips + UnityEngine.Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
                float r = chips == 1 ? radius * 0.5f : radius * UnityEngine.Random.Range(0.7f, 1f);
                Vector3 landing = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
                Spawn(prefab, origin, landing, share);
            }
            return chips;
        }

        /// <summary>Starts the short spawn arc from <paramref name="from"/> to <paramref name="to"/> (ground points).</summary>
        public void Pop(Vector3 from, Vector3 to)
        {
            from.y = to.y = Mathf.Min(from.y, to.y);
            _popFrom = from;
            _popTo = to;
            _popStart = Time.time;
            transform.position = from + Vector3.up * restHeight;
        }

        void Awake()
        {
            if (visual == null) { Transform v = transform.Find("Visual"); if (v != null) visual = v; }
            _phase = (GetInstanceID() & 0xff) / 255f * Mathf.PI * 2f;
        }

        Transform Collector
        {
            get
            {
                if (collector != null) return collector;
                if (s_player == null && Time.unscaledTime >= s_nextPlayerSearch)
                {
                    var motor = FindAnyObjectByType<TheBond.Player.PlayerMotor>();
                    s_player = motor != null ? motor.transform : null;
                    if (s_player == null) s_nextPlayerSearch = Time.unscaledTime + 0.25f; // throttle failed searches
                }
                return s_player != null && s_player.gameObject.activeInHierarchy ? s_player : null;
            }
        }

        void Update()
        {
            if (_collected) return;
            float dt = Time.deltaTime;

            bool popping = _popStart >= 0f && Time.time - _popStart < popDuration;
            if (popping)
            {
                float t = (Time.time - _popStart) / popDuration;
                Vector3 p = Vector3.Lerp(_popFrom, _popTo, 1f - (1f - t) * (1f - t));
                p.y += restHeight + popHeight * 4f * t * (1f - t);
                transform.position = p;
            }

            Transform target = Collector;
            if (!popping && target != null)
            {
                Vector3 goal = target.position + Vector3.up * restHeight;
                float flat = FlatMotion.FlatDistance(transform.position, target.position);
                if (flat <= collectRadius) { Collect(); return; }
                if (_magnetized || flat <= magnetRadius)
                {
                    if (!_magnetized) { _magnetized = true; _magnetSpeed = magnetStartSpeed; }
                    _magnetSpeed = Mathf.Min(magnetMaxSpeed, _magnetSpeed + magnetAcceleration * dt);
                    transform.position = Vector3.MoveTowards(transform.position, goal, _magnetSpeed * dt);
                    if (FlatMotion.FlatDistance(transform.position, target.position) <= collectRadius) { Collect(); return; }
                }
            }

            if (visual != null)
            {
                _phase += dt * bobFrequency * Mathf.PI * 2f;
                visual.localRotation = Quaternion.Euler(0f, Time.time * spinDegreesPerSecond, 0f) * Quaternion.Euler(12f, 0f, 0f);
                visual.localPosition = Vector3.up * (popping || _magnetized ? 0f : bobAmplitude * Mathf.Sin(_phase));
            }
        }

        /// <summary>Collects the pickup now (raises <see cref="Collected"/> once, plays the chime, removes it).</summary>
        public void Collect()
        {
            if (_collected) return;
            _collected = true;
            Vector3 at = transform.position;
            if (kind == LootKind.Health) HealCollector();
            CombatAudio.PlayDetached(collectSound, at, collectVolume);
            Collected?.Invoke(kind, amount, at);
            Destroy(gameObject);
        }

        void HealCollector()
        {
            Transform target = Collector;
            Health h = target != null ? target.GetComponentInParent<Health>() : null;
            if (h == null) return;
            float before = h.CurrentHealth;
            if (h.TryHeal(amount)) HealedAmount = h.CurrentHealth - before;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = kind == LootKind.Ram ? new Color(1f, 0.75f, 0.2f) : kind == LootKind.Health ? new Color(0.2f, 1f, 0.5f) : Color.cyan;
            Gizmos.DrawWireSphere(transform.position, magnetRadius);
            Gizmos.DrawWireSphere(transform.position, collectRadius);
        }
    }
}
