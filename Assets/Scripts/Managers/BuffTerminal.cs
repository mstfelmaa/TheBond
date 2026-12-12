using System;
using System.Collections.Generic;
using TheBond.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Managers
{
    /// <summary>
    /// A mid-corridor buff terminal (ENV_BuffTerminal_1x2). Dark until its zone is cleared; then it lights up and
    /// offers three random catalog upgrades the run does not own yet. Walking up to it, or pressing E nearby,
    /// raises OpenRequested (ArenaHud shows the card picker). One pick per terminal.
    /// </summary>
    public class BuffTerminal : MonoBehaviour
    {
        public const int OfferSize = 3;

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
            offer.Clear();
            var pool = new List<StatusEffect>();
            foreach (StatusEffect e in PlayerStatusPresets.Catalog)
                if (!PlayerUpgradeRun.Contains(e.Id)) pool.Add(e);
            for (int i = 0; i < OfferSize && pool.Count > 0; i++)
            {
                int pick = UnityEngine.Random.Range(0, pool.Count);
                offer.Add(pool[pick]);
                pool.RemoveAt(pick);
            }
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

        /// <summary>Installs offered card <paramref name="index"/> as a run upgrade. Returns false if it cannot.</summary>
        public bool Install(int index, PlayerStats stats)
        {
            if (!IsReady || index < 0 || index >= offer.Count) return false;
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
