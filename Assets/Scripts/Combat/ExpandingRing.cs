using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// A flat glowing ring on the floor that grows from a small radius to <see cref="MaxRadius"/> and
    /// fades out, then removes itself. Used for the partner's Resonance Surge and the disruptor's pulse.
    /// Purely visual; gameplay effects are applied by the caller.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class ExpandingRing : MonoBehaviour
    {
        const int Segments = 56;

        LineRenderer _line;
        float _start;
        float _duration = 0.45f;
        float _width = 0.25f;
        Color _color = Color.cyan;

        public float MaxRadius { get; private set; } = 4f;
        public float CurrentRadius { get; private set; }

        /// <summary>Spawns a ring at <paramref name="position"/> (ground height + lift).</summary>
        public static ExpandingRing Spawn(Vector3 position, float maxRadius, float duration, Color color, float width, Material material)
        {
            var go = new GameObject("FX_ExpandingRing");
            go.transform.position = new Vector3(position.x, position.y + 0.08f, position.z);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.loop = true;
            line.useWorldSpace = false;
            line.positionCount = Segments;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 0;
            var ring = go.AddComponent<ExpandingRing>();
            ring.MaxRadius = Mathf.Max(0.1f, maxRadius);
            ring._duration = Mathf.Max(0.05f, duration);
            ring._color = color;
            ring._width = width;
            ring.Apply(0f);
            return ring;
        }

        void Awake()
        {
            _line = GetComponent<LineRenderer>();
            _start = Time.time;
        }

        void Update()
        {
            float t = (Time.time - _start) / _duration;
            if (t >= 1f) { Destroy(gameObject); return; }
            Apply(t);
        }

        void Apply(float t)
        {
            if (_line == null) _line = GetComponent<LineRenderer>();
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);
            CurrentRadius = Mathf.Lerp(0.2f, MaxRadius, eased);
            for (int i = 0; i < Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                _line.SetPosition(i, new Vector3(Mathf.Cos(a) * CurrentRadius, 0f, Mathf.Sin(a) * CurrentRadius));
            }
            Color c = _color;
            c.a *= 1f - t;
            _line.startColor = c;
            _line.endColor = c;
            _line.widthMultiplier = _width * Mathf.Lerp(1.4f, 0.4f, t);
        }
    }
}
