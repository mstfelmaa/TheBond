using System;
using System.Collections.Generic;
using TheBond.Bond;
using TheBond.Narrative;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>One of the three cards offered on a Sector 01 / 02 clear.</summary>
    public readonly struct UpgradeCard
    {
        public string Title { get; }
        public string Effect { get; }
        public Color Accent { get; }
        /// <summary>The player status it grants as a run upgrade, or null for the partner card.</summary>
        public StatusEffect? PlayerUpgrade { get; }
        public bool IsPartnerUpgrade => !PlayerUpgrade.HasValue;

        public UpgradeCard(string title, string effect, Color accent, StatusEffect? playerUpgrade)
        {
            Title = title;
            Effect = effect;
            Accent = accent;
            PlayerUpgrade = playerUpgrade;
        }
    }

    /// <summary>
    /// State that survives sector loads for one run: the single BondState, the reply and upgrade picked after
    /// each sector, the partner's Neural Overdrive stacks, and whether the next Sector 01 arrival follows a
    /// full-run retry (Docs/NARRATIVE.md). Player run upgrades themselves live in PlayerUpgradeRun.
    /// </summary>
    public static class NarrativeRun
    {
        const int Sectors = 3;
        /// <summary>Partner damage and fire-rate multiplier per Neural Overdrive pick.</summary>
        public const float OverdriveStep = 1.25f;

        static readonly int[] chosen = { -1, -1, -1, -1 };
        static readonly int[] upgradeAfter = { -1, -1, -1, -1 };

        public static readonly IReadOnlyList<UpgradeCard> UpgradeCards = Array.AsReadOnly(new[]
        {
            new UpgradeCard("OVERCLOCKED ROUNDS", "+25% DMG", PlayerStatusPresets.Gold, PlayerStatusPresets.DamageUp25),
            new UpgradeCard("PHASE THRUSTERS", "RAPID DASH", PlayerStatusPresets.Cyan, PlayerStatusPresets.RapidDash),
            new UpgradeCard("NEURAL OVERDRIVE", "PARTNER +25%", new Color(0.3f, 0.93f, 1f), null),
        });

        /// <summary>The run's Bond (0–100, starts at 50).</summary>
        public static BondState Bond { get; } = new BondState();

        /// <summary>True when the next Sector 01 arrival should add NarrativeScript.RetryEntry.</summary>
        public static bool RetryPending { get; private set; }

        /// <summary>How many times Neural Overdrive was picked this run.</summary>
        public static int PartnerOverdrive { get; private set; }

        /// <summary>Partner damage / fire-rate multiplier from Neural Overdrive (1 = none).</summary>
        public static float PartnerOverdriveMultiplier => Mathf.Pow(OverdriveStep, PartnerOverdrive);

        /// <summary>Raised when the partner's run upgrades change.</summary>
        public static event Action PartnerUpgradesChanged;

        /// <summary>Fresh run: Bond back to 50, no replies or upgrades picked, no retry line.</summary>
        public static void ResetRun()
        {
            Bond.Reset();
            for (int i = 0; i < chosen.Length; i++) chosen[i] = -1;
            for (int i = 0; i < upgradeAfter.Length; i++) upgradeAfter[i] = -1;
            RetryPending = false;
            PlayerUpgradeRun.Reset();
            if (PartnerOverdrive != 0)
            {
                PartnerOverdrive = 0;
                PartnerUpgradesChanged?.Invoke();
            }
        }

        /// <summary>Full-run retry: a fresh run whose Sector 01 arrival adds the retry line.</summary>
        public static void BeginRetry()
        {
            ResetRun();
            RetryPending = true;
        }

        /// <summary>Returns and clears the retry flag.</summary>
        public static bool ConsumeRetry()
        {
            bool pending = RetryPending;
            RetryPending = false;
            return pending;
        }

        /// <summary>Index of the reply picked after the sector, or -1.</summary>
        public static int ChosenAfter(int sectorNumber) =>
            sectorNumber >= 1 && sectorNumber <= Sectors ? chosen[sectorNumber] : -1;

        /// <summary>Index of the upgrade card picked after the sector, or -1.</summary>
        public static int UpgradeAfter(int sectorNumber) =>
            sectorNumber >= 1 && sectorNumber <= Sectors ? upgradeAfter[sectorNumber] : -1;

        /// <summary>
        /// Applies the picked reply's BondDelta. Replaying a sector (restart after a clear) replaces the earlier
        /// reply for that sector instead of stacking it, so each choice counts once per run.
        /// </summary>
        public static NarrativeOption Choose(int sectorNumber, int optionIndex)
        {
            NarrativeChoice choice = NarrativeScript.GetChoiceAfter(sectorNumber);
            NarrativeOption option = choice.Options[optionIndex];
            int previous = chosen[sectorNumber];
            if (previous >= 0) Bond.Modify(-choice.Options[previous].BondDelta);
            Bond.Modify(option.BondDelta);
            chosen[sectorNumber] = optionIndex;
            return option;
        }

        /// <summary>
        /// True when a player upgrade card is already held from another sector's pick (the partner card stacks).
        /// </summary>
        public static bool UpgradeOwnedElsewhere(int sectorNumber, int cardIndex)
        {
            if (UpgradeCards[cardIndex].IsPartnerUpgrade) return false;
            for (int s = 1; s <= Sectors; s++)
                if (s != sectorNumber && upgradeAfter[s] == cardIndex) return true;
            return false;
        }

        /// <summary>
        /// Grants the picked card for the sector. A sector replayed after its clear replaces its earlier pick.
        /// Player cards become PlayerUpgradeRun upgrades (through <paramref name="stats"/> when present, so the HUD
        /// updates at once); the partner card adds a Neural Overdrive stack.
        /// </summary>
        public static UpgradeCard ChooseUpgrade(int sectorNumber, int cardIndex, PlayerStats stats)
        {
            int previous = upgradeAfter[sectorNumber];
            if (previous >= 0) Revoke(UpgradeCards[previous], stats);
            UpgradeCard card = UpgradeCards[cardIndex];
            if (card.PlayerUpgrade.HasValue)
            {
                if (stats != null) stats.AddStatus(card.PlayerUpgrade.Value, runUpgrade: true);
                else PlayerUpgradeRun.Add(card.PlayerUpgrade.Value);
            }
            else
            {
                PartnerOverdrive++;
                PartnerUpgradesChanged?.Invoke();
            }
            upgradeAfter[sectorNumber] = cardIndex;
            return card;
        }

        static void Revoke(UpgradeCard card, PlayerStats stats)
        {
            if (card.PlayerUpgrade.HasValue)
            {
                string id = card.PlayerUpgrade.Value.Id;
                if (stats != null) stats.RemoveStatus(id);
                else PlayerUpgradeRun.Remove(id);
            }
            else if (PartnerOverdrive > 0)
            {
                PartnerOverdrive--;
                PartnerUpgradesChanged?.Invoke();
            }
        }

        // Statics survive play sessions when domain reload is off; start every session as a fresh run.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            PartnerUpgradesChanged = null;
            ResetRun();
        }
    }
}
