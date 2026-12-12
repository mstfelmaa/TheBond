using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Ground telegraph for incoming attacks: a circle (or a line) drawn with a LineRenderer that pulses and
    /// fills while <see cref="Progress01"/> runs from 0 to 1 over the telegraph time, then removes itself.
    /// Circle: an outer ring plus an inner ring that grows to the full radius. Line: a strip whose width grows.
    /// </summary>
    public class TelegraphMarker : MonoBehaviour
    {
        const int Segments = 48;

        LineRenderer _outer, _inner;
        float _start, _duration, _radius, _width;
        Color _color;
        bool _isLine;
        Vector3 _lineEnd;

        public float Progress01 => Mathf.Clamp01((Time.time - _start) / _duration);
        public float Radius => _radius;
        public bool IsLine => _isLine;

        /// <summary>Circle telegraph on the ground at <paramref name="center"/>.</summary>
        public static TelegraphMarker Circle(Vector3 center, float radius, float duration, Color color, Material material)
        {
            var m = Create("FX_Telegraph_Circle", new Vector3(center.x, center.y + 0.06f, center.z), duration, color, material);
            m._radius = Mathf.Max(0.1f, radius);
            m._outer = m.MakeLine("Outer", material, true, Segments);
            m._inner = m.MakeLine("Inner", material, true, Segments);
            m.Apply();
            return m;
        }

        /// <summary>Line telegraph from <paramref name="from"/> to <paramref name="to"/> (ground height), full width <paramref name="width"/>.</summary>
        public static TelegraphMarker Line(Vector3 from, Vector3 to, float width, float duration, Color color, Material material)
        {
            from.y = to.y = Mathf.Min(from.y, to.y) + 0.06f;
            var m = Create("FX_Telegraph_Line", from, duration, color, material);
            m._isLine = true;
            m._width = Mathf.Max(0.05f, width);
            m._lineEnd = to - from;
            m._outer = m.MakeLine("Outer", material, false, 2);
            m._inner = m.MakeLine("Inner", material, false, 2);
            m.Apply();
            return m;
        }

        static TelegraphMarker Create(string name, Vector3 at, float duration, Color color, Material material)
        {
            var go = new GameObject(name);
            go.transform.position = at;
            var m = go.AddComponent<TelegraphMarker>();
            m._start = Time.time;
            m._duration = Mathf.Max(0.05f, duration);
            m._color = color;
            return m;
        }

        LineRenderer MakeLine(string name, Material material, bool loop, int count)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = material;
            l.loop = loop;
            l.useWorldSpace = false;
            l.positionCount = count;
            l.numCapVertices = 0;
            l.alignment = LineAlignment.TransformZ;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // lie flat on the floor
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            return l;
        }

        void Update()
        {
            if (Time.time - _start >= _duration) { Destroy(gameObject); return; }
            Apply();
        }

        void Apply()
        {
            float t = Progress01;
            float pulse = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * Mathf.Lerp(6f, 22f, t)));
            Color c = _color; c.a = Mathf.Clamp01(_color.a * pulse);
            Color ci = _color; ci.a = Mathf.Clamp01(_color.a * 0.55f);
            _outer.startColor = _outer.endColor = c;
            _inner.startColor = _inner.endColor = ci;

            if (_isLine)
            {
                // The flat child is rotated 90 deg on X, so local (x, y) maps to world (x, z).
                Vector3 end = new Vector3(_lineEnd.x, _lineEnd.z, 0f);
                _outer.SetPosition(0, Vector3.zero); _outer.SetPosition(1, end);
                _inner.SetPosition(0, Vector3.zero); _inner.SetPosition(1, end);
                _outer.widthMultiplier = _width * 0.25f;
                _inner.widthMultiplier = _width * Mathf.Lerp(0.15f, 1f, t);
                return;
            }

            SetCircle(_outer, _radius);
            SetCircle(_inner, Mathf.Lerp(0.15f, _radius, t));
            _outer.widthMultiplier = 0.12f;
            _inner.widthMultiplier = Mathf.Lerp(0.05f, 0.22f, t);
        }

        static void SetCircle(LineRenderer l, float r)
        {
            for (int i = 0; i < Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                l.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
            }
        }
    }
}
