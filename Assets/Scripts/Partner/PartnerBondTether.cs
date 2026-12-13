using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// A soft, cloudy energy flow between the operative and the partner's core, showing the Bond at a glance.
    /// It is drawn as several translucent, low-alpha ribbons (a core strand plus wider misty strands, every one
    /// fading to nothing at both ends, no HDR bloom) with faint drifting motes flowing from the operative to the
    /// partner. It sags and drifts gently, thins as the two move apart, and is tinted by the Bond tier set through
    /// <see cref="SetBondTier"/>: High (&gt;= 70) a warm cyan-white glow, Balanced a calm cyan haze, Low (&lt;= 35)
    /// a thin, cold, faltering wisp. Visual only. The extra strands and the mote system are built at runtime
    /// with the core LineRenderer's material, so it must be a transparent (alpha-blended) particle material.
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
        [SerializeField, Range(3, 32)] int points = 18;
        [SerializeField, Min(0f)] float sag = 0.25f;
        [SerializeField, Min(0f)] float ripple = 0.08f;
        [Tooltip("At this distance the tether is at its thinnest.")]
        [SerializeField, Min(0.5f)] float stretchDistance = 8f;

        [Header("Tier looks (alpha = peak opacity of the core strand, 0.14 to 0.32)")]
        [SerializeField] Color highColor = new Color(0.72f, 1f, 0.94f, 0.32f);
        [SerializeField] Color balancedColor = new Color(0.42f, 0.9f, 1f, 0.24f);
        [SerializeField] Color lowColor = new Color(0.45f, 0.6f, 0.8f, 0.16f);
        [SerializeField, Min(0f)] float highWidth = 0.16f;
        [SerializeField, Min(0f)] float balancedWidth = 0.11f;
        [SerializeField, Min(0f)] float lowWidth = 0.06f;

        [Header("Mist")]
        [Tooltip("Extra wide, fainter strands drifting around the core strand.")]
        [SerializeField, Range(0, 4)] int mistStrands = 2;
        [SerializeField, Min(1f)] float mistWidthScale = 3f;
        [SerializeField, Range(0f, 1f)] float mistAlphaScale = 0.6f;
        [SerializeField, Min(0f)] float mistDrift = 0.12f;
        [Tooltip("Drifting motes emitted along the tether per second (per metre of tether, at Balanced).")]
        [SerializeField, Min(0f)] float motesPerMetre = 3f;
        [SerializeField, Min(0f)] float moteFlowSpeed = 0.9f;

        LineRenderer _line;
        LineRenderer[] _mist;
        ParticleSystem _motes;
        Vector3[] _curve;
        float _moteBudget;
        Material _ribbonMat, _moteMat;
        static Texture2D s_ribbonTex, s_moteTex;
        int _bondValue = 50;

        public Tier CurrentTier { get; private set; } = Tier.Balanced;
        public int BondValue => _bondValue;
        public float CurrentWidth { get; private set; }
        /// <summary>Peak opacity of the core strand this frame (its ends always fade to 0).</summary>
        public float CurrentAlpha { get; private set; }
        /// <summary>Strands drawn (core + mist).</summary>
        public int StrandCount => 1 + (_mist != null ? _mist.Length : 0);
        public ParticleSystem Motes => _motes;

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
            Setup(_line, points);
            if (follower == null) follower = GetComponentInParent<PartnerFollower>();
            _curve = new Vector3[points];
            BuildMist();
        }

        static void Setup(LineRenderer line, int count)
        {
            line.useWorldSpace = true;
            line.positionCount = count;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 4;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            // Soft body: thin at the ends, fuller in the middle.
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.35f));
        }

        void OnDestroy()
        {
            if (_ribbonMat != null) Destroy(_ribbonMat);
            if (_moteMat != null) Destroy(_moteMat);
        }

        /// <summary>Soft procedural textures: ribbons fade across their width, motes are round soft puffs.</summary>
        static Texture2D SoftTexture(bool radial)
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = radial ? "TetherMote" : "TetherRibbon" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = (y + 0.5f) / n * 2f - 1f, u = (x + 0.5f) / n * 2f - 1f;
                float d = radial ? Mathf.Sqrt(u * u + v * v) : Mathf.Abs(v);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a); // smoothstep falloff
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static Material Textured(Material src, Texture2D tex)
        {
            var m = new Material(src) { name = src.name + " (tether)" };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            return m;
        }

        void BuildMist()
        {
            Material src = _line.sharedMaterial;
            Material mat = src;
            if (src != null)
            {
                if (s_ribbonTex == null) s_ribbonTex = SoftTexture(false);
                if (s_moteTex == null) s_moteTex = SoftTexture(true);
                _ribbonMat = Textured(src, s_ribbonTex);
                _moteMat = Textured(src, s_moteTex);
                _line.sharedMaterial = _ribbonMat;
                mat = _ribbonMat;
            }
            _mist = new LineRenderer[mistStrands];
            for (int i = 0; i < mistStrands; i++)
            {
                var go = new GameObject("MistStrand_" + i);
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<LineRenderer>();
                l.sharedMaterial = mat;
                Setup(l, points);
                l.enabled = false;
                _mist[i] = l;
            }
            if (_moteMat == null) return;

            var mgo = new GameObject("MistMotes");
            mgo.transform.SetParent(transform, false);
            _motes = mgo.AddComponent<ParticleSystem>();
            _motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _motes.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.maxParticles = 120;
            var emission = _motes.emission;
            emission.enabled = false; // emitted by hand along the curve
            var shape = _motes.shape;
            shape.enabled = false;
            var col = _motes.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = _motes.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.4f)));
            var noise = _motes.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.4f;
            var r = mgo.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _moteMat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            _motes.Play();
        }

        Transform Operative => operative != null ? operative : follower != null ? follower.FollowTarget : null;

        void LateUpdate()
        {
            Transform op = Operative;
            Transform end = partnerCore != null ? partnerCore : transform;
            if (op == null || !op.gameObject.activeInHierarchy)
            {
                _line.enabled = false;
                if (_mist != null) foreach (LineRenderer m in _mist) m.enabled = false;
                return;
            }
            _line.enabled = true;
            if (_line.positionCount != points) _line.positionCount = points;
            if (_curve == null || _curve.Length != points) _curve = new Vector3[points];

            Vector3 a = op.position + operativeOffset;
            Vector3 b = end.position;
            float distance = Vector3.Distance(a, b);
            float stretch = Mathf.Clamp01(distance / stretchDistance);
            float time = Time.time;

            Color color; float width; float rippleScale; float moteRate;
            switch (CurrentTier)
            {
                case Tier.High:
                    float pulse = 0.5f + 0.5f * Mathf.Sin(time * 2.2f); // slow breathing, no strobe
                    color = Color.Lerp(balancedColor, highColor, 0.55f + 0.45f * pulse);
                    color.a = Mathf.Lerp(highColor.a * 0.85f, highColor.a, pulse);
                    width = highWidth * (0.9f + 0.2f * pulse);
                    rippleScale = 1f;
                    moteRate = 1.5f;
                    break;
                case Tier.Low:
                    float falter = Mathf.PerlinNoise(time * 2.5f, 0.37f); // a soft fade in and out, not a hard flicker
                    color = lowColor; color.a *= Mathf.Lerp(0.88f, 1.1f, falter);
                    width = lowWidth;
                    rippleScale = 1.8f;
                    moteRate = 0.4f;
                    break;
                default:
                    color = balancedColor;
                    width = balancedWidth;
                    rippleScale = 0.7f;
                    moteRate = 1f;
                    break;
            }
            width *= Mathf.Lerp(1f, 0.45f, stretch); // thins as they drift apart
            if (IsDimmed)
            {
                float flick = Mathf.PerlinNoise(time * 7f, 0.71f) > 0.6f ? 0.5f : 0.2f;
                color = new Color(color.r * 0.5f, color.g * 0.55f, color.b * 0.65f, color.a * flick);
                width *= 0.35f;
                moteRate *= 0.15f;
            }
            color.r = Mathf.Clamp01(color.r); color.g = Mathf.Clamp01(color.g); color.b = Mathf.Clamp01(color.b);
            color.a = Mathf.Clamp01(color.a);
            CurrentWidth = width;
            CurrentAlpha = color.a;

            Vector3 side = Vector3.Cross(b - a, Vector3.up);
            side = side.sqrMagnitude > 0.0001f ? side.normalized : Vector3.right;
            for (int i = 0; i < points; i++)
            {
                float u = i / (float)(points - 1);
                Vector3 p = Vector3.Lerp(a, b, u);
                float arc = 4f * u * (1f - u);
                p.y -= sag * arc * (0.5f + 0.5f * stretch);
                p += side * (ripple * rippleScale * arc * Mathf.Sin(time * 2.6f + u * 7f));
                _curve[i] = p;
                _line.SetPosition(i, p);
            }
            _line.widthMultiplier = width;
            _line.colorGradient = Faded(color, 1f);

            DrawMist(side, color, width, time);
            EmitMotes(color, distance, moteRate);
        }

        /// <summary>A gradient of <paramref name="c"/> whose alpha fades to 0 at both endpoints.</summary>
        static Gradient Faded(Color c, float alphaScale)
        {
            var g = new Gradient();
            float a = c.a * alphaScale;
            var rgb = new Color(c.r, c.g, c.b);
            g.SetKeys(new[] { new GradientColorKey(rgb, 0f), new GradientColorKey(rgb, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(a * 0.85f, 0.18f), new GradientAlphaKey(a, 0.5f),
                              new GradientAlphaKey(a * 0.85f, 0.82f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        void DrawMist(Vector3 side, Color color, float width, float time)
        {
            if (_mist == null) return;
            for (int s = 0; s < _mist.Length; s++)
            {
                LineRenderer l = _mist[s];
                l.enabled = true;
                if (l.positionCount != points) l.positionCount = points;
                float seed = 1.7f + s * 2.3f;
                for (int i = 0; i < points; i++)
                {
                    float u = i / (float)(points - 1);
                    float arc = 4f * u * (1f - u);
                    float drift = Mathf.Sin(time * (0.9f + 0.35f * s) + u * (4f + s) + seed);
                    float lift = Mathf.Cos(time * (0.7f + 0.25f * s) + u * 3f + seed * 1.3f);
                    l.SetPosition(i, _curve[i] + side * (mistDrift * arc * drift) + Vector3.up * (mistDrift * 0.6f * arc * lift));
                }
                l.widthMultiplier = width * mistWidthScale * (1f + 0.35f * s);
                // Each mist strand a touch lighter and fainter than the core: a cloudy haze, never a hard cable.
                Color tint = Color.Lerp(color, Color.white, 0.15f + 0.1f * s);
                tint.a = color.a;
                l.colorGradient = Faded(tint, mistAlphaScale / (1f + 0.5f * s));
            }
        }

        void EmitMotes(Color color, float distance, float rate)
        {
            if (_motes == null || _curve == null || _curve.Length < 2) return;
            _moteBudget += motesPerMetre * rate * distance * Time.deltaTime;
            int n = Mathf.Min(8, Mathf.FloorToInt(_moteBudget));
            if (n <= 0) return;
            _moteBudget -= n;
            for (int k = 0; k < n; k++)
            {
                // Bias away from the ends so the motes, too, fade out toward the endpoints.
                float u = Mathf.Lerp(0.12f, 0.88f, Random.value);
                float f = u * (_curve.Length - 1);
                int i = Mathf.Min(_curve.Length - 2, Mathf.FloorToInt(f));
                Vector3 p = Vector3.Lerp(_curve[i], _curve[i + 1], f - i);
                Vector3 tangent = (_curve[i + 1] - _curve[i]).normalized;
                var ep = new ParticleSystem.EmitParams
                {
                    position = p + Random.insideUnitSphere * 0.08f,
                    velocity = tangent * moteFlowSpeed * Random.Range(0.6f, 1.2f) + Vector3.up * Random.Range(0f, 0.08f),
                    startColor = new Color(color.r, color.g, color.b, Mathf.Clamp01(color.a * Random.Range(0.5f, 0.9f))),
                    applyShapeToPosition = false,
                };
                _motes.Emit(ep, 1);
            }
        }
    }
}
