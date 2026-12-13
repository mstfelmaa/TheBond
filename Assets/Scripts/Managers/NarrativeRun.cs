using TheBond.Bond;
using TheBond.Narrative;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// State that survives sector loads for one run: the single BondState, the reply picked after each sector,
    /// and whether the next Sector 01 arrival follows a full-run retry (Docs/NARRATIVE.md). Run upgrades picked at
    /// buff terminals live in PlayerUpgradeRun.
    /// </summary>
    public static class NarrativeRun
    {
        const int Sectors = CampaignScript.SectorCount;

        static readonly int[] chosen = { -1, -1, -1, -1, -1, -1 };

        /// <summary>The run's Bond (0–100, starts at 50).</summary>
        public static BondState Bond { get; } = new BondState();

        /// <summary>True when the next Sector 01 arrival should add NarrativeScript.RetryEntry.</summary>
        public static bool RetryPending { get; private set; }

        /// <summary>The operative's HP carried into the next sector (her HP at the exit plus the sector recovery,
        /// capped at max). Null on a fresh run: the first sector, a full-run retry and the title screen start at full HP.</summary>
        public static float? SavedOperativeHealth { get; set; }

        /// <summary>Fresh run: Bond back to 50, no replies picked, no run upgrades, no RAM, no retry line.</summary>
        public static void ResetRun()
        {
            Bond.Reset();
            for (int i = 0; i < chosen.Length; i++) chosen[i] = -1;
            RetryPending = false;
            PlayerUpgradeRun.Reset();
            RunEconomy.ResetRun();
            RunLoot.ResetRunTotals();
            BuffTerminal.ResetRunPicks();
            SavedOperativeHealth = null;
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

        /// <summary>
        /// Applies the picked reply's BondDelta. Replaying a sector (restart after a clear) replaces the earlier
        /// reply for that sector instead of stacking it, so each choice counts once per run.
        /// </summary>
        public static NarrativeOption Choose(int sectorNumber, int optionIndex)
        {
            NarrativeChoice choice = CampaignScript.GetChoiceAfter(sectorNumber);
            NarrativeOption option = choice.Options[optionIndex];
            int previous = chosen[sectorNumber];
            if (previous >= 0) Bond.Modify(-choice.Options[previous].BondDelta);
            Bond.Modify(option.BondDelta);
            chosen[sectorNumber] = optionIndex;
            return option;
        }

        // Statics survive play sessions when domain reload is off; start every session as a fresh run.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => ResetRun();
    }
}
