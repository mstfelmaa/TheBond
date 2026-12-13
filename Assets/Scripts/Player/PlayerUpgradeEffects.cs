using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Player
{
    /// <summary>
    /// Behaviour for catalog upgrades that are more than multipliers, read from PlayerStats.HasStatus:
    /// VolatileImpact (a Physical kill sets off a small kinetic blast), AdrenalineLoop (a kill grants a brief
    /// move-speed surge) and PhaseDash (the dash leaves a kinetic wake that damages Physical enemies along its path).
    /// Blast and wake hits go through PlayerCombatEvents; a blast kill never sets off another blast.
    /// Everything scales with the upgrade's level (<see cref="PlayerUpgradeLevels"/>), and it runs the build upgrades:
    /// <list type="bullet">
    /// <item>FrostRounds: bolt / rail / melee hits chill the target's NavMeshAgent (slower for a few seconds, the
    /// speed is restored when it expires or this component goes away); Lv 3 deals +10% to chilled targets.</item>
    /// <item>VampiricEdge: melee hits and weapon kills heal the Operative (0.5 s cooldown per heal kind).</item>
    /// <item>OverloadShield: a kinetic shield refunds incoming Health damage until it is empty and recharges after
    /// 5 s without damage. A lethal hit while it holds breaks it instead of killing (shield gate).</item>
    /// <item>SoulMagnet: Soul Energy regen, pickup radius and Bond gain multipliers.</item>
    /// <item>HeavyCaliber: damage via PlayerStats; <see cref="ImpactMultiplier"/> for knockback and stagger.</item>
    /// </list>
    /// </summary>
    public class PlayerUpgradeEffects : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerStats stats;
        [SerializeField] private PlayerCombatEvents combat;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private Health health;
        [SerializeField] private DamageDomain domain = DamageDomain.Physical;

        [Header("Volatile Impact")]
        [SerializeField, Min(0.1f)] private float blastRadius = 2.6f;
        [SerializeField, Min(0f)] private float blastDamage = 30f;
        [SerializeField] private Color blastColor = new Color(7f, 3f, 0.8f, 1f);

        [Header("Phase Dash wake")]
        [SerializeField, Min(0.1f)] private float wakeRadius = 1.3f;
        [SerializeField, Min(0f)] private float wakeDamage = 20f;
        [SerializeField] private Color wakeColor = new Color(0.9f, 4.5f, 6f, 1f);

        [Header("Frost Rounds")]
        [SerializeField] private Color frostColor = new Color(1.2f, 3.4f, 6f, 1f);

        [Header("Overload Shield")]
        [Tooltip("Shield points restored per second once recharging.")]
        [SerializeField, Min(0f)] private float shieldRechargeRate = 20f;
        [SerializeField] private Color shieldColor = new Color(6f, 4.6f, 1.4f, 1f);

        [SerializeField] private Material vfxMaterial;

        private struct Chill
        {
            public float BaseSpeed;
            public float AppliedSpeed;
            public float Slow;
            public float Until;
        }

        private readonly Collider[] overlap = new Collider[48];
        private readonly HashSet<Health> struck = new HashSet<Health>();
        private readonly Dictionary<NavMeshAgent, Chill> chilledAgents = new Dictionary<NavMeshAgent, Chill>();
        private readonly Dictionary<Health, float> chilledUntil = new Dictionary<Health, float>();
        private readonly List<NavMeshAgent> agentScratch = new List<NavMeshAgent>();
        private readonly List<Health> healthScratch = new List<Health>();
        private float nextMeleeHealTime = float.NegativeInfinity;
        private float nextKillHealTime = float.NegativeInfinity;
        private float shield;
        private float shieldMaxSeen;
        private float lastHealth = -1f;
        private float lastDamageTime = float.NegativeInfinity;

        private int Level(string id) => stats != null ? stats.LevelOf(id) : 0;

        /// <summary>Volatile Impact blast radius at the current level.</summary>
        public float BlastRadius => blastRadius * PlayerUpgradeLevels.VolatileScale(Level(PlayerUpgradeRun.VolatileImpact));
        /// <summary>Volatile Impact blast damage at the current level.</summary>
        public float BlastDamage => blastDamage * PlayerUpgradeLevels.VolatileScale(Level(PlayerUpgradeRun.VolatileImpact));
        public float WakeRadius => wakeRadius;
        /// <summary>Phase Dash wake damage at the current level.</summary>
        public float WakeDamage => wakeDamage * PlayerUpgradeLevels.PhaseWakeScale(Level(PlayerUpgradeRun.PhaseDash));
        public int BlastCount { get; private set; }
        public int WakeCount { get; private set; }

        /// <summary>Overload Shield points left.</summary>
        public float CurrentShield => MaxShield > 0f ? Mathf.Min(shield, MaxShield) : 0f;
        /// <summary>Overload Shield capacity at the current level (0 without the upgrade).</summary>
        public float MaxShield => PlayerUpgradeLevels.OverloadShieldMax(Level(PlayerUpgradeRun.OverloadShield));
        /// <summary>Damage the shield has absorbed so far.</summary>
        public float ShieldAbsorbed { get; private set; }
        public int ShieldBreaks { get; private set; }
        /// <summary>Soul Energy regen multiplier (Soul Magnet).</summary>
        public float SoulRegenMultiplier => PlayerUpgradeLevels.SoulMagnetRegen(Level(PlayerUpgradeRun.SoulMagnet));
        /// <summary>Pickup radius multiplier for Integration's pickups (Soul Magnet).</summary>
        public float PickupRadiusMultiplier => PlayerUpgradeLevels.SoulMagnetPickupRadius(Level(PlayerUpgradeRun.SoulMagnet));
        /// <summary>Bond gain multiplier for Integration's Bond value (Soul Magnet).</summary>
        public float BondGainMultiplier => PlayerUpgradeLevels.SoulMagnetBondGain(Level(PlayerUpgradeRun.SoulMagnet));
        /// <summary>Knockback distance and stagger impulse multiplier (Heavy Caliber).</summary>
        public float ImpactMultiplier => PlayerUpgradeLevels.HeavyCaliberImpact(Level(PlayerUpgradeRun.HeavyCaliber));
        /// <summary>Total Vampiric Edge healing so far.</summary>
        public float VampiricHealed { get; private set; }
        public int ChillCount { get; private set; }

        /// <summary>True while the target is chilled by Frost Rounds.</summary>
        public bool IsChilled(Health target) => target != null && chilledUntil.TryGetValue(target, out float until) && Time.time < until;
        /// <summary>True while Frost Rounds slows this agent.</summary>
        public bool IsAgentChilled(NavMeshAgent agent) => agent != null && chilledAgents.ContainsKey(agent);

        public event Action<Vector3, int> BlastTriggered;
        public event Action<Vector3, Vector3, int> WakeTriggered;

        private void Awake()
        {
            if (stats == null) stats = GetComponent<PlayerStats>();
            if (combat == null) combat = GetComponent<PlayerCombatEvents>();
            if (motor == null) motor = GetComponent<PlayerMotor>();
            if (health == null) health = GetComponent<Health>();
        }

        private void OnEnable()
        {
            if (combat != null)
            {
                combat.Killed += HandleKill;
                combat.HitLanded += HandleHit;
                combat.OutgoingDamageMultiplier = OutgoingMultiplier;
            }
            if (motor != null) motor.DashEnded += HandleDashEnded;
            if (health != null) health.BeforeFatalDamage += TryAbsorbFatal;
            lastHealth = health != null ? health.CurrentHealth : -1f;
        }

        private void OnDisable()
        {
            if (combat != null)
            {
                combat.Killed -= HandleKill;
                combat.HitLanded -= HandleHit;
                if (combat.OutgoingDamageMultiplier == (Func<Health, PlayerDamageSource, float>)OutgoingMultiplier) combat.OutgoingDamageMultiplier = null;
            }
            if (motor != null) motor.DashEnded -= HandleDashEnded;
            if (health != null) health.BeforeFatalDamage -= TryAbsorbFatal;
            RestoreAllChills();
        }

        private bool Has(string id) => stats != null && stats.HasStatus(id);

        private static bool IsWeaponSource(PlayerDamageSource s) =>
            s == PlayerDamageSource.Bolt || s == PlayerDamageSource.Rail || s == PlayerDamageSource.Melee || s == PlayerDamageSource.Concussion;

        private void HandleKill(Health target, Vector3 point, PlayerDamageSource source)
        {
            int adrenaline = Level(PlayerUpgradeRun.AdrenalineLoop);
            if (adrenaline > 0) stats.AddStatus(PlayerStatusPresets.AdrenalineSurgeAt(adrenaline));
            if (source != PlayerDamageSource.Blast && target != null && target.Domain == DamageDomain.Physical
                && Has(PlayerUpgradeRun.VolatileImpact))
                Blast(point, target);

            int vamp = Level(PlayerUpgradeRun.VampiricEdge);
            if (vamp > 0 && IsWeaponSource(source) && Time.time >= nextKillHealTime)
            {
                nextKillHealTime = Time.time + PlayerUpgradeLevels.VampiricHealCooldown;
                Heal(PlayerUpgradeLevels.VampiricKillHeal(vamp));
            }
        }

        private void HandleHit(Health target, float damage, Vector3 point, PlayerDamageSource source)
        {
            int vamp = Level(PlayerUpgradeRun.VampiricEdge);
            if (vamp > 0 && source == PlayerDamageSource.Melee && Time.time >= nextMeleeHealTime)
            {
                nextMeleeHealTime = Time.time + PlayerUpgradeLevels.VampiricHealCooldown;
                Heal(PlayerUpgradeLevels.VampiricMeleeHeal(vamp));
            }

            int frost = Level(PlayerUpgradeRun.FrostRounds);
            if (frost > 0 && target != null && !target.IsDead
                && (source == PlayerDamageSource.Bolt || source == PlayerDamageSource.Rail || source == PlayerDamageSource.Melee))
                ApplyChill(target, frost, point);
        }

        private void Heal(float amount)
        {
            if (health == null || !(amount > 0f) || health.IsDead) return;
            float before = health.CurrentHealth;
            if (!health.TryHeal(amount)) return;
            VampiricHealed += health.CurrentHealth - before;
        }

        // PlayerCombatEvents hook: Frost Rounds Lv 3 deals +10% to targets that are already chilled.
        private float OutgoingMultiplier(Health target, PlayerDamageSource source)
        {
            if (!IsWeaponSource(source)) return 1f;
            int frost = Level(PlayerUpgradeRun.FrostRounds);
            return frost > 0 && IsChilled(target) ? PlayerUpgradeLevels.FrostChilledBonus(frost) : 1f;
        }

        // ---------- Frost Rounds ----------

        private void ApplyChill(Health target, int level, Vector3 point)
        {
            float until = Time.time + PlayerUpgradeLevels.FrostDuration(level);
            bool fresh = !IsChilled(target);
            chilledUntil[target] = until;
            ChillCount++;

            NavMeshAgent agent = target.GetComponentInParent<NavMeshAgent>();
            if (agent == null) agent = target.GetComponentInChildren<NavMeshAgent>();
            if (agent != null)
            {
                float slow = PlayerUpgradeLevels.FrostSlow(level);
                if (chilledAgents.TryGetValue(agent, out Chill c))
                {
                    c.Slow = Mathf.Max(c.Slow, slow);
                    c.Until = Mathf.Max(c.Until, until);
                    c.AppliedSpeed = c.BaseSpeed * (1f - c.Slow);
                }
                else c = new Chill { BaseSpeed = agent.speed, Slow = slow, Until = until, AppliedSpeed = agent.speed * (1f - slow) };
                agent.speed = c.AppliedSpeed;
                chilledAgents[agent] = c;
            }
            if (fresh)
                PlayerVfx.Ring("VFX_FrostChill", vfxMaterial, frostColor, new Vector3(point.x, target.transform.position.y, point.z), 0.9f, 0.08f, 0.3f);
        }

        private void UpdateChills()
        {
            if (chilledAgents.Count > 0)
            {
                agentScratch.Clear();
                agentScratch.AddRange(chilledAgents.Keys);
                float now = Time.time;
                foreach (NavMeshAgent agent in agentScratch)
                {
                    Chill c = chilledAgents[agent];
                    if (agent == null) { chilledAgents.Remove(agent); continue; }
                    if (now >= c.Until) { RestoreChill(agent, c); chilledAgents.Remove(agent); continue; }
                    // Something else (enemy AI, a phase change) set a new speed: treat it as the new base, keep the slow.
                    if (Mathf.Abs(agent.speed - c.AppliedSpeed) > 0.001f)
                    {
                        c.BaseSpeed = agent.speed;
                        c.AppliedSpeed = c.BaseSpeed * (1f - c.Slow);
                        agent.speed = c.AppliedSpeed;
                        chilledAgents[agent] = c;
                    }
                }
            }
            if (chilledUntil.Count > 0)
            {
                healthScratch.Clear();
                foreach (var kv in chilledUntil) if (kv.Key == null || Time.time >= kv.Value) healthScratch.Add(kv.Key);
                foreach (Health h in healthScratch) chilledUntil.Remove(h);
            }
        }

        private static void RestoreChill(NavMeshAgent agent, Chill c)
        {
            // Only undo our own slow: if something changed the speed since, leave theirs.
            if (agent != null && Mathf.Abs(agent.speed - c.AppliedSpeed) <= 0.001f) agent.speed = c.BaseSpeed;
        }

        private void RestoreAllChills()
        {
            foreach (var kv in chilledAgents) RestoreChill(kv.Key, kv.Value);
            chilledAgents.Clear();
            chilledUntil.Clear();
        }

        // ---------- Overload Shield ----------

        private void LateUpdate()
        {
            UpdateChills();
            UpdateShield();
        }

        private void UpdateShield()
        {
            if (health == null) return;
            float max = MaxShield;
            if (max > shieldMaxSeen) { shield += max - shieldMaxSeen; shieldMaxSeen = max; } // a new level starts full
            else if (max < shieldMaxSeen) shieldMaxSeen = max;
            shield = Mathf.Clamp(shield, 0f, max);

            float hp = health.CurrentHealth;
            if (lastHealth >= 0f && hp < lastHealth - 0.0001f && !health.IsDead)
            {
                lastDamageTime = Time.time;
                float absorb = Mathf.Min(lastHealth - hp, shield);
                if (absorb > 0f)
                {
                    shield -= absorb;
                    health.TryHeal(absorb);
                    ShieldAbsorbed += absorb;
                    if (shield <= 0.0001f) BreakShield();
                }
                hp = health.CurrentHealth;
            }
            lastHealth = health.IsDead ? -1f : hp;

            if (max > 0f && shield < max && Time.time - lastDamageTime >= PlayerUpgradeLevels.OverloadShieldRechargeDelay)
                shield = Mathf.Min(max, shield + shieldRechargeRate * Time.deltaTime);
        }

        /// <summary>
        /// Shield gate for a lethal hit (Health.BeforeFatalDamage; PlayerLastStand asks this first): while the shield
        /// holds, it breaks instead of the Operative dying and she is left with up to the shield's worth of health.
        /// </summary>
        public bool TryAbsorbFatal()
        {
            if (health == null || MaxShield <= 0f || shield <= 0.0001f) return false;
            float keep = Mathf.Max(1f, Mathf.Min(lastHealth > 0f ? lastHealth : 1f, shield));
            ShieldAbsorbed += shield;
            shield = 0f;
            lastDamageTime = Time.time;
            float missing = keep - health.CurrentHealth;
            if (missing > 0f) health.TryHeal(missing);
            lastHealth = Mathf.Max(1f, health.CurrentHealth);
            BreakShield();
            return true;
        }

        private void BreakShield()
        {
            shield = 0f;
            ShieldBreaks++;
            PlayerVfx.Ring("VFX_OverloadShieldBreak", vfxMaterial, shieldColor, transform.position, 1.4f, 0.12f, 0.3f);
        }

        /// <summary>Fills the shield to its current max (tests / sector start).</summary>
        public void RefillShield() { shieldMaxSeen = MaxShield; shield = shieldMaxSeen; }

        /// <summary>Kinetic blast at point: damages living same-domain actors in blastRadius (not the player, not exclude).</summary>
        public int Blast(Vector3 point, Health exclude = null)
        {
            Vector3 center = new Vector3(point.x, transform.position.y + 0.9f, point.z);
            float radius = BlastRadius;
            int hitCount = DamageInVolume(Physics.OverlapSphereNonAlloc(center, radius, overlap, ~0, QueryTriggerInteraction.Ignore),
                exclude, BlastDamage, PlayerDamageSource.Blast, point);
            BlastCount++;
            PlayerVfx.Ring("VFX_VolatileBlast", vfxMaterial, blastColor, new Vector3(point.x, transform.position.y, point.z), radius, 0.2f, 0.3f);
            BlastTriggered?.Invoke(point, hitCount);
            return hitCount;
        }

        private void HandleDashEnded(Vector3 start, Vector3 end)
        {
            if (!Has(PlayerUpgradeRun.PhaseDash)) return;
            Vector3 up = Vector3.up * 0.9f;
            int count = Physics.OverlapCapsuleNonAlloc(start + up, end + up, wakeRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
            int hitCount = DamageInVolume(count, null, WakeDamage, PlayerDamageSource.DashWake, end);
            WakeCount++;
            PlayerVfx.Line("VFX_PhaseWake", vfxMaterial, wakeColor, new[] { start + Vector3.up * 0.1f, end + Vector3.up * 0.1f }, wakeRadius * 0.6f, 0.3f);
            PlayerVfx.Ring("VFX_PhaseWakeRing", vfxMaterial, wakeColor, end, wakeRadius * 1.3f, 0.12f, 0.25f);
            WakeTriggered?.Invoke(start, end, hitCount);
        }

        // Collects targets first, then deals damage: a kill inside the loop can set off another blast (re-entrant).
        private int DamageInVolume(int count, Health exclude, float damage, PlayerDamageSource source, Vector3 fallbackPoint)
        {
            struck.Clear();
            if (exclude != null) struck.Add(exclude);
            Transform ownerRoot = transform.root;
            var targets = new List<KeyValuePair<Health, Vector3>>();
            for (int i = 0; i < count; i++)
            {
                Collider col = overlap[i];
                if (col == null || col.transform.root == ownerRoot) continue;
                Health h = col.GetComponentInParent<Health>();
                if (h == null || h.IsDead || h.Domain != domain || !struck.Add(h)) continue;
                targets.Add(new KeyValuePair<Health, Vector3>(h, col.bounds.center));
            }
            int hitCount = 0;
            foreach (var t in targets)
            {
                bool accepted = combat != null ? combat.Deal(t.Key, damage, domain, t.Value, source) : t.Key.TryDamage(damage, domain);
                if (accepted) hitCount++;
            }
            return hitCount;
        }
    }
}
