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
    /// - partner kills add Bond Sync charge, and heal the Operative with Tether Siphon;
    /// - Last Stand (PlayerLastStand.LastStandTriggered) takes the partner offline (PartnerAutoAttack.SetOffline);
    /// - the Melee Blade deals x2.5 to staggered bosses (PlayerCombatEvents.SetMeleeBonusMultiplier + BossStagger);
    /// - Bond Combo: an Operative hit on a partner-marked enemy (PartnerBondMarker.ConsumeMark), or on a Digital
    ///   enemy while Soul Overcharged, fires PlayerCombatEvents.TriggerBondCombo;
    /// - the scene's DigitalPartner is bound to PlayerSoulLink.Partner (and so to PlayerEnergyAmmo).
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
        [SerializeField] PlayerLastStand lastStand;
        [SerializeField] PlayerSoulLink soulLink;
        [SerializeField] PlayerEnergyAmmo energyAmmo;
        [SerializeField] PlayerCombatEvents combatEvents;
        [SerializeField] PartnerBondMarker bondMarker;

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
        public PlayerLastStand LastStand => lastStand;
        public PlayerSoulLink SoulLink => soulLink;
        public PlayerEnergyAmmo EnergyAmmo => energyAmmo;
        public PartnerBondMarker BondMarker => bondMarker;
        /// <summary>Bond Combos this sector fired.</summary>
        public int BondCombos { get; private set; }
        /// <summary>Times Last Stand took the partner offline this sector.</summary>
        public int PartnerOfflineCount { get; private set; }

        /// <summary>Raised when Last Stand takes the partner offline, with the offline seconds (HUD cue).</summary>
        public event Action<float> PartnerKnockedOffline;
        /// <summary>Raised when a Bond Combo fires (HUD cue).</summary>
        public event Action<Health, Vector3> BondComboFired;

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

        /// <summary>CORE soul systems and the partner's Bond Mark (scene references, set by the builder).</summary>
        public void ConfigureSoul(PlayerLastStand stand, PlayerSoulLink link, PlayerEnergyAmmo ammo, PlayerCombatEvents events, PartnerBondMarker marker)
        {
            lastStand = stand;
            soulLink = link;
            energyAmmo = ammo;
            combatEvents = events;
            bondMarker = marker;
        }

        void Awake()
        {
            // Fall back to the scene's own pieces (test fixtures built without ConfigureSoul).
            GameObject operative = playerHealth != null ? playerHealth.gameObject : null;
            if (operative != null)
            {
                if (lastStand == null) lastStand = operative.GetComponent<PlayerLastStand>();
                if (soulLink == null) soulLink = operative.GetComponent<PlayerSoulLink>();
                if (energyAmmo == null) energyAmmo = operative.GetComponent<PlayerEnergyAmmo>();
                if (combatEvents == null) combatEvents = operative.GetComponent<PlayerCombatEvents>();
            }
            if (bondMarker == null && partner != null) bondMarker = partner.GetComponent<PartnerBondMarker>();
            BindPartner();
        }

        /// <summary>Points PlayerSoulLink (and through it PlayerEnergyAmmo's near-partner regen) at the scene's partner.</summary>
        public void BindPartner()
        {
            if (soulLink != null && partner != null) soulLink.Partner = partner.transform;
        }

        void OnEnable()
        {
            PlayerLastStand.LastStandTriggered += OnLastStand;
            PlayerCombatEvents.SetMeleeBonusMultiplier(StaggerMeleeBonus);
            if (combatEvents != null) combatEvents.HitLanded += OnHitLanded;
            NarrativeRun.Bond.Changed += OnBondChanged;
            PlayerUpgradeRun.Changed += Apply;
            if (bondSync != null) bondSync.SyncTriggered += OnSync;
            if (partner != null) partner.PartnerKillReward += OnPartnerKill;
        }

        void OnDisable()
        {
            PlayerLastStand.LastStandTriggered -= OnLastStand;
            PlayerCombatEvents.SetMeleeBonusMultiplier(null);
            if (combatEvents != null) combatEvents.HitLanded -= OnHitLanded;
            NarrativeRun.Bond.Changed -= OnBondChanged;
            PlayerUpgradeRun.Changed -= Apply;
            if (bondSync != null) bondSync.SyncTriggered -= OnSync;
            if (partner != null) partner.PartnerKillReward -= OnPartnerKill;
        }

        void Start()
        {
            // A new sector: Last Stand is available again.
            if (lastStand != null) lastStand.ResetLastStand();
            Apply();
        }

        /// <summary>Staggered bosses take x2.5 Melee Blade damage.</summary>
        public static float StaggerMeleeBonus(Health target) =>
            target != null && target.TryGetComponent(out TheBond.Enemies.BossStagger stagger) ? stagger.MeleeDamageMultiplier : 1f;

        void OnLastStand(float seconds)
        {
            PartnerOfflineCount++;
            if (partner != null) partner.SetOffline(seconds);
            PartnerKnockedOffline?.Invoke(seconds);
        }

        static readonly Color ComboGold = new Color32(255, 214, 92, 255);

        /// <summary>Damage numbers shown for player hits, staggered-melee crits among them, and the last floating text.</summary>
        public int DamageNumbersShown { get; private set; }
        public int CritNumbersShown { get; private set; }
        public string LastCombatText { get; private set; }

        /// <summary>A Melee hit on a staggered boss (bonus above x1.5) is a gold crit.</summary>
        public static bool IsStaggerCrit(Health target, PlayerDamageSource source) =>
            source == PlayerDamageSource.Melee && StaggerMeleeBonus(target) > 1.5f;

        // PR #74: every landed player hit floats its damage; the Bond Combo's own 45-damage hit floats as a callout.
        void ShowDamage(Health target, float damage, Vector3 point, PlayerDamageSource source)
        {
            if (target == null || !(damage > 0f)) return;
            Vector3 at = point + Vector3.up * 1.2f;
            if (source == PlayerDamageSource.BondCombo)
            {
                LastCombatText = $"BOND COMBO +{Mathf.RoundToInt(damage)}!";
                FloatingDamageNumbers.ShowCallout(at, LastCombatText, ComboGold);
                return;
            }
            bool crit = IsStaggerCrit(target, source);
            FloatingDamageNumbers.ShowHit(at, damage, crit);
            DamageNumbersShown++;
            if (crit) CritNumbersShown++;
            LastCombatText = Mathf.Max(1, Mathf.RoundToInt(damage)).ToString();
        }

        void OnHitLanded(Health target, float damage, Vector3 point, PlayerDamageSource source)
        {
            ShowDamage(target, damage, point, source);
            if (source == PlayerDamageSource.BondCombo || target == null || target.IsDead) return;
            bool marked = bondMarker != null && bondMarker.ConsumeMark(target);
            bool overcharged = soulLink != null && soulLink.IsSoulOvercharged && target.Domain == DamageDomain.Digital;
            if (!marked && !overcharged) return;
            BondCombos++;
            PlayerCombatEvents.TriggerBondCombo(target, point);
            BondComboFired?.Invoke(target, point);
        }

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
