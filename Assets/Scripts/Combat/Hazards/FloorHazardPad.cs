using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Electric floor pad: <see cref="IdleTime"/> (2.4 s) rest, then a <see cref="TelegraphTime"/> (0.9 s) amber
    /// warning, then a <see cref="ShockTime"/> (1.5 s) live shock. A player standing on the pad while it shocks
    /// takes <see cref="Damage"/> (24) Physical damage once per shock, through Health.TryDamage, so dashing across
    /// (i-frames) is safe. While live, jagged cyan-white electric arcs dance across the pad, sparks spray off it
    /// and a hit fires a crisp shock pulse at the victim. Square pad, size in metres on XZ.
    /// The arc lines and spark systems are built at runtime from <see cref="arcMaterial"/> (no extra prefab work).
    /// </summary>
    public class FloorHazardPad : MonoBehaviour
    {
        public enum PadState { Idle, Telegraph, Shock }

        [SerializeField] Vector2 size = new Vector2(2f, 2f);
        [SerializeField, Min(0f)] float idleTime = 2.4f;
        [SerializeField, Min(0.05f)] float telegraphTime = 0.9f;
        [SerializeField, Min(0.05f)] float shockTime = 1.5f;
        [SerializeField, Min(0f)] float damage = 24f;
        [Tooltip("Offset into the first cycle, so neighbouring pads can be staggered.")]
        [SerializeField, Min(0f)] float startDelay = 0f;
        [Header("Visual")]
        [SerializeField] Renderer surface;
        [SerializeField] Light glow;
        [Tooltip("Spark spray while live. Empty = built at runtime from the arc material.")]
        [SerializeField] ParticleSystem shockSparks;
        [SerializeField, ColorUsage(false, true)] Color idleEmission = new Color(0.05f, 0.05f, 0.06f);
        [SerializeField, ColorUsage(false, true)] Color telegraphEmission = new Color(3f, 1.4f, 0.1f);
        [SerializeField, ColorUsage(false, true)] Color shockEmission = new Color(0.6f, 2.5f, 4f);
        [SerializeField] CombatAudio combatAudio;

        [Header("Electric arcs")]
        [Tooltip("Additive particle material for the arcs, sparks and hit pulse. Empty = no arc VFX.")]
        [SerializeField] Material arcMaterial;
        [SerializeField, Range(0, 8)] int arcCount = 4;
        [SerializeField, Range(3, 16)] int arcSegments = 9;
        [Tooltip("Seconds between arc re-shapes (the crackle rate).")]
        [SerializeField, Min(0.01f)] float arcJitterInterval = 0.055f;
        [SerializeField, Min(0f)] float arcJag = 0.22f;
        [SerializeField] Color arcCoreColor = new Color(0.92f, 1f, 1f, 1f);
        [SerializeField] Color arcEdgeColor = new Color(0.3f, 0.9f, 1f, 0.85f);
        [SerializeField, Min(0f)] float sparksPerSecond = 70f;
        [SerializeField, Min(0)] int hitPulseSparks = 36;

        float _t;
        bool _hitThisShock;
        MaterialPropertyBlock _block;
        LineRenderer[] _arcs;
        ParticleSystem _hitPulse;
        float _nextJitter;
        float _flash;
        float _baseLightIntensity = 1f;

        public PadState State { get; private set; } = PadState.Idle;
        public float IdleTime => idleTime;
        public float TelegraphTime => telegraphTime;
        public float ShockTime => shockTime;
        public float Damage => damage;
        public int Hits { get; private set; }
        public int Shocks { get; private set; }
        public int BlockedByIFrames { get; private set; }
        /// <summary>Arc lines currently drawn (0 unless the pad is live).</summary>
        public int ActiveArcs
        {
            get
            {
                if (_arcs == null) return 0;
                int n = 0;
                foreach (LineRenderer a in _arcs) if (a != null && a.enabled) n++;
                return n;
            }
        }
        /// <summary>How many times the arcs re-shaped (crackled) so far.</summary>
        public int ArcFlickers { get; private set; }
        /// <summary>Shock pulses fired at a damaged player.</summary>
        public int HitPulses { get; private set; }
        public ParticleSystem ShockSparks => shockSparks;
        public ParticleSystem HitPulse => _hitPulse;

        void Awake()
        {
            if (surface == null) { Transform s = transform.Find("Surface"); if (s != null) surface = s.GetComponent<Renderer>(); }
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (glow != null) _baseLightIntensity = glow.intensity;
            BuildVfx();
            _t = -startDelay;
            Apply(PadState.Idle);
        }

        /// <summary>Jumps straight to the telegraph (tests, scripted traps).</summary>
        public void Trigger() { _t = idleTime; }

        void Update()
        {
            _t += Time.deltaTime;
            float cycle = idleTime + telegraphTime + shockTime;
            if (_t >= cycle) _t -= cycle;
            PadState s = _t < idleTime ? PadState.Idle : _t < idleTime + telegraphTime ? PadState.Telegraph : PadState.Shock;
            if (s != State) Apply(s);
            if (State == PadState.Telegraph && surface != null) Pulse();
            if (State == PadState.Shock)
            {
                if (!_hitThisShock) TryShock();
                Crackle();
            }
        }

        void Apply(PadState s)
        {
            State = s;
            bool live = s == PadState.Shock;
            if (live)
            {
                Shocks++;
                _hitThisShock = false;
                _nextJitter = 0f;
                if (shockSparks != null)
                {
                    shockSparks.Play(true);
                    shockSparks.Emit(24); // opening burst
                }
                if (combatAudio != null) combatAudio.Play(CombatSfx.DisruptorPulse);
            }
            else if (shockSparks != null) shockSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (_arcs != null) foreach (LineRenderer a in _arcs) if (a != null) a.enabled = live;
            if (live) Crackle();
            Color e = s == PadState.Idle ? idleEmission : s == PadState.Telegraph ? telegraphEmission : shockEmission;
            SetEmission(e);
            if (glow != null)
            {
                glow.enabled = s != PadState.Idle;
                glow.color = live ? new Color(0.4f, 0.85f, 1f) : new Color(1f, 0.6f, 0.1f);
                glow.intensity = _baseLightIntensity;
            }
        }

        void Pulse()
        {
            float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 18f);
            SetEmission(Color.Lerp(idleEmission, telegraphEmission, 0.35f + 0.65f * p));
        }

        void SetEmission(Color e)
        {
            if (surface == null) return;
            _block ??= new MaterialPropertyBlock();
            surface.GetPropertyBlock(_block);
            _block.SetColor("_EmissionColor", e);
            surface.SetPropertyBlock(_block);
        }

        void TryShock()
        {
            Health player = HazardTargets.Player;
            if (player == null) return;
            Vector3 local = transform.InverseTransformPoint(player.transform.position);
            if (Mathf.Abs(local.x) > size.x * 0.5f || Mathf.Abs(local.z) > size.y * 0.5f) return;
            if (player.TryDamage(damage, DamageDomain.Physical))
            {
                _hitThisShock = true;
                Hits++;
                FireHitPulse(player.transform.position);
                if (combatAudio != null) combatAudio.Play(CombatSfx.GlitchHit);
            }
            else if (player.IsInvulnerable) BlockedByIFrames++;
        }

        // ------------------------------------------------------------------ VFX

        /// <summary>Re-shapes the arcs on a short interval and flickers the surface and light while live.</summary>
        void Crackle()
        {
            _flash = Mathf.Max(0f, _flash - Time.deltaTime * 6f);
            float flicker = Random.value;
            SetEmission(shockEmission * (0.65f + 0.55f * flicker + 1.2f * _flash));
            if (glow != null) glow.intensity = _baseLightIntensity * (0.7f + 0.8f * flicker + 2.5f * _flash);

            if (_arcs == null || Time.time < _nextJitter) return;
            _nextJitter = Time.time + arcJitterInterval * Random.Range(0.6f, 1.4f);
            ArcFlickers++;
            for (int i = 0; i < _arcs.Length; i++) ShapeArc(_arcs[i]);
        }

        /// <summary>A jagged bolt between two random points on opposite edges of the pad (pad-local).</summary>
        void ShapeArc(LineRenderer line)
        {
            if (line == null) return;
            float hx = size.x * 0.5f * 0.92f, hz = size.y * 0.5f * 0.92f;
            Vector3 a, b;
            if (Random.value < 0.5f)
            {
                a = new Vector3(-hx, 0f, Random.Range(-hz, hz));
                b = new Vector3(hx, 0f, Random.Range(-hz, hz));
            }
            else
            {
                a = new Vector3(Random.Range(-hx, hx), 0f, -hz);
                b = new Vector3(Random.Range(-hx, hx), 0f, hz);
            }
            if (Random.value < 0.35f) b = Vector3.Lerp(a, b, Random.Range(0.45f, 0.8f)); // short forked zap
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized);
            int n = line.positionCount;
            for (int k = 0; k < n; k++)
            {
                float u = k / (float)(n - 1);
                Vector3 p = Vector3.Lerp(a, b, u);
                float envelope = Mathf.Sin(u * Mathf.PI); // pinned at both ends
                p += side * (Random.Range(-arcJag, arcJag) * envelope);
                p.y = 0.07f + Random.Range(0f, 0.22f) * envelope;
                line.SetPosition(k, p);
            }
            line.widthMultiplier = Random.Range(0.035f, 0.075f);
            Color edge = arcEdgeColor;
            edge.a *= Random.Range(0.55f, 1f);
            line.startColor = Random.value < 0.5f ? arcCoreColor : edge;
            line.endColor = Random.value < 0.5f ? edge : arcCoreColor;
        }

        void FireHitPulse(Vector3 at)
        {
            HitPulses++;
            _flash = 1f;
            if (_hitPulse == null) return;
            _hitPulse.transform.position = at + Vector3.up * 0.9f;
            _hitPulse.Emit(hitPulseSparks);
        }

        void BuildVfx()
        {
            if (arcMaterial == null) return;
            var root = new GameObject("ElectricArcs").transform;
            root.SetParent(transform, false);
            _arcs = new LineRenderer[arcCount];
            for (int i = 0; i < arcCount; i++)
            {
                var go = new GameObject("Arc_" + i);
                go.transform.SetParent(root, false);
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.positionCount = arcSegments;
                line.sharedMaterial = arcMaterial;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCapVertices = 1;
                line.textureMode = LineTextureMode.Stretch;
                line.alignment = LineAlignment.View;
                line.enabled = false;
                _arcs[i] = line;
            }
            if (shockSparks == null) shockSparks = BuildSparks("ShockSparks", transform, false);
            _hitPulse = BuildSparks("ShockHitPulse", transform, true);
        }

        /// <summary>A small stretched-spark particle system (world space). <paramref name="pulse"/> = radial burst only.</summary>
        ParticleSystem BuildSparks(string name, Transform parent, bool pulse)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 0.08f;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // emit upward
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = !pulse;
            main.duration = pulse ? 0.3f : 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = pulse ? new ParticleSystem.MinMaxCurve(0.18f, 0.35f) : new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startSpeed = pulse ? new ParticleSystem.MinMaxCurve(3f, 6.5f) : new ParticleSystem.MinMaxCurve(1.8f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            main.startColor = new ParticleSystem.MinMaxGradient(arcCoreColor, arcEdgeColor);
            main.gravityModifier = pulse ? 0.4f : 1.6f;
            main.maxParticles = 200;

            var emission = ps.emission;
            emission.enabled = !pulse;
            emission.rateOverTime = pulse ? 0f : sparksPerSecond;

            var shape = ps.shape;
            shape.enabled = true;
            if (pulse)
            {
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.35f;
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(size.x * 0.9f, size.y * 0.9f, 0.02f); // rotated: box XY lies on the pad
            }

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(arcCoreColor, 0f), new GradientColorKey(arcEdgeColor, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = arcMaterial;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.05f;
            r.lengthScale = 2.2f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }
    }
}
