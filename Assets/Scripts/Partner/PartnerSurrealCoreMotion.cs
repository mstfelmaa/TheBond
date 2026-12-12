using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// Procedural life for the SurrealCore partner model: the three astrolabe rings counter-rotate on
    /// different tilted axes, the Capricorn crest levitates and banks with the partner's sideways
    /// motion, the orbit shards circle the core, and every attack or Resonance Surge triggers a bright
    /// flare (rings expand and spin up, core swells, glow light spikes). Only child transforms of the
    /// model move; the partner root and its collider are untouched.
    /// </summary>
    public class PartnerSurrealCoreMotion : MonoBehaviour
    {
        [SerializeField] Transform core;
        [SerializeField] Transform ringInner;
        [SerializeField] Transform ringMid;
        [SerializeField] Transform ringOuter;
        [SerializeField] Transform crest;
        [SerializeField] Transform orbitShards;
        [Tooltip("Attack source: flares on every landed hit and on Resonance Surge.")]
        [SerializeField] PartnerAutoAttack autoAttack;
        [Tooltip("Optional light that spikes during a flare (the partner GlowLight).")]
        [SerializeField] Light flareLight;

        [Header("Rings (degrees per second)")]
        [SerializeField] float innerSpeed = 70f;
        [SerializeField] float midSpeed = -48f;
        [SerializeField] float outerSpeed = 30f;
        [SerializeField] Vector3 innerAxis = new Vector3(1f, 0.35f, 0f);
        [SerializeField] Vector3 midAxis = new Vector3(0f, 0.4f, 1f);
        [SerializeField] Vector3 outerAxis = Vector3.up;

        [Header("Crest")]
        [SerializeField, Min(0f)] float crestBob = 0.05f;
        [SerializeField, Min(0f)] float crestBobFrequency = 0.7f;
        [SerializeField, Min(0f)] float crestMaxBank = 14f;

        [Header("Orbit shards")]
        [SerializeField] float shardOrbitSpeed = 55f;

        [Header("Flare")]
        [SerializeField, Min(0.05f)] float flareDuration = 0.4f;
        [SerializeField, Min(0f)] float flareRingScale = 0.35f;
        [SerializeField, Min(0f)] float flareCoreScale = 0.25f;
        [SerializeField, Min(1f)] float flareSpinBoost = 5f;
        [SerializeField, Min(1f)] float flareLightBoost = 2.5f;

        struct Rest { public Vector3 Position, Scale; public Quaternion Rotation; }
        Rest _core, _inner, _mid, _outer, _crest, _shards;
        float _innerAngle, _midAngle, _outerAngle, _shardAngle, _bank;
        float _flareStart = -10f, _flareStrength;
        float _baseLightIntensity;
        Vector3 _lastRootPos;
        Transform _root;

        /// <summary>0..1 strength of the current flare.</summary>
        public float FlareAmount
        {
            get
            {
                float t = (Time.time - _flareStart) / flareDuration;
                return t >= 1f || t < 0f ? 0f : _flareStrength * (1f - t) * (1f - t);
            }
        }
        public bool IsFlaring => FlareAmount > 0.001f;
        /// <summary>True while the partner is offline: rings slow almost to a stop, the core shrinks and the light dims.</summary>
        public bool IsDimmed { get; private set; }
        float _dim; // 0..1 eased towards IsDimmed

        /// <summary>Dims (offline) or restores the core.</summary>
        public void SetDimmed(bool dimmed)
        {
            if (dimmed && !IsDimmed && flareLight != null && !IsFlaring && _dim <= 0.001f) _baseLightIntensity = flareLight.intensity;
            IsDimmed = dimmed;
        }
        public int FlareCount { get; private set; }
        public float InnerAngle => _innerAngle;
        public float MidAngle => _midAngle;
        public float OuterAngle => _outerAngle;

        static Rest Capture(Transform t) => t == null ? default : new Rest { Position = t.localPosition, Rotation = t.localRotation, Scale = t.localScale };

        Transform FindChild(string n) { Transform t = transform.Find(n); return t; }

        void Awake()
        {
            if (core == null) core = FindChild("Core");
            if (ringInner == null) ringInner = FindChild("Ring_Inner");
            if (ringMid == null) ringMid = FindChild("Ring_Mid");
            if (ringOuter == null) ringOuter = FindChild("Ring_Outer");
            if (crest == null) crest = FindChild("Capricorn_Crest");
            if (orbitShards == null) orbitShards = FindChild("Orbit_Shards");
            if (autoAttack == null) autoAttack = GetComponentInParent<PartnerAutoAttack>();
            _root = autoAttack != null ? autoAttack.transform : transform.root;
            if (flareLight == null && _root != null)
            {
                Transform glow = _root.Find("GlowLight");
                if (glow != null) flareLight = glow.GetComponent<Light>();
            }
            _core = Capture(core); _inner = Capture(ringInner); _mid = Capture(ringMid);
            _outer = Capture(ringOuter); _crest = Capture(crest); _shards = Capture(orbitShards);
            _lastRootPos = _root != null ? _root.position : transform.position;
        }

        void OnEnable()
        {
            if (autoAttack == null) return;
            autoAttack.Attacked += OnAttacked;
            autoAttack.SurgeTriggered += OnSurge;
        }

        void OnDisable()
        {
            if (autoAttack != null)
            {
                autoAttack.Attacked -= OnAttacked;
                autoAttack.SurgeTriggered -= OnSurge;
            }
            if (flareLight != null && _baseLightIntensity > 0f) flareLight.intensity = _baseLightIntensity;
        }

        void OnAttacked(TheBond.Shared.Health _) => Flare(0.7f);
        void OnSurge(float _) => Flare(1f);

        /// <summary>Starts (or refreshes) a flare of the given strength, 0..1.</summary>
        public void Flare(float strength = 1f)
        {
            if (!IsFlaring && flareLight != null) _baseLightIntensity = flareLight.intensity;
            _flareStrength = Mathf.Max(FlareAmount, Mathf.Clamp01(strength));
            _flareStart = Time.time;
            FlareCount++;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _dim = Mathf.MoveTowards(_dim, IsDimmed ? 1f : 0f, dt * 3f);
            float flare = IsDimmed ? 0f : FlareAmount;
            float spin = (1f + (flareSpinBoost - 1f) * flare) * Mathf.Lerp(1f, 0.12f, _dim);

            _innerAngle = Mathf.Repeat(_innerAngle + innerSpeed * spin * dt, 360f);
            _midAngle = Mathf.Repeat(_midAngle + midSpeed * spin * dt, 360f);
            _outerAngle = Mathf.Repeat(_outerAngle + outerSpeed * spin * dt, 360f);
            float ringScale = 1f + flareRingScale * flare;
            Ring(ringInner, _inner, innerAxis, _innerAngle, ringScale);
            Ring(ringMid, _mid, midAxis, _midAngle, ringScale);
            Ring(ringOuter, _outer, outerAxis, _outerAngle, ringScale);

            if (core != null)
            {
                core.localScale = _core.Scale * (1f + flareCoreScale * flare) * Mathf.Lerp(1f, 0.6f, _dim);
                core.localRotation = _core.Rotation * Quaternion.Euler(0f, _outerAngle * -0.5f, 0f);
            }

            if (orbitShards != null)
            {
                _shardAngle = Mathf.Repeat(_shardAngle + shardOrbitSpeed * spin * dt, 360f);
                orbitShards.localRotation = _shards.Rotation * Quaternion.Euler(0f, _shardAngle, 0f);
                orbitShards.localScale = _shards.Scale * (1f + 0.5f * flareRingScale * flare);
            }

            if (crest != null)
            {
                // Bank into sideways motion (roll against lateral velocity in the model's frame).
                Vector3 rootPos = _root != null ? _root.position : transform.position;
                Vector3 v = (rootPos - _lastRootPos) / dt;
                _lastRootPos = rootPos;
                float lateral = Vector3.Dot(v, transform.right);
                float targetBank = Mathf.Clamp(-lateral * 4f, -crestMaxBank, crestMaxBank);
                _bank = Mathf.Lerp(_bank, targetBank, 1f - Mathf.Exp(-dt * 6f));
                float bob = crestBob * Mathf.Sin(Time.time * crestBobFrequency * Mathf.PI * 2f);
                crest.localPosition = _crest.Position + new Vector3(0f, bob + 0.06f * flare, 0f);
                crest.localRotation = _crest.Rotation * Quaternion.Euler(0f, 0f, _bank);
            }

            if (flareLight != null && _baseLightIntensity > 0f)
                flareLight.intensity = _baseLightIntensity * (1f + (flareLightBoost - 1f) * flare) * Mathf.Lerp(1f, 0.15f, _dim);
        }

        static void Ring(Transform t, Rest rest, Vector3 axis, float angle, float scale)
        {
            if (t == null) return;
            t.localRotation = rest.Rotation * Quaternion.AngleAxis(angle, axis.sqrMagnitude > 0f ? axis.normalized : Vector3.up);
            t.localScale = rest.Scale * scale;
        }
    }
}
