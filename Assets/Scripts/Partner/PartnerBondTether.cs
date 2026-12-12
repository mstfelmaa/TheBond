using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// A thin luminous tether between the operative and the partner's core, showing the Bond at a
    /// glance. It sags and ripples gently, thins as the two drift apart, and changes with the Bond
    /// tier set through <see cref="SetBondTier"/>: High (&gt;= 70) a bright warm-cyan pulse, Balanced a
    /// calm cyan line, Low (&lt;= 35) a thin, dim, flickering thread. Visual only.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class PartnerBondTether : MonoBehaviour
    {
        public enum Tier { Low, Balanced, High }

        public const int HighThreshold = 70;
        public const int LowThreshold = 35;

        [Tooltip("The operative end. Empty = the PartnerFollower's follow target.")]
        [SerializeField] Transform operative;
        [Tooltip("The partner end (the SurrealCore 'Core'). Empty = this partner root.")]
        [SerializeField] Transform partnerCore;
        [SerializeField] PartnerFollower follower;
        [SerializeField] Vector3 operativeOffset = new Vector3(0f, 1.1f, 0f);
        [SerializeField, Range(3, 32)] int points = 14;
        [SerializeField, Min(0f)] float sag = 0.25f;
        [SerializeField, Min(0f)] float ripple = 0.05f;
        [Tooltip("At this distance the tether is at its thinnest.")]
        [SerializeField, Min(0.5f)] float stretchDistance = 8f;

        [Header("Tier looks")]
        [SerializeField] Color highColor = new Color(0.75f, 1f, 0.92f, 0.95f);
        [SerializeField] Color balancedColor = new Color(0.3f, 0.95f, 1f, 0.6f);
        [SerializeField] Color lowColor = new Color(0.35f, 0.55f, 0.75f, 0.35f);
        [SerializeField, Min(0f)] float highWidth = 0.09f;
        [SerializeField, Min(0f)] float balancedWidth = 0.05f;
        [SerializeField, Min(0f)] float lowWidth = 0.022f;

        LineRenderer _line;
        int _bondValue = 50;

        public Tier CurrentTier { get; private set; } = Tier.Balanced;
        public int BondValue => _bondValue;
        public float CurrentWidth { get; private set; }
        public float CurrentAlpha { get; private set; }

        /// <summary>True while the partner is offline: the tether is drawn faint and thin.</summary>
        public bool IsDimmed { get; private set; }
        public void SetDimmed(bool dimmed) => IsDimmed = dimmed;

        public static Tier TierFor(int bondValue) =>
            bondValue >= HighThreshold ? Tier.High : bondValue <= LowThreshold ? Tier.Low : Tier.Balanced;

        /// <summary>Feeds the run's Bond value (0..100); the tether picks its tier from it.</summary>
        public void SetBondTier(int bondValue)
        {
            _bondValue = Mathf.Clamp(bondValue, 0, 100);
            CurrentTier = TierFor(_bondValue);
        }

        public void SetOperative(Transform target) => operative = target;

        void Awake()
        {
            _line = GetComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = points;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            if (follower == null) follower = GetComponentInParent<PartnerFollower>();
        }

        Transform Operative => operative != null ? operative : follower != null ? follower.FollowTarget : null;

        void LateUpdate()
        {
            Transform op = Operative;
            Transform end = partnerCore != null ? partnerCore : transform;
            if (op == null || !op.gameObject.activeInHierarchy)
            {
                _line.enabled = false;
                return;
            }
            _line.enabled = true;
            if (_line.positionCount != points) _line.positionCount = points;

            Vector3 a = op.position + operativeOffset;
            Vector3 b = end.position;
            float distance = Vector3.Distance(a, b);
            float stretch = Mathf.Clamp01(distance / stretchDistance);
            float time = Time.time;

            Color color; float width; float rippleScale;
            switch (CurrentTier)
            {
                case Tier.High:
                    float pulse = 0.5f + 0.5f * Mathf.Sin(time * 6f);
                    color = Color.Lerp(balancedColor, highColor, 0.5f + 0.5f * pulse);
                    width = highWidth * (0.85f + 0.3f * pulse);
                    rippleScale = 1f;
                    break;
                case Tier.Low:
                    float flicker = Mathf.PerlinNoise(time * 9f, 0.37f) > 0.45f ? 1f : 0.25f;
                    color = lowColor; color.a *= flicker;
                    width = lowWidth;
                    rippleScale = 2.2f;
                    break;
                default:
                    color = balancedColor;
                    width = balancedWidth;
                    rippleScale = 0.6f;
                    break;
            }
            width *= Mathf.Lerp(1f, 0.45f, stretch); // thins as they drift apart
            if (IsDimmed)
            {
                float flick = Mathf.PerlinNoise(time * 7f, 0.71f) > 0.6f ? 0.5f : 0.15f;
                color = new Color(color.r * 0.4f, color.g * 0.45f, color.b * 0.55f, color.a * flick);
                width *= 0.35f;
            }
            CurrentWidth = width;
            CurrentAlpha = color.a;

            Vector3 side = Vector3.Cross(b - a, Vector3.up).normalized;
            for (int i = 0; i < points; i++)
            {
                float u = i / (float)(points - 1);
                Vector3 p = Vector3.Lerp(a, b, u);
                float arc = 4f * u * (1f - u);
                p.y -= sag * arc * (0.5f + 0.5f * stretch);
                p += side * (ripple * rippleScale * arc * Mathf.Sin(time * 5f + u * 9f));
                _line.SetPosition(i, p);
            }
            _line.widthMultiplier = width;
            _line.startColor = color;
            _line.endColor = new Color(color.r, color.g, color.b, color.a * 0.8f);
        }
    }
}
