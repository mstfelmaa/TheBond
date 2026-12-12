using System;
using TheBond.Bond;
using TheBond.Partner;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Turns the run's Bond tier and Neural Overdrive stacks into combat effects:
    /// High Bond = SYNC BOOST on the player and a 1.25x partner (damage and fire rate, boosted look);
    /// Low Bond = STATIC DRIFT on the player and a 0.85x partner fire rate (glitched look); Mid = neither.
    /// Neural Overdrive multiplies the partner's damage and fire rate on top.
    /// </summary>
    public class BondSynergy : MonoBehaviour
    {
        public const float HighPartnerMultiplier = 1.25f;
        public const float LowPartnerFireRate = 0.85f;

        [SerializeField] PlayerStats playerStats;
        [SerializeField] PartnerAutoAttack partner;

        public enum PartnerLink { Neutral, Synced, Static }

        /// <summary>The partner state shown on the HUD's partner badge.</summary>
        public PartnerLink Link { get; private set; }
        public PlayerStats PlayerStats => playerStats;
        public PartnerAutoAttack Partner => partner;

        /// <summary>Raised after the effects were re-applied.</summary>
        public event Action Changed;

        public void Configure(PlayerStats stats, PartnerAutoAttack partnerAttack)
        {
            playerStats = stats;
            partner = partnerAttack;
        }

        void OnEnable()
        {
            NarrativeRun.Bond.Changed += OnBondChanged;
            NarrativeRun.PartnerUpgradesChanged += Apply;
        }

        void OnDisable()
        {
            NarrativeRun.Bond.Changed -= OnBondChanged;
            NarrativeRun.PartnerUpgradesChanged -= Apply;
        }

        void Start() => Apply();

        void OnBondChanged(int _) => Apply();

        /// <summary>Re-applies the effects for the current Bond tier and overdrive stacks.</summary>
        public void Apply()
        {
            BondTier tier = NarrativeRun.Bond.Tier;
            Link = tier == BondTier.High ? PartnerLink.Synced : tier == BondTier.Low ? PartnerLink.Static : PartnerLink.Neutral;

            if (playerStats != null)
            {
                SetStatus(PlayerStatusPresets.SyncBoost, Link == PartnerLink.Synced);
                SetStatus(PlayerStatusPresets.StaticDrift, Link == PartnerLink.Static);
            }

            if (partner != null)
            {
                float overdrive = NarrativeRun.PartnerOverdriveMultiplier;
                float damage = overdrive, rate = overdrive;
                if (Link == PartnerLink.Synced) { damage *= HighPartnerMultiplier; rate *= HighPartnerMultiplier; }
                else if (Link == PartnerLink.Static) rate *= LowPartnerFireRate;
                partner.DamageMultiplier = damage;
                partner.FireRateMultiplier = rate;
                partner.SetBuffVisual(Link == PartnerLink.Synced || (Link == PartnerLink.Neutral && NarrativeRun.PartnerOverdrive > 0),
                    Link == PartnerLink.Static);
            }
            Changed?.Invoke();
        }

        void SetStatus(StatusEffect effect, bool active)
        {
            bool has = playerStats.HasStatus(effect.Id);
            if (active && !has) playerStats.AddStatus(effect);
            else if (!active && has) playerStats.RemoveStatus(effect.Id);
        }
    }
}
