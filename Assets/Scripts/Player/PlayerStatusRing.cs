using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Tints the LocatorRing by status: a brighter golden-cyan pulse when buffed, a flickering magenta/red
    /// pulse when debuffed (debuffs win). Neutral leaves the ring's own material untouched.
    /// Uses a MaterialPropertyBlock, so the shared ring material is never modified.
    /// </summary>
    public class PlayerStatusRing : MonoBehaviour
    {
        public enum RingMode { Neutral, Buffed, Debuffed }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private PlayerStats stats;
        [SerializeField] private Renderer ring;
        [Header("Buffed (HDR)")]
        [SerializeField, ColorUsage(false, true)] private Color buffA = new Color(3.2f, 2.4f, 0.7f, 1f);   // gold
        [SerializeField, ColorUsage(false, true)] private Color buffB = new Color(0.9f, 2.9f, 3.4f, 1f);   // cyan
        [SerializeField, Min(0.1f)] private float buffPulseHz = 1.6f;
        [Header("Debuffed (HDR)")]
        [SerializeField, ColorUsage(false, true)] private Color debuffA = new Color(3.0f, 0.35f, 2.2f, 1f); // magenta
        [SerializeField, ColorUsage(false, true)] private Color debuffB = new Color(3.2f, 0.25f, 0.3f, 1f); // red
        [SerializeField, Min(0.1f)] private float debuffFlickerHz = 9f;
        [Tooltip("Extra ring width while a status is active (multiplier).")]
        [SerializeField, Min(1f)] private float activeWidthScale = 1.35f;

        private MaterialPropertyBlock block;
        private LineRenderer line;
        private float baseWidth;

        public RingMode Mode { get; private set; } = RingMode.Neutral;
        public Color CurrentTint { get; private set; }

        private void Awake()
        {
            if (stats == null) stats = GetComponentInParent<PlayerStats>();
            block = new MaterialPropertyBlock();
            line = ring as LineRenderer;
            if (line != null) baseWidth = line.widthMultiplier;
        }

        private void OnDisable() => SetNeutral();

        private void LateUpdate()
        {
            if (ring == null) return;
            RingMode mode = stats == null ? RingMode.Neutral : stats.HasDebuff ? RingMode.Debuffed : stats.HasBuff ? RingMode.Buffed : RingMode.Neutral;
            if (mode == RingMode.Neutral)
            {
                if (Mode != RingMode.Neutral) SetNeutral();
                return;
            }

            float t = Time.time;
            Color c;
            if (mode == RingMode.Buffed)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(t * buffPulseHz * Mathf.PI * 2f);
                c = Color.Lerp(buffA, buffB, k);
            }
            else
            {
                // jittery flicker: two detuned waves plus noise, never fully dark
                float k = Mathf.PerlinNoise(t * debuffFlickerHz, 3.7f);
                float pulse = 0.65f + 0.35f * Mathf.Sin(t * debuffFlickerHz * 0.5f * Mathf.PI * 2f);
                c = Color.Lerp(debuffA, debuffB, k) * pulse;
                c.a = 1f;
            }

            Mode = mode;
            CurrentTint = c;
            block.Clear();
            block.SetColor(BaseColorId, c);
            ring.SetPropertyBlock(block);
            if (line != null) line.widthMultiplier = baseWidth * activeWidthScale;
        }

        private void SetNeutral()
        {
            Mode = RingMode.Neutral;
            CurrentTint = Color.clear;
            if (ring != null) ring.SetPropertyBlock(null);
            if (line != null && baseWidth > 0f) line.widthMultiplier = baseWidth;
        }
    }
}
