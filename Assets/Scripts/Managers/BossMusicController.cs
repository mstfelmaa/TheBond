using System;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>One additive boss stem per arena. The arena score and master volume remain independent.</summary>
    [DisallowMultipleComponent]
    public sealed class BossMusicController : MonoBehaviour
    {
        const int Rate = 22050;
        const int Seconds = 8;
        const double Tau = Math.PI * 2.0;

        [SerializeField, Range(0f, 1f)] float volume = 0.38f;
        [SerializeField, Min(0.05f)] float fadeSeconds = 1.25f;
        [SerializeField, Min(0.05f)] float phaseFadeSeconds = 0.75f;

        public static BossMusicController Active { get; private set; }

        AudioSource first;
        AudioSource second;
        AudioClip firstClip;
        AudioClip secondClip;
        bool engaged;
        bool intense;
        bool playing;
        float level;
        float phase;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetActive() => Active = null;

        void OnEnable()
        {
            if (Active && Active != this)
            {
                enabled = false;
                return;
            }

            Active = this;
            if (!first) first = CreateSource(false, out firstClip);
            if (!second) second = CreateSource(true, out secondClip);
        }

        AudioSource CreateSource(bool phaseTwo, out AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.ignoreListenerVolume = false;
            source.volume = 0f;
            source.priority = 32;
            var samples = new float[Rate * Seconds];
            Render(samples, phaseTwo);
            clip = AudioClip.Create(phaseTwo ? "Boss | Surge" : "Boss | Pursuit", samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            source.clip = clip;
            return source;
        }

        public void SetBossState(bool bossActive, bool phaseTwo)
        {
            engaged = bossActive;
            intense = bossActive && phaseTwo;
        }

        void Update()
        {
            if (!playing)
            {
                if (!engaged) return;
                // Both loops share a DSP start so phase changes never restart the phrase.
                double start = AudioSettings.dspTime + 0.05;
                first.PlayScheduled(start);
                second.PlayScheduled(start);
                playing = true;
                phase = intense ? 1f : 0f;
            }

            float dt = Time.unscaledDeltaTime;
            level = Mathf.MoveTowards(level, engaged ? 1f : 0f, dt / Mathf.Max(0.05f, fadeSeconds));
            if (engaged)
                phase = Mathf.MoveTowards(phase, intense ? 1f : 0f, dt / Mathf.Max(0.05f, phaseFadeSeconds));

            float gain = volume * Mathf.SmoothStep(0f, 1f, level);
            first.volume = gain * Mathf.Cos(phase * Mathf.PI * 0.5f);
            second.volume = gain * Mathf.Sin(phase * Mathf.PI * 0.5f);
            if (!engaged && level == 0f) StopLoops();
        }

        void StopLoops()
        {
            if (first) { first.Stop(); first.volume = 0f; }
            if (second) { second.Stop(); second.volume = 0f; }
            playing = false;
            level = phase = 0f;
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
            engaged = intense = false;
            StopLoops();
        }

        void OnDestroy()
        {
            if (first) Destroy(first);
            if (second) Destroy(second);
            if (firstClip) Destroy(firstClip);
            if (secondClip) Destroy(secondClip);
        }

        // Integer cycle counts over eight seconds keep the D minor drone periodic.
        // Each gated voice reaches zero before its local clock wraps.
        static void Render(float[] samples, bool phaseTwo)
        {
            int beats = phaseTwo ? 20 : 16; // 150 or 120 BPM
            for (int i = 0; i < samples.Length; i++)
            {
                double loop = (double)i / samples.Length;
                double clock = loop * beats;
                int beat = (int)clock;
                double u = clock - beat;
                double time = u * Seconds / beats;
                double gate = Math.Min(1.0, time * 180.0) * (1.0 - u) * (1.0 - u);

                // D1 with a short downward pitch sweep and a driven octave.
                double bass = Tau * (36.71 * time + 1.65 * (1.0 - Math.Exp(-34.0 * time)));
                double pulse = Math.Tanh(1.65 * Math.Sin(bass) + 0.42 * Math.Sin(2.0 * bass));
                pulse *= gate * (beat % 4 == 0 ? 0.64 : 0.5);

                double cycle = Tau * loop;
                double swell = 0.7 - 0.3 * Math.Cos(2.0 * cycle);
                double pad = 0.10 * Math.Sin(1175 * cycle) + 0.07 * Math.Sin(1178 * cycle)
                    + 0.08 * Math.Sin(1397 * cycle) + 0.055 * Math.Sin(1760 * cycle);
                if (phaseTwo) pad += 0.055 * Math.Sin(2489 * cycle + 1.8 * Math.Sin(7 * cycle));

                // Metallic off-beats, doubled into sixteenths in the second phase.
                int divisions = phaseTwo ? 4 : 2;
                double step = u * divisions;
                double fraction = step - Math.Floor(step);
                double strike = Math.Sin(Math.PI * fraction) * Math.Exp(-6.0 * fraction);
                double grit = Math.Sin(91 * fraction + 3.2 * Math.Sin(127 * fraction));
                samples[i] = (float)(pulse + swell * pad + 0.32 * strike * grit);
            }
        }
    }
}
