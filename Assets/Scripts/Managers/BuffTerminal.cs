using System;
using System.Collections.Generic;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Managers
{
    /// <summary>
    /// A mid-corridor buff terminal (ENV_BuffTerminal_1x2). Dark until its zone is cleared; then it lights up and
    /// offers three random catalog upgrades below their max tier (new cards at Lv.1, owned ones as the next Lv.2 / Lv.3
    /// upgrade; Lv.3 cards leave the pool). Walking up to it, or pressing E nearby,
    /// raises OpenRequested (ArenaHud shows the card picker). One pick per terminal: the run's first pick is free, every
    /// later one costs <see cref="PickCost"/> RAM, and <see cref="Reroll"/> swaps the offer for three fresh unowned cards
    /// for <see cref="RerollCost"/> RAM.
    /// </summary>
    public class BuffTerminal : MonoBehaviour
    {
        public const int OfferSize = 3;
        /// <summary>RAM for every card pick after the run's first (which is free), and for one reroll.</summary>
        public const int PickCost = 25, RerollCost = 20;

        static int runPicks;
        /// <summary>Cards installed from terminals this run (reset with the run).</summary>
        public static int RunPicks => runPicks;
        /// <summary>RAM the next pick costs: 0 for the run's first, then <see cref="PickCost"/>.</summary>
        public static int NextPickCost => runPicks == 0 ? 0 : PickCost;
        public static void ResetRunPicks() => runPicks = 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() => runPicks = 0;

        [SerializeField] Transform player;
        [SerializeField, Min(0.5f)] float autoOpenRadius = 2f;
        [SerializeField, Min(0.5f)] float interactRadius = 3.2f;
        [Tooltip("Screen and trim renderers lit only while the terminal is ready.")]
        [SerializeField] Renderer[] readyRenderers = Array.Empty<Renderer>();
        [SerializeField] Light readyLight;

        readonly List<StatusEffect> offer = new List<StatusEffect>();
        bool wasInside;

        public bool IsActive { get; private set; }
        public bool IsUsed { get; private set; }
        public bool IsReady => IsActive && !IsUsed;
        /// <summary>The upgrades offered (rolled on activation).</summary>
        public IReadOnlyList<StatusEffect> Offer => offer;

        /// <summary>Raised when the player walks up to (or presses E at) a ready terminal.</summary>
        public event Action<BuffTerminal> OpenRequested;
        /// <summary>Raised after a reroll replaces the offer.</summary>
        public event Action<BuffTerminal> OfferChanged;
        /// <summary>Raised after a card is installed.</summary>
        public event Action<BuffTerminal, StatusEffect> Installed;

        public void Configure(Transform playerTransform, Renderer[] renderers, Light light)
        {
            player = playerTransform;
            readyRenderers = renderers;
            readyLight = light;
        }

        void Awake() => SetLit(false);

        /// <summary>Turns the terminal on and rolls its offer.</summary>
        public void Activate()
        {
            if (IsActive) return;
            IsActive = true;
            RollOffer();
            SetLit(true);
            wasInside = false;
        }

        void RollOffer()
        {
            var previous = new List<StatusEffect>(offer);
            offer.Clear();
            var fresh = new List<StatusEffect>();
            var repeat = new List<StatusEffect>();
            foreach (StatusEffect e in PlayerStatusPresets.Catalog)
            {
                if (!Offerable(e.Id)) continue;
                if (previous.Exists(p => p.Id == e.Id)) repeat.Add(e);
                else fresh.Add(e);
            }
            // Cards not on the last offer first; only a nearly exhausted catalog repeats one.
            foreach (List<StatusEffect> pool in new[] { fresh, repeat })
                while (offer.Count < OfferSize && pool.Count > 0)
                {
                    int pick = UnityEngine.Random.Range(0, pool.Count);
                    offer.Add(pool[pick]);
                    pool.RemoveAt(pick);
                }
        }

        /// <summary>A card can be offered while it is below the max tier (unowned → Lv.1, Lv.1 → Lv.2, Lv.2 → Lv.3).
        /// Before CORE's tiers exist a second pick could not level anything, so owned cards stay out of the pool then.</summary>
        public static bool Offerable(string id) =>
            UpgradeLevels.UsingCoreLevels ? UpgradeLevels.LevelOf(id) < UpgradeLevels.MaxLevel : !PlayerUpgradeRun.Contains(id);

        /// <summary>True when a reroll can run now: ready, enough RAM, and offerable cards beyond the current offer.</summary>
        public bool CanReroll => IsReady && RunEconomy.RunRam >= RerollCost && FreshCardCount > 0;

        int FreshCardCount
        {
            get
            {
                int n = 0;
                foreach (StatusEffect e in PlayerStatusPresets.Catalog)
                    if (Offerable(e.Id) && !offer.Exists(p => p.Id == e.Id)) n++;
                return n;
            }
        }

        /// <summary>Spends <see cref="RerollCost"/> RAM and rolls three fresh unowned cards. False (nothing spent) if it cannot.</summary>
        public bool Reroll()
        {
            if (!IsReady || FreshCardCount == 0 || !RunEconomy.TrySpendRam(RerollCost)) return false;
            RollOffer();
            OfferChanged?.Invoke(this);
            return true;
        }

        void Update()
        {
            if (!IsReady || player == null) return;
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            float distance = d.magnitude;
            bool inside = distance <= autoOpenRadius;
            if (inside && !wasInside) RequestOpen();
            wasInside = inside;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame && distance <= interactRadius) RequestOpen();
        }

        /// <summary>Asks the HUD to show the picker (same as walking up / pressing E).</summary>
        public void RequestOpen()
        {
            if (IsReady && offer.Count > 0) OpenRequested?.Invoke(this);
        }

        /// <summary>Installs offered card <paramref name="index"/> as a run upgrade, paying <see cref="NextPickCost"/> RAM.
        /// Returns false (nothing spent) if it cannot.</summary>
        public bool Install(int index, PlayerStats stats)
        {
            if (!IsReady || index < 0 || index >= offer.Count) return false;
            if (!RunEconomy.TrySpendRam(NextPickCost)) return false;
            runPicks++;
            StatusEffect card = offer[index];
            if (stats != null) stats.AddStatus(card, runUpgrade: true);
            else PlayerUpgradeRun.Add(card);
            IsUsed = true;
            SetLit(false);
            Installed?.Invoke(this, card);
            return true;
        }

        void SetLit(bool lit)
        {
            foreach (Renderer r in readyRenderers) if (r != null) r.enabled = lit;
            if (readyLight != null) readyLight.enabled = lit;
        }
    }
}
