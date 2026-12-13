using System;
using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Player multipliers plus the active buff/debuff list for HUD badges. PlayerMotor and PlayerShooter read
    /// the multipliers when this component is present (1 otherwise). Run upgrades from PlayerUpgradeRun are
    /// applied on Awake, so they carry across sectors; timed statuses expire on their own.
    /// Run upgrades are level-aware (<see cref="LevelOf"/>, <see cref="PlayerUpgradeLevels.Scale"/>): a level-up in
    /// PlayerUpgradeRun rebuilds the multipliers and adds the extra max-health delta (with an equal heal).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerStats : MonoBehaviour
    {
        private const float MinMultiplier = 0.05f;

        private struct Entry
        {
            public StatusEffect Effect;
            public float Remaining; // +inf = untimed
            public bool RunUpgrade;
        }

        [Tooltip("Receives MaxHealthBonus from statuses such as KineticPlating. Leave empty to use one on this object.")]
        [SerializeField] private Health health;

        private readonly Dictionary<string, float> maxHealthApplied = new Dictionary<string, float>();
        private readonly List<Entry> entries = new List<Entry>();
        private readonly List<ActiveStatus> view = new List<ActiveStatus>();

        public float DamageMultiplier { get; private set; } = 1f;
        public float FireRateMultiplier { get; private set; } = 1f;
        public float MoveSpeedMultiplier { get; private set; } = 1f;
        public float DashCooldownMultiplier { get; private set; } = 1f;

        /// <summary>Snapshot of active statuses (buffs first, then debuffs, in the order they were added).</summary>
        public IReadOnlyList<ActiveStatus> ActiveStatuses => view;
        public bool HasBuff { get; private set; }
        public bool HasDebuff { get; private set; }

        /// <summary>Raised whenever a status is added, refreshed, removed or expires.</summary>
        public event Action StatusesChanged;

        private void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            foreach (StatusEffect u in PlayerUpgradeRun.Upgrades)
            {
                entries.Add(new Entry { Effect = u, Remaining = float.PositiveInfinity, RunUpgrade = true });
                ApplyMaxHealthBonus(u);
            }
            Rebuild(false);
        }

        private void OnEnable() => PlayerUpgradeRun.Changed += HandleRunChanged;
        private void OnDisable() => PlayerUpgradeRun.Changed -= HandleRunChanged;

        // A run upgrade was added, levelled up or set: pick it up (and its new level) without waiting for a new sector.
        private void HandleRunChanged()
        {
            foreach (StatusEffect u in PlayerUpgradeRun.Upgrades)
            {
                int i = entries.FindIndex(x => x.Effect.Id == u.Id);
                var entry = new Entry { Effect = u, Remaining = float.PositiveInfinity, RunUpgrade = true };
                if (i >= 0) entries[i] = entry; else entries.Add(entry);
                ApplyMaxHealthBonus(u);
            }
            Rebuild(true);
        }

        /// <summary>
        /// Level of an active status: 0 when not active, otherwise its run level (1..MaxLevel), or 1 for a status
        /// that is active but not a run upgrade.
        /// </summary>
        public int LevelOf(string id) => HasStatus(id) ? Mathf.Max(1, PlayerUpgradeRun.GetLevel(id)) : 0;

        /// <summary>Total max-health bonus applied by statuses to this player.</summary>
        public float MaxHealthBonusApplied { get; private set; }

        // Applied per status Id per player up to its level's bonus: refreshing does not stack, a level-up adds only the
        // difference (with an equal heal). Removing the status does not shrink MaxHealth (Health has no decrease
        // API); the next sector's player starts from the run's upgrade list.
        private void ApplyMaxHealthBonus(StatusEffect effect)
        {
            if (health == null || string.IsNullOrEmpty(effect.Id)) return;
            int level = Mathf.Max(1, PlayerUpgradeRun.GetLevel(effect.Id));
            float target = PlayerUpgradeLevels.Scale(effect, level).MaxHealthBonus;
            maxHealthApplied.TryGetValue(effect.Id, out float applied);
            float delta = target - applied;
            if (!(delta > 0f)) return;
            health.IncreaseMaxHealth(delta, alsoHeal: true);
            maxHealthApplied[effect.Id] = target;
            MaxHealthBonusApplied += delta;
        }

        private void Update()
        {
            bool expired = false;
            float dt = Time.deltaTime;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry e = entries[i];
                if (float.IsPositiveInfinity(e.Remaining)) continue;
                e.Remaining -= dt;
                if (e.Remaining <= 0f) { entries.RemoveAt(i); expired = true; }
                else entries[i] = e;
            }
            if (expired) Rebuild(true);
            else RefreshRemaining();
        }

        /// <summary>
        /// Adds a status, or refreshes it if one with the same Id is active. With runUpgrade the status also goes
        /// into PlayerUpgradeRun, so later sectors keep it (its duration is ignored).
        /// </summary>
        public void AddStatus(StatusEffect effect, bool runUpgrade = false)
        {
            if (string.IsNullOrEmpty(effect.Id)) throw new ArgumentException("Status needs an Id", nameof(effect));
            if (runUpgrade) { effect.Duration = 0f; PlayerUpgradeRun.Add(effect); }
            var entry = new Entry
            {
                Effect = effect,
                Remaining = effect.Duration > 0f ? effect.Duration : float.PositiveInfinity,
                RunUpgrade = runUpgrade || PlayerUpgradeRun.Contains(effect.Id),
            };
            int i = entries.FindIndex(x => x.Effect.Id == effect.Id);
            if (i >= 0) entries[i] = entry; else entries.Add(entry);
            ApplyMaxHealthBonus(effect);
            Rebuild(true);
        }

        /// <summary>Removes a status by Id (and from the run, if it was a run upgrade).</summary>
        public bool RemoveStatus(string id)
        {
            int removed = entries.RemoveAll(x => x.Effect.Id == id);
            PlayerUpgradeRun.Remove(id);
            if (removed > 0) Rebuild(true);
            return removed > 0;
        }

        /// <summary>Removes every status that is not a run upgrade (e.g. on sector end).</summary>
        public void ClearTemporaryStatuses()
        {
            int removed = entries.RemoveAll(x => !x.RunUpgrade);
            if (removed > 0) Rebuild(true);
        }

        public bool HasStatus(string id) => entries.Exists(x => x.Effect.Id == id);

        private void Rebuild(bool notify)
        {
            float dmg = 1f, rate = 1f, move = 1f, dash = 1f;
            foreach (Entry e in entries)
            {
                StatusEffect fx = PlayerUpgradeLevels.Scale(e.Effect, Mathf.Max(1, PlayerUpgradeRun.GetLevel(e.Effect.Id)));
                dmg *= Positive(fx.Damage);
                rate *= Positive(fx.FireRate);
                move *= Positive(fx.MoveSpeed);
                dash *= Positive(fx.DashCooldown);
            }
            DamageMultiplier = Mathf.Max(MinMultiplier, dmg);
            FireRateMultiplier = Mathf.Max(MinMultiplier, rate);
            MoveSpeedMultiplier = Mathf.Max(MinMultiplier, move);
            DashCooldownMultiplier = Mathf.Max(MinMultiplier, dash);

            view.Clear();
            HasBuff = HasDebuff = false;
            foreach (Entry e in entries) if (!e.Effect.IsDebuff) { view.Add(new ActiveStatus(e.Effect, e.Remaining, e.RunUpgrade)); HasBuff = true; }
            foreach (Entry e in entries) if (e.Effect.IsDebuff) { view.Add(new ActiveStatus(e.Effect, e.Remaining, e.RunUpgrade)); HasDebuff = true; }

            if (notify) StatusesChanged?.Invoke();
        }

        private void RefreshRemaining()
        {
            // keep the snapshot's countdowns current without raising StatusesChanged every frame
            if (view.Count == 0) return;
            int v = 0;
            foreach (Entry e in entries) if (!e.Effect.IsDebuff) view[v++] = new ActiveStatus(e.Effect, e.Remaining, e.RunUpgrade);
            foreach (Entry e in entries) if (e.Effect.IsDebuff) view[v++] = new ActiveStatus(e.Effect, e.Remaining, e.RunUpgrade);
        }

        // 0 or negative means "not set" in a hand-built struct; treat it as no change.
        private static float Positive(float m) => m > 0f ? m : 1f;
    }
}
