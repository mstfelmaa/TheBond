using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Procedural dark-synth score plus Clear / Game Over stingers. Everything is synthesized at runtime with
    /// AudioClip.Create, so the project ships no external audio assets.
    /// The score is two sample-locked 32 s loops: a pad layer (sub-bass swells under a slow Dm9 / Bbsus2 / Gm9 /
    /// Asus4 progression) that always plays, and a rhythmic pulse layer (kick, bass ostinato, hats) that fades in
    /// while a sector is being fought and out once it is clear. Works without an ArenaFlow (main menu: pad only).
    /// </summary>
    public class ArenaAudio : MonoBehaviour
    {
        const int SampleRate = 44100;
        const int MusicRate = 22050;      // the score is dark and low-passed; half rate keeps synthesis cheap
        const float LoopSeconds = 32f;    // 16 bars at 120 BPM, 4 bars per chord

        [SerializeField] ArenaFlow flow;
        [SerializeField, Range(0f, 1f)] float musicVolume = 0.34f;
        [SerializeField, Range(0f, 1f)] float pulseVolume = 0.3f;
        [SerializeField, Range(0f, 1f)] float stingerVolume = 0.6f;
        [SerializeField, Min(0.1f)] float pulseFadeSeconds = 2.5f;

        // The clips are pure functions of constants: build once per session and reuse across scene loads.
        static AudioClip padClip, pulseClip, clearClip, gameOverClip;

        AudioSource pad;
        AudioSource pulse;
        AudioSource stingers;
        float pulseLevel;

        public void Configure(ArenaFlow arenaFlow) => flow = arenaFlow;

        /// <summary>The always-on pad / sub-bass loop.</summary>
        public AudioClip AmbienceClip => pad != null ? pad.clip : null;
        public AudioClip PulseClip => pulse != null ? pulse.clip : null;
        /// <summary>0..1 mix level of the combat pulse layer.</summary>
        public float PulseLevel => pulseLevel;
        public bool CombatActive => flow != null && !flow.IsClear && !flow.IsGameOver;

        void Awake()
        {
            if (padClip == null) padClip = CreatePad();
            if (pulseClip == null) pulseClip = CreatePulse();
            if (clearClip == null) clearClip = CreateClearStinger();
            if (gameOverClip == null) gameOverClip = CreateGameOverStinger();

            pad = Source(padClip, musicVolume, true);
            pulse = Source(pulseClip, 0f, true);
            stingers = Source(null, 1f, false);
        }

        AudioSource Source(AudioClip clip, float volume, bool loop)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.volume = volume;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            return source;
        }

        void OnEnable()
        {
            if (flow == null) return;
            flow.Cleared += PlayClear;
            flow.GameOver += PlayGameOver;
        }

        void OnDisable()
        {
            if (flow == null) return;
            flow.Cleared -= PlayClear;
            flow.GameOver -= PlayGameOver;
        }

        void Start()
        {
            // Both layers share the loop length and start on the same DSP sample, so they stay locked.
            double at = AudioSettings.dspTime + 0.1;
            pad.PlayScheduled(at);
            pulse.PlayScheduled(at);
            pulseLevel = CombatActive ? 1f : 0f;
        }

        void Update()
        {
            float target = CombatActive ? 1f : 0f;
            pulseLevel = Mathf.MoveTowards(pulseLevel, target, Time.unscaledDeltaTime / pulseFadeSeconds);
            pulse.volume = pulseVolume * pulseLevel * pulseLevel;
        }

        void PlayClear()
        {
            pad.volume = musicVolume * 0.7f;
            stingers.PlayOneShot(clearClip, stingerVolume);
        }

        void PlayGameOver()
        {
            pad.volume = musicVolume * 0.35f;
            pulseLevel = 0f;
            pulse.volume = 0f;
            stingers.PlayOneShot(gameOverClip, stingerVolume);
        }

        // ------------------------------------------------------------------ Score
        // Progression: D minor 9, Bb sus2, G minor 9, A sus4 (MIDI note numbers, low voicing).
        static readonly int[][] Chords =
        {
            new[] { 50, 53, 57, 60, 64 }, // Dm9:    D3 F3 A3 C4 E4
            new[] { 46, 53, 58, 60, 65 }, // Bbsus2: Bb2 F3 Bb3 C4 F4
            new[] { 43, 50, 53, 57, 58 }, // Gm9:    G2 D3 F3 A3 Bb3
            new[] { 45, 52, 57, 59, 62 }, // Asus4:  A2 E3 A3 B3 D4
        };

        // Every frequency is snapped to a multiple of 1/32 Hz, so every oscillator completes a whole number of
        // cycles in the 32 s loop and the loop point is seamless.
        static double Freq(double midi) => System.Math.Round(440.0 * System.Math.Pow(2.0, (midi - 69.0) / 12.0) * LoopSeconds) / LoopSeconds;

        static readonly float[] Wave = BuildWave();

        // Soft band-limited saw (4 harmonics) for the pad and bass voices.
        static float[] BuildWave()
        {
            var table = new float[4096];
            for (int i = 0; i < table.Length; i++)
            {
                float p = Mathf.PI * 2f * i / table.Length;
                table[i] = 0.6f * (Mathf.Sin(p) + 0.45f * Mathf.Sin(2f * p) + 0.22f * Mathf.Sin(3f * p) + 0.1f * Mathf.Sin(4f * p));
            }
            return table;
        }

        static float Osc(double freq, int i, int rate)
        {
            double cycles = freq * i / rate;
            return Wave[(int)((cycles - System.Math.Floor(cycles)) * Wave.Length) & (Wave.Length - 1)];
        }

        static float Sine(double freq, int i, int rate)
        {
            double cycles = freq * i / rate;
            return (float)System.Math.Sin((cycles - System.Math.Floor(cycles)) * System.Math.PI * 2.0);
        }

        /// <summary>Chord weights with 1.5 s equal-power crossfades between the 8 s sections (wraps at the loop).</summary>
        static void ChordWeights(float t, out int current, out int next, out float wCurrent, out float wNext)
        {
            const float section = LoopSeconds / 4f, fade = 1.5f;
            current = Mathf.Min(3, (int)(t / section));
            next = (current + 1) % 4;
            float into = t - current * section;
            float x = Mathf.Clamp01((into - (section - fade)) / fade);
            wCurrent = Mathf.Cos(x * Mathf.PI * 0.5f);
            wNext = Mathf.Sin(x * Mathf.PI * 0.5f);
        }

        static AudioClip CreatePad()
        {
            int samples = (int)(MusicRate * LoopSeconds);
            var data = new float[samples];
            var freqs = new double[4, 5];
            var detuned = new double[4, 5];
            for (int c = 0; c < 4; c++)
                for (int n = 0; n < 5; n++)
                {
                    freqs[c, n] = Freq(Chords[c][n]);
                    detuned[c, n] = Freq(Chords[c][n] + 0.09); // slow chorus beating
                }
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)MusicRate;
                ChordWeights(t, out int a, out int b, out float wa, out float wb);
                float padSum = 0f;
                for (int n = 0; n < 5; n++)
                {
                    float level = n == 0 ? 0.9f : 0.55f;
                    padSum += wa * level * (Osc(freqs[a, n], i, MusicRate) + Osc(detuned[a, n], i, MusicRate));
                    if (wb > 0f) padSum += wb * level * (Osc(freqs[b, n], i, MusicRate) + Osc(detuned[b, n], i, MusicRate));
                }
                // Slow breathing on the pad (2 cycles per loop) and a sub-bass swell per chord (1 cycle per section).
                float breath = 0.75f + 0.25f * Mathf.Sin(Mathf.PI * 2f * t / 16f);
                float swell = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * 2f * t / 8f);
                float sub = wa * Sine(freqs[a, 0] / 2.0, i, MusicRate) + wb * Sine(freqs[b, 0] / 2.0, i, MusicRate);
                data[i] = padSum * 0.07f * breath + sub * (0.25f + 0.35f * swell);
            }
            LowPass(data, 900f, MusicRate);
            Normalize(data, 0.8f);
            return Clip("DarkSynthPad", data, MusicRate);
        }

        static AudioClip CreatePulse()
        {
            int samples = (int)(MusicRate * LoopSeconds);
            var data = new float[samples];
            var hats = new float[samples];
            const float beat = 0.5f, sixteenth = beat / 4f;   // 120 BPM
            uint noise = 1234567u;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)MusicRate;
                ChordWeights(t, out int a, out _, out _, out _);
                double root = Freq(Chords[a][0] - 12);

                // Kick on every beat: pitch-dropping sine thump.
                float tb = t % beat;
                float kickPhase = Mathf.PI * 2f * (45f * tb + 75f * (1f - Mathf.Exp(-tb * 30f)) / 30f);
                float kick = Mathf.Sin(kickPhase) * Mathf.Exp(-tb * 9f);

                // Bass ostinato on 16ths: root, root, octave, fifth, with a short pluck envelope.
                int step = (int)(t / sixteenth) % 4;
                float ts = t % sixteenth;
                double note = step == 2 ? root * 2.0 : step == 3 ? root * 1.5 : root;
                float pluck = Mathf.Min(1f, ts * 400f) * Mathf.Exp(-ts * 22f);
                float bass = Osc(note, i, MusicRate) * pluck * (step == 0 ? 1f : 0.7f);

                // Soft closed hats on the off-beats.
                noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
                float th = (t + beat / 2f) % beat;
                hats[i] = ((noise & 0xFFFF) / 32768f - 1f) * Mathf.Exp(-th * 60f) * 0.22f;

                data[i] = kick * 0.75f + bass * 0.45f;
            }
            LowPass(data, 1400f, MusicRate);
            HighPass(hats, 5000f, MusicRate);
            for (int i = 0; i < samples; i++) data[i] += hats[i];
            Normalize(data, 0.8f);
            return Clip("DarkSynthPulse", data, MusicRate);
        }

        // One-pole filters run two passes around the loop, so the filter state at the loop point is continuous.
        static void LowPass(float[] data, float cutoff, int rate)
        {
            float k = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / rate);
            float y = 0f;
            var src = (float[])data.Clone();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < src.Length; i++)
                {
                    y += k * (src[i] - y);
                    if (pass == 1) data[i] = y;
                }
        }

        static void HighPass(float[] data, float cutoff, int rate)
        {
            var low = (float[])data.Clone();
            LowPass(low, cutoff, rate);
            for (int i = 0; i < data.Length; i++) data[i] -= low[i];
        }

        static void Normalize(float[] data, float peak)
        {
            float max = 0f;
            foreach (float s in data) max = Mathf.Max(max, Mathf.Abs(s));
            if (max <= 0f) return;
            float gain = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= gain;
        }

        // ------------------------------------------------------------------ Stingers
        static AudioClip CreateClearStinger()
        {
            float[] notes = { 440f, 554.37f, 659.25f, 880f };
            const float step = 0.12f, tail = 0.9f;
            int samples = (int)(SampleRate * (step * notes.Length + tail));
            var data = new float[samples];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(SampleRate * step * n);
                for (int i = start; i < samples; i++)
                {
                    float t = (i - start) / (float)SampleRate;
                    float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 3.5f);
                    float phase = Mathf.PI * 2f * notes[n] * t;
                    data[i] += 0.22f * env * (Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f));
                }
            }
            return Clip("ArenaClearStinger", data, SampleRate);
        }

        static AudioClip CreateGameOverStinger()
        {
            const float length = 1.8f;
            int samples = (int)(SampleRate * length);
            var data = new float[samples];
            float phase = 0f;
            uint noise = 22222u;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(220f, 46f, Mathf.Sqrt(t / length));       // falling "signal lost" sweep
                phase += Mathf.PI * 2f * freq / SampleRate;
                noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
                float hiss = ((noise & 0xFFFF) / 32768f - 1f) * 0.08f * Mathf.Exp(-t * 2f);
                float env = Mathf.Min(1f, t * 80f) * Mathf.Exp(-t * 1.6f);
                float saw = 2f * (phase / (Mathf.PI * 2f) % 1f) - 1f;
                data[i] = env * (0.35f * Mathf.Sin(phase) + 0.12f * saw) + hiss;
            }
            return Clip("SignalLostStinger", data, SampleRate);
        }

        static AudioClip Clip(string name, float[] data, int rate)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
