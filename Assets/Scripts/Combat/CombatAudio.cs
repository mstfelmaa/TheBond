using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheBond.Combat
{
    // Append new values at the end only: prefabs store these as integers.
    public enum CombatSfx { None, DigitalZap, MetalHit, MetalShatter, GlitchHit, GlitchDissolve, ShotgunBoom, RangedCrack, DisruptorBlink, DisruptorPulse, ResonanceSurge, Explosion, LootChimeRam, LootChimeCpu, CacheBreak, MissileLaunch, BossDeathBurst, KatanaDeflect }

    /// <summary>
    /// Plays short combat sounds that are synthesized in code (AudioClip.Create), so the project
    /// ships no audio assets (zero licensing risk). Each sound is layered: a transient (click/noise
    /// burst), a body (pitched partials with a pitch drop) and a low sub-thump or tail, then softly
    /// saturated so it reads as punchy rather than thin. Clips are generated once and cached.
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
                case CombatSfx.DigitalZap: return Build("SFX_DigitalZap", 0.32f, 11, CrystalBeam);
                case CombatSfx.MetalHit: return Build("SFX_MetalHit", 0.22f, 23, MetalHit);
                case CombatSfx.MetalShatter: return Build("SFX_MetalShatter", 0.8f, 37, MetalShatter);
                case CombatSfx.GlitchHit: return Build("SFX_GlitchHit", 0.18f, 41, GlitchHit);
                case CombatSfx.GlitchDissolve: return Build("SFX_GlitchDissolve", 0.7f, 53, GlitchDissolve);
                case CombatSfx.ShotgunBoom: return Build("SFX_ShotgunBoom", 0.65f, 61, ShotgunBoom);
                case CombatSfx.RangedCrack: return Build("SFX_RangedCrack", 0.3f, 67, RangedCrack);
                case CombatSfx.DisruptorBlink: return Build("SFX_DisruptorBlink", 0.28f, 71, DisruptorBlink);
                case CombatSfx.DisruptorPulse: return Build("SFX_DisruptorPulse", 0.6f, 73, DisruptorPulse);
                case CombatSfx.ResonanceSurge: return Build("SFX_ResonanceSurge", 1.1f, 79, ResonanceSurge);
                case CombatSfx.Explosion: return Build("SFX_Explosion", 1.4f, 83, Explosion);
                case CombatSfx.LootChimeRam: return Build("SFX_LootChimeRam", 0.42f, 89, LootChimeRam);
                case CombatSfx.LootChimeCpu: return Build("SFX_LootChimeCpu", 0.65f, 97, LootChimeCpu);
                case CombatSfx.CacheBreak: return Build("SFX_CacheBreak", 0.9f, 101, CacheBreak);
                case CombatSfx.MissileLaunch: return Build("SFX_MissileLaunch", 0.85f, 103, MissileLaunch);
                case CombatSfx.BossDeathBurst: return Build("SFX_BossDeathBurst", 2.2f, 107, BossDeathBurst);
                case CombatSfx.KatanaDeflect: return Build("SFX_KatanaDeflect", 0.55f, 109, KatanaDeflect);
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
        static float Sin(float f, float t) => Mathf.Sin(2f * Mathf.PI * f * t);
        static float Sat(float x) => (float)System.Math.Tanh(x); // soft clip: louder, rounder
        /// <summary>Low-passed noise (one-pole), k = 0..1 brightness.</summary>
        static float Dark(System.Random r, State s, float k) { s.Low += (Noise(r) - s.Low) * k; return s.Low; }
        /// <summary>Sub thump with a pitch drop: the "weight" layer.</summary>
        static float Thump(float t, float from, float to, float decay)
        {
            float f = Mathf.Lerp(to, from, Mathf.Exp(-t * 30f));
            return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * decay);
        }

        // Partner beam: resonant crystalline chime (bell partials) over a bright falling zap and air.
        static float CrystalBeam(float t, float d, System.Random r, State s)
        {
            float f = Mathf.Lerp(2600f, 900f, Mathf.Sqrt(Mathf.Clamp01(t / 0.12f)));
            float zap = Mathf.Sin(Step(s, f) * 2f * Mathf.PI) * Mathf.Exp(-t * 30f);
            float bell = (Sin(1318f, t) + 0.6f * Sin(1976f, t) + 0.45f * Sin(2637f, t) + 0.3f * Sin(3951f, t)) * Mathf.Exp(-t * 9f);
            float shimmer = Sin(5274f, t) * Sin(7f, t) * Mathf.Exp(-t * 14f);
            float air = Noise(r) * Mathf.Exp(-t * 70f);
            return Sat(0.55f * zap + 0.35f * bell + 0.12f * shimmer + 0.25f * air + 0.4f * Thump(t, 220f, 90f, 28f));
        }

        // Bullet impact on armour: sharp click, clank partials and a short low knock.
        static float MetalHit(float t, float d, System.Random r, State s)
        {
            float click = Noise(r) * Mathf.Exp(-t * 220f);
            float ring = (Sin(410f, t) + 0.7f * Sin(1123f, t) + 0.5f * Sin(1919f, t) + 0.35f * Sin(2873f, t)) * Mathf.Exp(-t * 20f);
            return Sat(1.4f * (0.8f * click + 0.3f * ring + 0.7f * Thump(t, 180f, 70f, 26f)));
        }

        // Machine destroyed: heavy boom, crackling debris and a fading metallic ring.
        static float MetalShatter(float t, float d, System.Random r, State s)
        {
            float boom = Thump(t, 140f, 42f, 6f);
            float body = Dark(r, s, 0.18f) * Mathf.Exp(-t * 5f);
            float crackle = r.NextDouble() < 0.02 * Mathf.Exp(-t * 3.5f) ? Noise(r) * 2.5f : 0f;
            float ring = (Sin(733f, t) + 0.6f * Sin(1597f, t)) * Mathf.Exp(-t * 6f);
            float snap = Noise(r) * Mathf.Exp(-t * 120f);
            return Sat(1.3f * (0.9f * boom + 0.6f * body + 0.35f * crackle + 0.2f * ring + 0.6f * snap));
        }

        // Digital hit: bit-crushed square that jumps pitch every 12 ms, with a click and sub pop.
        static float GlitchHit(float t, float d, System.Random r, State s)
        {
            if (t >= s.HoldUntil)
            {
                s.Hold = 300f + (float)r.NextDouble() * 1500f;
                s.HoldUntil = t + 0.012f;
            }
            float p = Step(s, s.Hold);
            float v = Mathf.Round((p < 0.5f ? 1f : -1f) * 3f) / 3f;
            return Sat(1.3f * (0.5f * v * Mathf.Exp(-t * 18f) + 0.5f * Noise(r) * Mathf.Exp(-t * 200f) + 0.5f * Thump(t, 260f, 110f, 30f)));
        }

        // Digital death: falling sweep with sample-and-hold noise, stutter and a low implosion.
        static float GlitchDissolve(float t, float d, System.Random r, State s)
        {
            float f = Mathf.Lerp(1100f, 90f, t / d);
            float tone = Mathf.Sin(Step(s, f) * 2f * Mathf.PI);
            if (t >= s.HoldUntil) { s.Hold = Noise(r); s.HoldUntil = t + 0.004f + (float)r.NextDouble() * 0.01f; }
            float gate = Sin(22f, t) > -0.3f ? 1f : 0.15f;
            return Sat(1.2f * ((0.55f * tone + 0.35f * s.Hold) * gate * Mathf.Exp(-t * 4.5f) + 0.6f * Thump(t, 160f, 45f, 7f)));
        }

        // Heavy enforcer shotgun: blast transient, wide low boom and a dark rumble tail.
        static float ShotgunBoom(float t, float d, System.Random r, State s)
        {
            float blast = Noise(r) * Mathf.Exp(-t * 45f);
            float boom = Thump(t, 120f, 38f, 7f);
            float rumble = Dark(r, s, 0.06f) * 3f * Mathf.Exp(-t * 4f);
            return Sat(1.8f * (0.8f * blast + 1.0f * boom + 0.5f * rumble));
        }

        // Canister explosion: sharp crack, deep pitch-dropping sub boom, long dark rumble and debris crackle.
        static float Explosion(float t, float d, System.Random r, State s)
        {
            float crack = Noise(r) * Mathf.Exp(-t * 70f);
            float boom = Thump(t, 140f, 30f, 3.2f);
            float rumble = Dark(r, s, 0.035f) * 4f * Mathf.Exp(-t * 2.2f);
            float debris = (r.NextDouble() < 0.004 * Mathf.Exp(-t * 2f) ? 1f : 0f) * (float)(r.NextDouble() - 0.5) * 2f;
            return Sat(2.2f * (0.9f * crack + 1.2f * boom + 0.6f * rumble + 0.5f * debris));
        }

        // Ranged rifle crack: very fast snap, bright body and a short tail.
        static float RangedCrack(float t, float d, System.Random r, State s)
        {
            float snap = Noise(r) * Mathf.Exp(-t * 160f);
            float body = Sin(Mathf.Lerp(1800f, 600f, Mathf.Clamp01(t / 0.05f)), t) * Mathf.Exp(-t * 40f);
            float tail = Dark(r, s, 0.12f) * 2f * Mathf.Exp(-t * 12f);
            return Sat(1.6f * (0.9f * snap + 0.4f * body + 0.35f * tail + 0.5f * Thump(t, 200f, 80f, 22f)));
        }

        // Disruptor blink: reversed whoosh (rising) that pops out.
        static float DisruptorBlink(float t, float d, System.Random r, State s)
        {
            float rise = Mathf.Clamp01(t / (d * 0.8f));
            float sweep = Mathf.Sin(Step(s, Mathf.Lerp(200f, 2400f, rise * rise)) * 2f * Mathf.PI);
            float whoosh = Dark(r, s, Mathf.Lerp(0.05f, 0.6f, rise));
            float env = rise * rise * Mathf.Exp(-Mathf.Max(0f, t - d * 0.8f) * 60f);
            return Sat(1.4f * (0.5f * sweep + 0.6f * whoosh) * env);
        }

        // Disruptor pulse: throbbing low ring-mod wave.
        static float DisruptorPulse(float t, float d, System.Random r, State s)
        {
            float wob = 0.5f + 0.5f * Sin(14f, t);
            float tone = Sin(Mathf.Lerp(330f, 140f, t / d), t) * Sin(47f, t);
            return Sat(1.5f * (0.7f * tone * wob * Mathf.Exp(-t * 3.5f) + 0.8f * Thump(t, 110f, 40f, 6f) + 0.2f * Noise(r) * Mathf.Exp(-t * 40f)));
        }

        // Partner resonance surge: deep swell into a crystalline chord bloom.
        static float ResonanceSurge(float t, float d, System.Random r, State s)
        {
            float swell = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 2.6f);
            float chord = Sin(523f, t) + 0.8f * Sin(659f, t) + 0.7f * Sin(784f, t) + 0.5f * Sin(1046f, t) + 0.3f * Sin(1568f, t);
            float shimmer = Sin(3136f, t) * (0.5f + 0.5f * Sin(9f, t));
            return Sat(1.2f * (0.35f * chord * swell + 0.15f * shimmer * swell + 0.9f * Thump(t, 120f, 36f, 4f) + 0.3f * Noise(r) * Mathf.Exp(-t * 50f)));
        }

        // RAM pickup: crisp coin-like click into two quick rising bell notes (E6 then B6) with a sparkle.
        static float LootChimeRam(float t, float d, System.Random r, State s)
        {
            float click = Noise(r) * Mathf.Exp(-t * 400f);
            float n1 = (Sin(1318f, t) + 0.5f * Sin(2637f, t) + 0.25f * Sin(3954f, t)) * Mathf.Exp(-t * 16f);
            float t2 = t - 0.055f;
            float n2 = t2 > 0f ? (Sin(1976f, t2) + 0.5f * Sin(3951f, t2) + 0.2f * Sin(5927f, t2)) * Mathf.Exp(-t2 * 11f) : 0f;
            float sparkle = Sin(7902f, t) * Mathf.Exp(-t * 30f) * (0.5f + 0.5f * Sin(31f, t));
            return Sat(1.1f * (0.35f * click + 0.4f * n1 + 0.5f * n2 + 0.12f * sparkle));
        }

        // CPU pickup: brighter three-note arpeggio (E6 G#6 B6 then E7) over a soft digital shimmer and sub.
        static float LootChimeCpu(float t, float d, System.Random r, State s)
        {
            float v = 0f;
            float[] notes = { 1318f, 1661f, 1976f, 2637f };
            for (int i = 0; i < notes.Length; i++)
            {
                float ti = t - i * 0.06f;
                if (ti <= 0f) continue;
                v += (Sin(notes[i], ti) + 0.4f * Sin(notes[i] * 2f, ti) + 0.15f * Sin(notes[i] * 3.01f, ti)) * Mathf.Exp(-ti * (i == 3 ? 5f : 12f));
            }
            float shimmer = Sin(5274f, t) * Sin(13f, t) * Mathf.Exp(-t * 6f);
            float click = Noise(r) * Mathf.Exp(-t * 350f);
            return Sat(0.9f * (0.4f * v + 0.15f * shimmer + 0.3f * click + 0.35f * Thump(t, 260f, 130f, 30f)));
        }

        // Loot cache break-open: latch snap, hollow crate thump, metal rattle and a rising reward shimmer.
        static float CacheBreak(float t, float d, System.Random r, State s)
        {
            float snap = Noise(r) * Mathf.Exp(-t * 140f);
            float thump = Thump(t, 160f, 55f, 9f);
            float rattle = (r.NextDouble() < 0.03 * Mathf.Exp(-t * 6f) ? Noise(r) * 2f : 0f);
            float ring = (Sin(587f, t) + 0.6f * Sin(1321f, t)) * Mathf.Exp(-t * 10f);
            float rise = Mathf.Clamp01((t - 0.12f) / 0.5f);
            float shimmer = t > 0.12f ? Sin(Mathf.Lerp(1200f, 2400f, rise), t) * Mathf.Sin(Mathf.PI * rise) * 0.6f : 0f;
            return Sat(1.4f * (0.7f * snap + 0.9f * thump + 0.3f * rattle + 0.2f * ring + 0.25f * shimmer));
        }

        // Missile pod launch: ignition pop, a low thump, then a rocket hiss that swells and rises as it leaves.
        static float MissileLaunch(float t, float d, System.Random r, State s)
        {
            float pop = Noise(r) * Mathf.Exp(-t * 90f);
            float thump = Thump(t, 150f, 50f, 10f);
            float rise = Mathf.Clamp01(t / d);
            float hiss = Dark(r, s, Mathf.Lerp(0.25f, 0.7f, rise)) * 2.2f * Mathf.Clamp01(t / 0.05f) * Mathf.Exp(-t * 2.8f);
            float whine = Mathf.Sin(Step(s, Mathf.Lerp(380f, 1500f, rise * rise)) * 2f * Mathf.PI) * 0.25f * Mathf.Exp(-t * 3.5f);
            return Sat(1.5f * (0.7f * pop + 0.8f * thump + 0.6f * hiss + whine));
        }

        // Boss death: a white-hot crack, a deep bass drop (sub sweeping down to ~26 Hz with a long tail), then a
        // crystalline shatter (inharmonic bell partials and glassy sparkle grains) blooming over a dark rumble.
        static float BossDeathBurst(float t, float d, System.Random r, State s)
        {
            float crack = Noise(r) * Mathf.Exp(-t * 55f);
            float dropF = Mathf.Lerp(26f, 120f, Mathf.Exp(-t * 2.4f));
            float drop = Mathf.Sin(Step(s, dropF) * 2f * Mathf.PI) * Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 1.35f);
            float boom = Thump(t, 170f, 40f, 4.5f);
            float rumble = Dark(r, s, 0.03f) * 3.5f * Mathf.Exp(-t * 1.6f);
            float ts = t - 0.06f;
            float shatter = 0f;
            if (ts > 0f)
            {
                float bell = Sin(1567f, ts) + 0.8f * Sin(2389f, ts) + 0.6f * Sin(3217f, ts) + 0.45f * Sin(4513f, ts) + 0.3f * Sin(6271f, ts);
                float grains = r.NextDouble() < 0.05 * Mathf.Exp(-ts * 3f) ? Noise(r) * 2.2f : 0f;
                shatter = 0.3f * bell * Mathf.Exp(-ts * 3.2f) + 0.35f * grains + 0.12f * Sin(8370f, ts) * Sin(17f, ts) * Mathf.Exp(-ts * 5f);
            }
            return Sat(1.9f * (0.7f * crack + 1.1f * drop + 0.6f * boom + 0.45f * rumble + shatter));
        }

        // Katana parry: a bright steel "shing" - a hard click, a high inharmonic blade ring with a slight upward
        // glint, a short scrape of filtered noise and a small low knock for weight.
        static float KatanaDeflect(float t, float d, System.Random r, State s)
        {
            float click = Noise(r) * Mathf.Exp(-t * 260f);
            float glint = 1f + 0.03f * (1f - Mathf.Exp(-t * 18f));
            float ring = (Sin(2093f * glint, t) + 0.75f * Sin(3271f * glint, t) + 0.5f * Sin(4787f * glint, t)
                + 0.3f * Sin(6553f * glint, t)) * Mathf.Exp(-t * 7.5f);
            float scrape = Dark(r, s, 0.55f) * Mathf.Exp(-t * 28f);
            float knock = Thump(t, 260f, 120f, 40f);
            return Sat(1.5f * (0.9f * click + 0.38f * ring + 0.45f * scrape + 0.4f * knock));
        }
    }
}
