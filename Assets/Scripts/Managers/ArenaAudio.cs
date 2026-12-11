using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Facility ambience and Clear / Game Over stingers. All clips are synthesized at runtime
    /// with AudioClip.Create, so the project ships no external audio assets.
    /// </summary>
    public class ArenaAudio : MonoBehaviour
    {
        const int SampleRate = 44100;

        [SerializeField] ArenaFlow flow;
        [SerializeField, Range(0f, 1f)] float ambienceVolume = 0.35f;
        [SerializeField, Range(0f, 1f)] float stingerVolume = 0.6f;

        AudioSource ambience;
        AudioSource stingers;
        AudioClip clearClip;
        AudioClip gameOverClip;

        public void Configure(ArenaFlow arenaFlow) => flow = arenaFlow;

        public AudioClip AmbienceClip => ambience != null ? ambience.clip : null;

        void Awake()
        {
            ambience = gameObject.AddComponent<AudioSource>();
            ambience.clip = CreateDrone();
            ambience.loop = true;
            ambience.volume = ambienceVolume;
            ambience.spatialBlend = 0f;
            ambience.playOnAwake = false;

            stingers = gameObject.AddComponent<AudioSource>();
            stingers.spatialBlend = 0f;
            stingers.playOnAwake = false;

            clearClip = CreateClearStinger();
            gameOverClip = CreateGameOverStinger();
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

        void Start() => ambience.Play();

        void PlayClear()
        {
            ambience.volume = ambienceVolume * 0.5f;
            stingers.PlayOneShot(clearClip, stingerVolume);
        }

        void PlayGameOver()
        {
            ambience.Stop();
            stingers.PlayOneShot(gameOverClip, stingerVolume);
        }

        // 8 s seamless loop: every partial completes a whole number of cycles in the loop length.
        static AudioClip CreateDrone()
        {
            const float length = 8f;
            int samples = (int)(SampleRate * length);
            var data = new float[samples];
            float twoPi = Mathf.PI * 2f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float swell = 0.75f + 0.25f * Mathf.Sin(twoPi * 0.125f * t);       // 1 cycle per loop
                float hum = 0.45f * Mathf.Sin(twoPi * 55f * t)
                          + 0.30f * Mathf.Sin(twoPi * 55.25f * t)                   // slow beating
                          + 0.18f * Mathf.Sin(twoPi * 82.5f * t)
                          + 0.06f * Mathf.Sin(twoPi * 110f * t + Mathf.Sin(twoPi * 0.25f * t));
                float mains = 0.035f * Mathf.Sin(twoPi * 220f * t) * (0.5f + 0.5f * Mathf.Sin(twoPi * 0.5f * t));
                data[i] = (hum * swell + mains) * 0.5f;
            }
            return Clip("FacilityDrone", data);
        }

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
            return Clip("ArenaClearStinger", data);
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
            return Clip("SignalLostStinger", data);
        }

        static AudioClip Clip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
