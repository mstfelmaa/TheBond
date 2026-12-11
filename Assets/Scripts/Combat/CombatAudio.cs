using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheBond.Combat
{
    public enum CombatSfx { None, DigitalZap, MetalHit, MetalShatter, GlitchHit, GlitchDissolve }

    /// <summary>
    /// Plays short combat sounds that are synthesized in code (AudioClip.Create), so the project
    /// ships no audio assets. Clips are generated once and cached.
    /// </summary>
    [DisallowMultipleComponent]
    public class CombatAudio : MonoBehaviour
    {
        [SerializeField] AudioSource source;
        [SerializeField, Range(0f, 1f)] float volume = 0.6f;
        [Tooltip("Random pitch spread so repeated hits do not sound identical.")]
        [SerializeField, Range(0f, 0.3f)] float pitchJitter = 0.06f;

        const int SampleRate = 44100;
        static readonly Dictionary<CombatSfx, AudioClip> Cache = new Dictionary<CombatSfx, AudioClip>();

        /// <summary>Last sound requested on this component (for tests and debugging).</summary>
        public CombatSfx LastPlayed { get; private set; }
        public int PlayCount { get; private set; }

        void Awake()
        {
            if (source == null) source = GetComponent<AudioSource>();
        }

        public void Play(CombatSfx sfx)
        {
            if (sfx == CombatSfx.None) return;
            LastPlayed = sfx;
            PlayCount++;
            if (source == null) return;
            source.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            source.PlayOneShot(GetClip(sfx), volume);
        }

        /// <summary>Plays a sound from a short-lived object, for sounds that outlive their owner (deaths).</summary>
        public static AudioSource PlayDetached(CombatSfx sfx, Vector3 position, float volume = 0.7f)
        {
            if (sfx == CombatSfx.None) return null;
            AudioClip clip = GetClip(sfx);
            var go = new GameObject("CombatSfx_" + sfx);
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // fixed far camera: keep it readable
            source.clip = clip;
            source.volume = volume;
            source.Play();
            Destroy(go, clip.length + 0.1f);
            return source;
        }

        public static AudioClip GetClip(CombatSfx sfx)
        {
            if (Cache.TryGetValue(sfx, out AudioClip clip) && clip != null)
                return clip;
            clip = Synthesize(sfx);
            Cache[sfx] = clip;
            return clip;
        }

        static AudioClip Synthesize(CombatSfx sfx)
        {
            switch (sfx)
            {
                case CombatSfx.DigitalZap: return Build("SFX_DigitalZap", 0.14f, 11, Zap);
                case CombatSfx.MetalHit: return Build("SFX_MetalHit", 0.18f, 23, MetalHit);
                case CombatSfx.MetalShatter: return Build("SFX_MetalShatter", 0.55f, 37, MetalShatter);
                case CombatSfx.GlitchHit: return Build("SFX_GlitchHit", 0.14f, 41, GlitchHit);
                case CombatSfx.GlitchDissolve: return Build("SFX_GlitchDissolve", 0.6f, 53, GlitchDissolve);
                default: return Build("SFX_Silence", 0.01f, 1, (t, d, r, s) => 0f);
            }
        }

        delegate float Generator(float t, float duration, System.Random random, State state);

        sealed class State { public float Phase, Hold, HoldUntil, Low; }

        static AudioClip Build(string name, float duration, int seed, Generator generator)
        {
            int count = Mathf.CeilToInt(duration * SampleRate);
            var data = new float[count];
            var random = new System.Random(seed);
            var state = new State();
            float peak = 0.0001f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float v = generator(t, duration, random, state);
                float fade = Mathf.Clamp01((duration - t) / 0.01f) * Mathf.Clamp01(t / 0.002f); // no clicks
                data[i] = v * fade;
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            float gain = 0.9f / peak;
            for (int i = 0; i < count; i++) data[i] *= gain;
            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
        static float Step(State s, float frequency)
        {
            s.Phase += frequency / SampleRate;
            s.Phase -= Mathf.Floor(s.Phase);
            return s.Phase;
        }

        // Bright descending zap: square + sine, quick exponential decay.
        static float Zap(float t, float d, System.Random r, State s)
        {
            float f = Mathf.Lerp(2200f, 520f, Mathf.Sqrt(t / d));
            float p = Step(s, f);
            float tone = 0.55f * Mathf.Sin(p * 2f * Mathf.PI) + 0.25f * (p < 0.5f ? 1f : -1f);
            return tone * Mathf.Exp(-t * 26f) + 0.08f * Noise(r) * Mathf.Exp(-t * 90f);
        }

        // Clank: inharmonic partials with a noisy transient.
        static float MetalHit(float t, float d, System.Random r, State s)
        {
            float ring = Mathf.Sin(2f * Mathf.PI * 410f * t) + 0.7f * Mathf.Sin(2f * Mathf.PI * 1123f * t)
                         + 0.5f * Mathf.Sin(2f * Mathf.PI * 1919f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * 2873f * t);
            return 0.35f * ring * Mathf.Exp(-t * 22f) + 0.6f * Noise(r) * Mathf.Exp(-t * 160f);
        }

        // Breaking machinery: low thump, crackling debris and a fading metallic ring.
        static float MetalShatter(float t, float d, System.Random r, State s)
        {
            float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 55f, t / d) * t) * Mathf.Exp(-t * 9f);
            s.Low += (Noise(r) - s.Low) * 0.25f; // softened noise
            float crackle = (r.NextDouble() < 0.012 * Mathf.Exp(-t * 4f) ? Noise(r) * 2.5f : 0f) + s.Low * Mathf.Exp(-t * 5f);
            float ring = (Mathf.Sin(2f * Mathf.PI * 733f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 1597f * t)) * Mathf.Exp(-t * 7f);
            return 0.7f * thump + 0.45f * crackle + 0.25f * ring;
        }

        // Digital glitch: bit-crushed square that jumps pitch every 12 ms.
        static float GlitchHit(float t, float d, System.Random r, State s)
        {
            if (t >= s.HoldUntil)
            {
                s.Hold = 300f + (float)r.NextDouble() * 1500f;
                s.HoldUntil = t + 0.012f;
            }
            float p = Step(s, s.Hold);
            float v = p < 0.5f ? 1f : -1f;
            v = Mathf.Round(v * 3f) / 3f;
            return 0.6f * v * Mathf.Exp(-t * 20f);
        }

        // Dissolve: falling sweep with sample-and-hold noise and stutter.
        static float GlitchDissolve(float t, float d, System.Random r, State s)
        {
            float f = Mathf.Lerp(1100f, 90f, t / d);
            float p = Step(s, f);
            float tone = Mathf.Sin(p * 2f * Mathf.PI);
            if (t >= s.HoldUntil) { s.Hold = Noise(r); s.HoldUntil = t + 0.004f + (float)r.NextDouble() * 0.01f; }
            float gate = Mathf.Sin(2f * Mathf.PI * 22f * t) > -0.3f ? 1f : 0.15f;
            return (0.55f * tone + 0.35f * s.Hold) * gate * Mathf.Exp(-t * 4.5f);
        }
    }
}
