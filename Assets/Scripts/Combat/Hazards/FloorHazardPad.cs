using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat.Hazards
{
    /// <summary>
    /// Electric floor pad: idle, then a <see cref="TelegraphTime"/> (1.0 s) amber warning, then a
    /// <see cref="ShockTime"/> (1.4 s) shock. A player standing on the pad while it shocks takes
    /// <see cref="Damage"/> (18) Physical damage once per shock, through Health.TryDamage, so dashing across
    /// (i-frames) is safe. Square pad, size in metres on XZ.
    /// </summary>
    public class FloorHazardPad : MonoBehaviour
    {
        public enum PadState { Idle, Telegraph, Shock }

        [SerializeField] Vector2 size = new Vector2(2f, 2f);
        [SerializeField, Min(0f)] float idleTime = 2f;
        [SerializeField, Min(0.05f)] float telegraphTime = 1f;
        [SerializeField, Min(0.05f)] float shockTime = 1.4f;
        [SerializeField, Min(0f)] float damage = 18f;
        [Tooltip("Offset into the first cycle, so neighbouring pads can be staggered.")]
        [SerializeField, Min(0f)] float startDelay = 0f;
        [Header("Visual")]
        [SerializeField] Renderer surface;
        [SerializeField] Light glow;
        [SerializeField] ParticleSystem shockSparks;
        [SerializeField, ColorUsage(false, true)] Color idleEmission = new Color(0.05f, 0.05f, 0.06f);
        [SerializeField, ColorUsage(false, true)] Color telegraphEmission = new Color(3f, 1.4f, 0.1f);
        [SerializeField, ColorUsage(false, true)] Color shockEmission = new Color(0.6f, 2.5f, 4f);
        [SerializeField] CombatAudio combatAudio;

        float _t;
        bool _hitThisShock;
        MaterialPropertyBlock _block;

        public PadState State { get; private set; } = PadState.Idle;
        public float TelegraphTime => telegraphTime;
        public float ShockTime => shockTime;
        public float Damage => damage;
        public int Hits { get; private set; }
        public int Shocks { get; private set; }
        public int BlockedByIFrames { get; private set; }

        void Awake()
        {
            if (surface == null) { Transform s = transform.Find("Surface"); if (s != null) surface = s.GetComponent<Renderer>(); }
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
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
            if (State == PadState.Shock && !_hitThisShock) TryShock();
        }

        void Apply(PadState s)
        {
            State = s;
            if (s == PadState.Shock)
            {
                Shocks++;
                _hitThisShock = false;
                if (shockSparks != null) shockSparks.Play(true);
                if (combatAudio != null) combatAudio.Play(CombatSfx.DisruptorPulse);
            }
            else if (shockSparks != null) shockSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Color e = s == PadState.Idle ? idleEmission : s == PadState.Telegraph ? telegraphEmission : shockEmission;
            SetEmission(e);
            if (glow != null)
            {
                glow.enabled = s != PadState.Idle;
                glow.color = s == PadState.Shock ? new Color(0.4f, 0.85f, 1f) : new Color(1f, 0.6f, 0.1f);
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
                if (combatAudio != null) combatAudio.Play(CombatSfx.GlitchHit);
            }
            else if (player.IsInvulnerable) BlockedByIFrames++;
        }
    }
}
