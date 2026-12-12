using System;
using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Enemies;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Banks COMBAT's loot into the shared economy: every LootPickup.Collected adds its RAM (run currency) or CPU (saved
    /// meta currency) through RunEconomy, and is re-raised as <see cref="Banked"/> for the HUD's floating "+12 RAM" text.
    /// Also watches the operative's Physical bolts: one that passes through a living Digital enemy raises
    /// <see cref="PartnerOnlyHit"/> once (the HUD shows "IMMUNE"), throttled so a volley reads as one cue.
    /// </summary>
    [DisallowMultipleComponent]
    public class RunLoot : MonoBehaviour
    {
        /// <summary>Distance (m) at which a Physical bolt counts as passing through a Digital enemy.</summary>
        public const float PassRadius = 0.9f;
        /// <summary>Shortest gap (s) between two "partner only" cues.</summary>
        public const float HintCooldown = 0.75f;
        /// <summary>COMBAT's upcoming LootKind.Health (index 2): the pickup heals in COMBAT; here it only raises the cue.</summary>
        public const int HealthKind = 2;

        /// <summary>RAM / CPU collected since the run started (reset with the run).</summary>
        public static int RamThisRun { get; private set; }
        public static int CpuThisRun { get; private set; }

        /// <summary>Raised after a pickup is banked: kind, amount, world position.</summary>
        public event Action<LootKind, int, Vector3> Banked;
        /// <summary>Raised when a Physical bolt passes through a Digital enemy: that enemy's position.</summary>
        public event Action<Vector3> PartnerOnlyHit;

        PlayerShooter shooter;
        readonly List<Tracked> bolts = new List<Tracked>();
        readonly List<Health> digital = new List<Health>();
        float nextHint;

        sealed class Tracked
        {
            public PlayerProjectile Bolt;
            public Vector3 Last;
            public readonly HashSet<Health> Passed = new HashSet<Health>();
        }

        /// <summary>Fresh run: the run totals go back to 0 (called with NarrativeRun.ResetRun).</summary>
        public static void ResetRunTotals()
        {
            RamThisRun = 0;
            CpuThisRun = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => ResetRunTotals();

        void OnEnable() => LootPickup.Collected += OnCollected;

        void OnDisable()
        {
            LootPickup.Collected -= OnCollected;
            if (shooter != null) shooter.Fired -= OnFired;
        }

        void Start()
        {
            var flow = GetComponent<ArenaFlow>();
            if (flow != null && flow.Player != null) shooter = flow.Player.GetComponent<PlayerShooter>();
            if (shooter != null) shooter.Fired += OnFired;
            foreach (Health h in FindObjectsByType<Health>(FindObjectsSortMode.None))
                if (h.Domain == DamageDomain.Digital && h.GetComponent<EnemyPursuer>() != null) digital.Add(h);
        }

        void OnCollected(LootKind kind, int amount, Vector3 at)
        {
            if (amount <= 0) return;
            if ((int)kind == HealthKind) { }   // healed by COMBAT's pickup; the HUD shows "+25 HP"
            else if (kind == LootKind.Cpu)
            {
                RunEconomy.AddCpu(amount);
                CpuThisRun += amount;
            }
            else
            {
                RunEconomy.AddRam(amount);
                RamThisRun += amount;
            }
            Banked?.Invoke(kind, amount, at);
        }

        void OnFired(PlayerProjectile centre)
        {
            if (shooter == null) return;
            foreach (PlayerProjectile bolt in shooter.LastVolley) Track(bolt);
            if (shooter.LastVolley.Count == 0) Track(centre);
        }

        void Track(PlayerProjectile bolt)
        {
            if (bolt != null && bolt.Domain == DamageDomain.Physical)
                bolts.Add(new Tracked { Bolt = bolt, Last = bolt.transform.position });
        }

        void LateUpdate()
        {
            // The bolt's path since last frame (XZ) is tested as a segment, so a fast bolt never skips past an enemy.
            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                Tracked t = bolts[i];
                if (t.Bolt == null || !t.Bolt.isActiveAndEnabled) { bolts.RemoveAt(i); continue; }
                Vector3 now = t.Bolt.transform.position;
                Vector2 a = new Vector2(t.Last.x, t.Last.z), b = new Vector2(now.x, now.z);
                t.Last = now;
                foreach (Health enemy in digital)
                {
                    if (enemy == null || enemy.IsDead || t.Passed.Contains(enemy)) continue;
                    Vector2 e = new Vector2(enemy.transform.position.x, enemy.transform.position.z);
                    Vector2 ab = b - a;
                    float u = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(e - a, ab) / ab.sqrMagnitude) : 0f;
                    if ((a + ab * u - e).sqrMagnitude > PassRadius * PassRadius) continue;
                    t.Passed.Add(enemy);
                    ReportPartnerOnly(enemy.transform.position);
                }
            }
        }

        /// <summary>Raises the "partner only" cue (throttled). Public for tests.</summary>
        public void ReportPartnerOnly(Vector3 at)
        {
            if (Time.unscaledTime < nextHint) return;
            nextHint = Time.unscaledTime + HintCooldown;
            PartnerOnlyHit?.Invoke(at);
        }
    }
}
