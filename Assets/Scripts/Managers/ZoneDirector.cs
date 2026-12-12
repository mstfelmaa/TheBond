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
    /// removed and the zone's buff terminal lights up. Zone 3 holds the sector boss.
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
            [Tooltip("Gold off-screen arrow to the gate, shown while it is open and still ahead of the player.")]
            public WaypointMarker waypoint;
            [NonSerialized] public bool open;
            public bool HasGate => beams != null || barrier != null;
        }

        static readonly Color GateClosed = new Color(1f, 0.18f, 0.12f);
        static readonly Color GateOpen = new Color(0.3f, 1f, 0.7f);

        [SerializeField] Transform player;
        [SerializeField] List<Zone> zones = new List<Zone>();
        [SerializeField] EnemyBossRef boss = new EnemyBossRef();
        [SerializeField] EnemyBossRef twin = new EnemyBossRef();
        [SerializeField] WaypointMarker bossWaypoint;
        [SerializeField] WaypointMarker twinWaypoint;
        [Tooltip("PR #74's boss stem; driven from the boss's wake, phase and death.")]
        [SerializeField] BossMusicController bossMusic;

        TheBond.Enemies.BossStagger[] staggers = Array.Empty<TheBond.Enemies.BossStagger>();

        public BossMusicController BossMusic => bossMusic;
        /// <summary>The state last sent to the boss music: a boss is awake and alive / one is in phase 2 or later.</summary>
        public bool MusicBossActive { get; private set; }
        public bool MusicPhaseTwo { get; private set; }
        public int StaggerCallouts { get; private set; }

        public void ConfigureMusic(BossMusicController music) => bossMusic = music;

        [Serializable]
        public class EnemyBossRef
        {
            public Health health;
            public Behaviour marker;   // the EnemyBoss component (display name source)
            public Behaviour pursuer;  // awake state
            public Behaviour brain;    // the multi-phase BossBehaviour (optional)
            public string displayName = "";
            [NonSerialized] public bool woken;

            public bool Valid => health != null;
            /// <summary>Alive and awake. Once woken in the climax zone, a boss stays active while it burrows, leaps or
            /// staggers (those pause its pursuer and brain for a moment).</summary>
            public bool Active(bool latch)
            {
                if (health == null || health.IsDead) return false;
                bool live = (pursuer != null && pursuer.enabled) || (brain != null && brain.enabled);
                if (live && latch) woken = true;
                return live || woken;
            }
        }

        public IReadOnlyList<Zone> Zones => zones;
        public int ZoneCount => zones.Count;
        public Health BossHealth => boss.health;
        public string BossDisplayName => boss.displayName;
        /// <summary>The second boss of a twin pair (Sector 03), or null.</summary>
        public Health TwinHealth => twin != null ? twin.health : null;
        /// <summary>True when this sector's boss is a pair sharing one name (TWIN VANGUARD).</summary>
        public bool IsTwinFight => twin != null && twin.Valid;
        /// <summary>True while a boss is alive and has woken (its pocket triggered).</summary>
        public bool BossActive
        {
            get
            {
                bool climax = CurrentZone >= ZoneCount;
                bool first = boss.Active(climax);
                bool second = IsTwinFight && twin.Active(climax);
                return first || second;
            }
        }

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

        public void Configure(Transform playerTransform, List<Zone> zoneList, Health bossHealth, Behaviour bossMarker, Behaviour bossPursuer, string bossName, Behaviour bossBrain = null)
        {
            player = playerTransform;
            zones = zoneList;
            boss = new EnemyBossRef { health = bossHealth, marker = bossMarker, pursuer = bossPursuer, brain = bossBrain, displayName = bossName };
            twin = new EnemyBossRef();
        }

        void Start()
        {
            foreach (Zone zone in zones) SetGate(zone, false);
            UpdateWaypoints();
        }

        void OnEnable()
        {
            var list = new List<TheBond.Enemies.BossStagger>();
            foreach (EnemyBossRef b in new[] { boss, twin })
                if (b != null && b.health != null && b.health.TryGetComponent(out TheBond.Enemies.BossStagger s)) list.Add(s);
            staggers = list.ToArray();
            foreach (var s in staggers) s.Staggered += OnBossStaggered;
        }

        void OnDisable()
        {
            foreach (var s in staggers) if (s != null) s.Staggered -= OnBossStaggered;
            if (bossMusic != null) bossMusic.SetBossState(false, false);
        }

        void OnBossStaggered(TheBond.Enemies.BossStagger s)
        {
            StaggerCallouts++;
            FloatingDamageNumbers.ShowCallout(s.transform.position + Vector3.up * 2.6f, "STAGGERED!", new Color32(255, 184, 48, 255));
        }

        /// <summary>Boss music follows the fight: on when a boss wakes, surge at phase 2, off when the last boss dies.</summary>
        void UpdateMusic()
        {
            bool alive = BossActive;
            bool phaseTwo = false;
            foreach (var s in staggers)
                if (s != null && s.CurrentPhase >= 2 && s.TryGetComponent(out Health h) && !h.IsDead) phaseTwo = true;
            phaseTwo &= alive;
            if (alive == MusicBossActive && phaseTwo == MusicPhaseTwo) return;
            MusicBossActive = alive;
            MusicPhaseTwo = phaseTwo;
            if (bossMusic != null) bossMusic.SetBossState(alive, phaseTwo);
        }

        /// <summary>Crimson off-screen arrows on the boss (and its twin).</summary>
        public void ConfigureWaypoints(WaypointMarker bossMarker, WaypointMarker twinMarker)
        {
            bossWaypoint = bossMarker;
            twinWaypoint = twinMarker;
        }

        public WaypointMarker BossWaypoint => bossWaypoint;
        public WaypointMarker TwinWaypoint => twinWaypoint;

        /// <summary>Gold arrows point at open gates the player has not passed; crimson arrows at awake, living bosses.</summary>
        void UpdateWaypoints()
        {
            int current = CurrentZone;
            for (int i = 0; i < zones.Count; i++)
                if (zones[i].waypoint != null) zones[i].waypoint.IsVisible = zones[i].open && current == i + 1;
            bool climax = current >= ZoneCount;
            if (bossWaypoint != null) bossWaypoint.IsVisible = boss.Active(climax);
            if (twinWaypoint != null) twinWaypoint.IsVisible = IsTwinFight && twin.Active(climax);
        }

        void LateUpdate()
        {
            UpdateWaypoints();
            UpdateMusic();
        }

        void Update()
        {
            for (int i = 0; i < zones.Count; i++)
            {
                Zone zone = zones[i];
                if (zone.open || !zone.HasGate) continue;
                bool ready = Cleared(zone);
                if (!ready) continue;
                OpenGate(i);
            }
        }

        /// <summary>Adds the second boss of a twin pair; it shares the first boss's display name.</summary>
        public void ConfigureTwin(Health twinHealth, Behaviour twinMarker, Behaviour twinPursuer, Behaviour twinBrain)
        {
            twin = new EnemyBossRef { health = twinHealth, marker = twinMarker, pursuer = twinPursuer, brain = twinBrain, displayName = boss.displayName };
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
