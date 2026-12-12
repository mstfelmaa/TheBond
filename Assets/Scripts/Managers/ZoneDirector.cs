using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Managers
{
    /// <summary>
    /// Three-zone corridor progression. Each of the first two zones ends at an ENV_LaserGate_12x4: once every
    /// enemy of the zone is dead its BarrierBeams switch off, the blocking collider / NavMesh obstacle is
    /// removed and the zone's buff terminal lights up. A zone with a Sync Breach (HackZone) opens its gate when the
    /// breach completes instead. Zone 3 holds the sector boss.
    /// </summary>
    public class ZoneDirector : MonoBehaviour
    {
        [Serializable]
        public class Zone
        {
            public string name = "Zone";
            [Tooltip("X of the laser gate that closes the zone (unused for the last zone).")]
            public float gateX;
            public Health[] enemies = Array.Empty<Health>();
            public GameObject beams;
            public Collider barrier;
            public NavMeshObstacle obstacle;
            public Light gateLight;
            public BuffTerminal terminal;
            [Tooltip("Optional Sync Breach: when set, the gate opens when the breach completes instead of on clear.")]
            public HackZone breach;
            [NonSerialized] public bool open;
            public bool HasGate => beams != null || barrier != null;
        }

        static readonly Color GateClosed = new Color(1f, 0.18f, 0.12f);
        static readonly Color GateOpen = new Color(0.3f, 1f, 0.7f);

        [SerializeField] Transform player;
        [SerializeField] List<Zone> zones = new List<Zone>();
        [SerializeField] EnemyBossRef boss = new EnemyBossRef();

        [Serializable]
        public class EnemyBossRef
        {
            public Health health;
            public Behaviour marker;   // the EnemyBoss component (display name source)
            public Behaviour pursuer;  // awake state
            public string displayName = "";
        }

        public IReadOnlyList<Zone> Zones => zones;
        public int ZoneCount => zones.Count;
        public Health BossHealth => boss.health;
        public string BossDisplayName => boss.displayName;
        /// <summary>True while the boss is alive and has woken (its pursuer is running).</summary>
        public bool BossActive => boss.health != null && !boss.health.IsDead && boss.pursuer != null && boss.pursuer.enabled;

        /// <summary>1-based zone the player stands in (gates passed + 1).</summary>
        public int CurrentZone
        {
            get
            {
                int zone = 1;
                if (player == null) return zone;
                for (int i = 0; i < zones.Count - 1; i++)
                    if (zones[i].HasGate && player.position.x > zones[i].gateX) zone = i + 2;
                return Mathf.Min(zone, Mathf.Max(1, zones.Count));
            }
        }

        /// <summary>Raised with the 0-based zone index when its gate opens.</summary>
        public event Action<int> GateOpened;

        public void Configure(Transform playerTransform, List<Zone> zoneList, Health bossHealth, Behaviour bossMarker, Behaviour bossPursuer, string bossName)
        {
            player = playerTransform;
            zones = zoneList;
            boss = new EnemyBossRef { health = bossHealth, marker = bossMarker, pursuer = bossPursuer, displayName = bossName };
        }

        void Start()
        {
            foreach (Zone zone in zones) SetGate(zone, false);
        }

        void Update()
        {
            for (int i = 0; i < zones.Count; i++)
            {
                Zone zone = zones[i];
                if (zone.open || !zone.HasGate) continue;
                bool ready = zone.breach != null ? zone.breach.IsComplete : Cleared(zone);
                if (!ready) continue;
                OpenGate(i);
            }
        }

        public bool IsGateOpen(int index) => index >= 0 && index < zones.Count && zones[index].open;

        static bool Cleared(Zone zone)
        {
            foreach (Health enemy in zone.enemies)
                if (enemy != null && !enemy.IsDead) return false;
            return true;
        }

        /// <summary>Opens a zone's gate and activates its terminal (also used by tests).</summary>
        public void OpenGate(int index)
        {
            Zone zone = zones[index];
            if (zone.open) return;
            SetGate(zone, true);
            if (zone.terminal != null) zone.terminal.Activate();
            GateOpened?.Invoke(index);
        }

        static void SetGate(Zone zone, bool open)
        {
            zone.open = open;
            if (zone.beams != null) zone.beams.SetActive(!open);
            if (zone.barrier != null) zone.barrier.enabled = !open;
            if (zone.obstacle != null) zone.obstacle.enabled = !open;
            if (zone.gateLight != null) zone.gateLight.color = open ? GateOpen : GateClosed;
        }
    }
}
