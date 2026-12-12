using System;
using TheBond.Bond;
using TheBond.Partner;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// CORE &lt;-&gt; COMBAT synergy driven by the run's Bond and run upgrades:
    /// - the Bond value goes to PlayerBondSync.ApplyBondTier and PartnerBondTether.SetBondTier;
    /// - High Bond = SYNC BOOST + partner x1.25 damage / fire rate; Low Bond = STATIC DRIFT + partner x0.85 fire rate;
    /// - Q (PlayerBondSync.SyncTriggered) fires the partner's Resonance Surge (wider with Resonance Capacitor);
    /// - Twin Beam follows the TwinBeam upgrade;
    /// - partner kills add Bond Sync charge, and heal the Operative with Tether Siphon.
    /// </summary>
    public class BondSynergy : MonoBehaviour
    {
        public const float HighPartnerMultiplier = 1.25f;
        public const float LowPartnerFireRate = 0.85f;
        public const float SurgeRadius = 4.5f;
        public const float CapacitorSurgeRadius = 6.5f;
        public const float SurgeDamage = 45f;
        public const float KillCharge = 0.08f;
        public const float CapacitorKillCharge = 0.14f;
        public const float SiphonHeal = 8f;

        [SerializeField] PlayerStats playerStats;
        [SerializeField] PlayerBondSync bondSync;
        [SerializeField] Health playerHealth;
        [SerializeField] PartnerAutoAttack partner;
        [SerializeField] PartnerBondTether tether;

        public enum PartnerLink { Neutral, Synced, Static }

        /// <summary>The partner state shown on the HUD's partner badge.</summary>
        public PartnerLink Link { get; private set; }
        public PlayerStats PlayerStats => playerStats;
        public PlayerBondSync BondSync => bondSync;
        public PartnerAutoAttack Partner => partner;
        public PartnerBondTether Tether => tether;
        /// <summary>HUD tier label for the current Bond.</summary>
        public string TierLabel => Link == PartnerLink.Synced ? "HIGH SYNC" : Link == PartnerLink.Static ? "COLD PROTOCOL" : "BALANCED";
        public int Surges { get; private set; }

        /// <summary>Raised after the effects were re-applied.</summary>
        public event Action Changed;

        public void Configure(PlayerStats stats, PlayerBondSync sync, Health operative, PartnerAutoAttack partnerAttack, PartnerBondTether bondTether)
        {
            playerStats = stats;
            bondSync = sync;
            playerHealth = operative;
            partner = partnerAttack;
            tether = bondTether;
        }

        void OnEnable()
        {
            NarrativeRun.Bond.Changed += OnBondChanged;
            PlayerUpgradeRun.Changed += Apply;
            if (bondSync != null) bondSync.SyncTriggered += OnSync;
            if (partner != null) partner.PartnerKillReward += OnPartnerKill;
        }

        void OnDisable()
        {
            NarrativeRun.Bond.Changed -= OnBondChanged;
            PlayerUpgradeRun.Changed -= Apply;
            if (bondSync != null) bondSync.SyncTriggered -= OnSync;
            if (partner != null) partner.PartnerKillReward -= OnPartnerKill;
        }

        void Start() => Apply();

        void OnBondChanged(int _) => Apply();

        /// <summary>Re-applies the effects for the current Bond and run upgrades.</summary>
        public void Apply()
        {
            int bond = NarrativeRun.Bond.Value;
            BondTier tier = NarrativeRun.Bond.Tier;
            Link = tier == BondTier.High ? PartnerLink.Synced : tier == BondTier.Low ? PartnerLink.Static : PartnerLink.Neutral;

            if (bondSync != null) bondSync.ApplyBondTier(bond);
            if (tether != null) tether.SetBondTier(bond);
            if (playerStats != null)
            {
                SetStatus(PlayerStatusPresets.SyncBoost, Link == PartnerLink.Synced);
                SetStatus(PlayerStatusPresets.StaticDrift, Link == PartnerLink.Static);
            }
            if (partner != null)
            {
                float damage = 1f, rate = 1f;
                if (Link == PartnerLink.Synced) { damage = HighPartnerMultiplier; rate = HighPartnerMultiplier; }
                else if (Link == PartnerLink.Static) rate = LowPartnerFireRate;
                partner.DamageMultiplier = damage;
                partner.FireRateMultiplier = rate;
                partner.TwinBeamEnabled = PlayerUpgradeRun.Contains(PlayerUpgradeRun.TwinBeam);
                partner.SetBuffVisual(Link == PartnerLink.Synced, Link == PartnerLink.Static);
            }
            Changed?.Invoke();
        }

        static bool Capacitor => PlayerUpgradeRun.Contains(PlayerUpgradeRun.ResonanceCapacitor);

        void OnSync(BondSyncTier _)
        {
            if (partner == null) return;
            Surges++;
            partner.TriggerResonanceSurge(Capacitor ? CapacitorSurgeRadius : SurgeRadius, SurgeDamage);
        }

        void OnPartnerKill(Health _)
        {
            if (bondSync != null) bondSync.AddCharge(Capacitor ? CapacitorKillCharge : KillCharge);
            if (playerHealth != null && PlayerUpgradeRun.Contains(PlayerUpgradeRun.TetherSiphon)) playerHealth.TryHeal(SiphonHeal);
        }

        void SetStatus(StatusEffect effect, bool active)
        {
            bool has = playerStats.HasStatus(effect.Id);
            if (active && !has) playerStats.AddStatus(effect);
            else if (!active && has) playerStats.RemoveStatus(effect.Id);
        }
    }
}
