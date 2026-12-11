using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Player one-shot SFX: shot on PlayerShooter.Fired, whoosh on PlayerMotor.DashStarted,
    /// impact on PlayerHitFlash.Damaged. Assign clips in the Inspector, or leave them empty to use
    /// small clips synthesized at startup (no external audio assets).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class PlayerAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;

        [SerializeField] private AudioSource source;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerHitFlash hitFlash;

        [Header("Clips (empty = synthesized)")]
        [SerializeField] private AudioClip shotClip;
        [SerializeField] private AudioClip dashClip;
        [SerializeField] private AudioClip hitClip;

        [Header("Mix")]
        [SerializeField, Range(0f, 1f)] private float shotVolume = 0.45f;
        [SerializeField, Range(0f, 1f)] private float dashVolume = 0.5f;
        [SerializeField, Range(0f, 1f)] private float hitVolume = 0.7f;
        [SerializeField, Range(0f, 0.3f)] private float pitchJitter = 0.06f;

        public AudioClip ShotClip => shotClip;
        public AudioClip DashClip => dashClip;
        public AudioClip HitClip => hitClip;
        public int ShotPlays { get; private set; }
        public int DashPlays { get; private set; }
        public int HitPlays { get; private set; }

        private void Awake()
        {
            if (source == null) source = GetComponent<AudioSource>();
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (hitFlash == null) hitFlash = GetComponentInParent<PlayerHitFlash>();
            source.playOnAwake = false;
            if (shotClip == null) shotClip = SynthShot();
            if (dashClip == null) dashClip = SynthDash();
            if (hitClip == null) hitClip = SynthHit();
        }

        private void OnEnable()
        {
            if (shooter != null) shooter.Fired += HandleShot;
            if (motor != null) motor.DashStarted += HandleDash;
            if (hitFlash != null) hitFlash.Damaged += HandleHit;
        }

        private void OnDisable()
        {
            if (shooter != null) shooter.Fired -= HandleShot;
            if (motor != null) motor.DashStarted -= HandleDash;
            if (hitFlash != null) hitFlash.Damaged -= HandleHit;
        }

        private void HandleShot(PlayerProjectile _) { ShotPlays++; Play(shotClip, shotVolume); }
        private void HandleDash(Vector3 _) { DashPlays++; Play(dashClip, dashVolume); }
        private void HandleHit(float _) { HitPlays++; Play(hitClip, hitVolume); }

        private void Play(AudioClip clip, float volume)
        {
            if (clip == null || source == null) return;
            source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            source.PlayOneShot(clip, volume);
        }

        // ---------- synthesized placeholder clips (deterministic, mono, 44.1 kHz) ----------

        private static AudioClip Make(string name, float seconds, System.Func<float, float, System.Random, float> sample)
        {
            int n = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[n];
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                data[i] = Mathf.Clamp(sample(t, t / seconds, rng), -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);

        /// <summary>Short bright zap: downward pitch sweep with a noise transient.</summary>
        public static AudioClip SynthShot()
        {
            float phase = 0f;
            return Make("SFX_PlayerShot_Synth", 0.11f, (t, u, r) =>
            {
                float freq = Mathf.Lerp(1900f, 260f, Mathf.Sqrt(u));
                phase += freq / SampleRate;
                float tone = Mathf.Sign(Mathf.Sin(phase * 2f * Mathf.PI)) * 0.5f + Mathf.Sin(phase * 4f * Mathf.PI) * 0.25f;
                float crack = Noise(r) * Mathf.Exp(-t * 180f);
                return (tone * Mathf.Exp(-t * 32f) + crack * 0.8f) * 0.7f;
            });
        }

        /// <summary>Soft whoosh: low-passed noise with a swell-and-fade envelope.</summary>
        public static AudioClip SynthDash()
        {
            float lp = 0f;
            return Make("SFX_PlayerDash_Synth", 0.24f, (t, u, r) =>
            {
                float cutoff = Mathf.Lerp(0.05f, 0.35f, Mathf.Sin(u * Mathf.PI));
                lp += (Noise(r) - lp) * cutoff;
                float env = Mathf.Sin(u * Mathf.PI) * (1f - u * 0.4f);
                return lp * env * 1.6f;
            });
        }

        /// <summary>Damage thud: falling low sine plus a short crunch.</summary>
        public static AudioClip SynthHit()
        {
            float phase = 0f;
            return Make("SFX_PlayerHit_Synth", 0.16f, (t, u, r) =>
            {
                float freq = Mathf.Lerp(170f, 55f, u);
                phase += freq / SampleRate;
                float thud = Mathf.Sin(phase * 2f * Mathf.PI) * Mathf.Exp(-t * 22f);
                float crunch = Noise(r) * Mathf.Exp(-t * 60f) * 0.45f;
                return (thud + crunch) * 0.85f;
            });
        }
    }
}
