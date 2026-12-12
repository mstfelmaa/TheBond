using System;
using TheBond.Narrative;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Managers
{
    /// <summary>
    /// Optional walk-by memory fragment. Walking close, or pressing E nearby, plays its line once on the HUD's comms
    /// banner (play never pauses). The text comes from CampaignScript.GetMemory(sector, index), so Narrative can
    /// replace it in one place.
    /// </summary>
    public class MemoryNode : MonoBehaviour
    {
        [SerializeField] Transform player;
        [SerializeField, Range(1, CampaignScript.SectorCount)] int sectorNumber = 1;
        [SerializeField, Min(0)] int index;
        [SerializeField, Min(0.5f)] float walkByRadius = 1.6f;
        [SerializeField, Min(0.5f)] float interactRadius = 2.8f;
        [SerializeField] Light glow;

        public bool IsRead { get; private set; }
        /// <summary>True while the Operative is inside the E-interact radius (drives the HUD prompt).</summary>
        public bool PlayerInRange { get; private set; }
        public int SectorNumber => sectorNumber;
        public int Index => index;
        public NarrativeLine Line => CampaignScript.GetMemory(sectorNumber, index);

        /// <summary>Raised once, when the memory is read.</summary>
        public event Action<MemoryNode> Read;

        public void Configure(Transform playerTransform, int sector, int memoryIndex, Light light)
        {
            player = playerTransform;
            sectorNumber = sector;
            index = memoryIndex;
            glow = light;
        }

        void Update()
        {
            if (IsRead || player == null) return;
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            float distance = d.magnitude;
            PlayerInRange = distance <= interactRadius;
            Keyboard keyboard = Keyboard.current;
            if (distance <= walkByRadius || (distance <= interactRadius && keyboard != null && keyboard.eKey.wasPressedThisFrame))
                Trigger();
            else if (glow != null)
                glow.intensity = 1.6f + 0.8f * Mathf.Sin(Time.time * 3f);
        }

        /// <summary>Reads the memory (same as walking up to it).</summary>
        public void Trigger()
        {
            if (IsRead) return;
            IsRead = true;
            PlayerInRange = false;
            if (glow != null) glow.intensity = 0.4f;
            Read?.Invoke(this);
        }
    }
}
