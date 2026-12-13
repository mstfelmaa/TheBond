using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Player one-shot SFX: pistol or shotgun blast on PlayerShooter.Fired, blade slice on PlayerShooter.Slashed, rail boom on PlayerAltFire.Fired, a deep concussion boom on
    /// PlayerAltFire.Concussed, a spinning blade whoosh on PlayerAltFire.Whirled, whoosh on
    /// PlayerMotor.DashStarted, surge on PlayerBondSync.SyncTriggered, ricochet ping on PlayerCombatEvents.Ricocheted
    /// and an impact on PlayerHitFlash.Damaged. Assign clips in the Inspector, or leave them empty to use layered
    /// foley-style clips synthesized at startup (deterministic, no external audio assets).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class PlayerAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;
        private const int ShotVariantCount = 3;

        [SerializeField] private AudioSource source;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerHitFlash hitFlash;
        [SerializeField] private PlayerAltFire altFire;
        [SerializeField] private PlayerBondSync bondSync;
        [SerializeField] private PlayerCombatEvents combat;
        [SerializeField] private PlayerEnergyAmmo energy;

        [Header("Clips (empty = synthesized)")]
        [SerializeField] private AudioClip shotClip;
        [SerializeField] private AudioClip dashClip;
        [SerializeField] private AudioClip hitClip;
        [SerializeField] private AudioClip railClip;
        [SerializeField] private AudioClip syncClip;
        [SerializeField] private AudioClip ricochetClip;
        [SerializeField] private AudioClip shotgunClip;
        [SerializeField] private AudioClip slashClip;
        [SerializeField] private AudioClip comboClip;
        [SerializeField] private AudioClip crunchClip;
        [SerializeField] private AudioClip dryFireClip;
        [SerializeField] private AudioClip concussionClip;
        [SerializeField] private AudioClip whirlwindClip;
        [Tooltip("Optional; leave empty to synthesize the energy-cell vent + click + rising charge hum.")]
        [SerializeField] private AudioClip reloadStartClip;
        [Tooltip("Optional; leave empty to synthesize the lock-in click + cyan ready chime.")]
        [SerializeField] private AudioClip reloadFinishClip;
        [Tooltip("Optional; synthesized golden power-up chime when empty.")]
        [SerializeField] private AudioClip perfectReloadClip;

        [Header("Mix")]
        [SerializeField, Range(0f, 1f)] private float shotVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float dashVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float hitVolume = 0.7f;
        [SerializeField, Range(0f, 1f)] private float railVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float syncVolume = 0.7f;
        [SerializeField, Range(0f, 1f)] private float ricochetVolume = 0.4f;
        [SerializeField, Range(0f, 1f)] private float shotgunVolume = 0.8f;
        [SerializeField, Range(0f, 1f)] private float slashVolume = 0.6f;
        [SerializeField, Range(0f, 1f)] private float comboVolume = 0.75f;
        [SerializeField, Range(0f, 1f)] private float crunchVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float dryFireVolume = 0.5f;
        [SerializeField, Range(0f, 1f)] private float concussionVolume = 0.95f;
        [SerializeField, Range(0f, 1f)] private float whirlwindVolume = 0.75f;
        [SerializeField, Range(0f, 1f)] private float reloadStartVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float reloadFinishVolume = 0.65f;
        [SerializeField, Range(0f, 1f)] private float perfectReloadVolume = 0.8f;
        [Tooltip("Minimum real seconds between dry-fire clicks while the trigger is held on an empty pool.")]
        [SerializeField, Min(0f)] private float dryFireRepeat = 0.16f;
        [SerializeField, Range(0f, 0.3f)] private float pitchJitter = 0.06f;

        private AudioClip[] shotVariants;

        public AudioClip ShotClip => shotClip;
        public AudioClip DashClip => dashClip;
        public AudioClip HitClip => hitClip;
        public AudioClip RailClip => railClip;
        public AudioClip SyncClip => syncClip;
        public AudioClip RicochetClip => ricochetClip;
        public AudioClip ShotgunClip => shotgunClip;
        public AudioClip SlashClip => slashClip;
        public AudioClip ComboClip => comboClip;
        public int ComboPlays { get; private set; }
        public AudioClip CrunchClip => crunchClip;
        public AudioClip DryFireClip => dryFireClip;
        /// <summary>Stagger strike impact crunches.</summary>
        public int CrunchPlays { get; private set; }
        public int DryFirePlays { get; private set; }
        public AudioClip ConcussionClip => concussionClip;
        public AudioClip WhirlwindClip => whirlwindClip;
        public int ConcussionPlays { get; private set; }
        public int WhirlwindPlays { get; private set; }
        public AudioClip ReloadStartClip => reloadStartClip;
        public AudioClip ReloadFinishClip => reloadFinishClip;
        public AudioClip PerfectReloadClip => perfectReloadClip;
        public int PerfectReloadPlays { get; private set; }
        public int ReloadStartPlays { get; private set; }
        public int ReloadFinishPlays { get; private set; }
        private float nextDryFireTime = float.NegativeInfinity;
        public int ShotgunPlays { get; private set; }
        public int SlashPlays { get; private set; }
        public int ShotPlays { get; private set; }
        public int DashPlays { get; private set; }
        public int HitPlays { get; private set; }
        public int RailPlays { get; private set; }
        public int SyncPlays { get; private set; }
        public int RicochetPlays { get; private set; }

        private void Awake()
        {
            if (source == null) source = GetComponent<AudioSource>();
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (hitFlash == null) hitFlash = GetComponentInParent<PlayerHitFlash>();
            if (altFire == null) altFire = GetComponentInParent<PlayerAltFire>();
            if (bondSync == null) bondSync = GetComponentInParent<PlayerBondSync>();
            if (combat == null) combat = GetComponentInParent<PlayerCombatEvents>();
            if (energy == null) energy = GetComponentInParent<PlayerEnergyAmmo>();
            source.playOnAwake = false;

            if (shotClip == null)
            {
                shotVariants = new AudioClip[ShotVariantCount];
                for (int i = 0; i < ShotVariantCount; i++) { int v = i; shotVariants[i] = Cached("Shot" + v, () => SynthShot(v)); }
                shotClip = shotVariants[0];
            }
            else shotVariants = new[] { shotClip };
            if (dashClip == null) dashClip = Cached("SynthDash", SynthDash);
            if (hitClip == null) hitClip = Cached("SynthHit", SynthHit);
            if (railClip == null) railClip = Cached("SynthRail", SynthRail);
            if (syncClip == null) syncClip = Cached("SynthSync", SynthSync);
            if (ricochetClip == null) ricochetClip = Cached("SynthRicochet", SynthRicochet);
            if (shotgunClip == null) shotgunClip = Cached("SynthShotgun", SynthShotgun);
            if (slashClip == null) slashClip = Cached("SynthSlash", SynthSlash);
            if (comboClip == null) comboClip = Cached("SynthComboChime", SynthComboChime);
            if (crunchClip == null) crunchClip = Cached("SynthStaggerCrunch", SynthStaggerCrunch);
            if (dryFireClip == null) dryFireClip = Cached("SynthDryFire", SynthDryFire);
            if (concussionClip == null) concussionClip = Cached("SynthConcussion", SynthConcussion);
            if (whirlwindClip == null) whirlwindClip = Cached("SynthWhirlwind", SynthWhirlwind);
            if (reloadStartClip == null) reloadStartClip = Cached("SynthReloadStart", SynthReloadStart);
            if (reloadFinishClip == null) reloadFinishClip = Cached("SynthReloadFinish", SynthReloadFinish);
            if (perfectReloadClip == null) perfectReloadClip = Cached("SynthPerfectReload", SynthPerfectReload);
        }

        private void OnEnable()
        {
            if (shooter != null) { shooter.Fired += HandleShot; shooter.Slashed += HandleSlash; shooter.StaggerStruck += HandleStagger; }
            if (energy != null) { energy.DryFired += HandleDryFire; energy.ReloadStarted += HandleReloadStart; energy.ReloadFinished += HandleReloadFinish; energy.PerfectReloadTriggered += HandlePerfectReload; }
            if (motor != null) motor.DashStarted += HandleDash;
            if (hitFlash != null) hitFlash.Damaged += HandleHit;
            if (altFire != null) { altFire.Fired += HandleRail; altFire.Concussed += HandleConcussion; altFire.Whirled += HandleWhirlwind; }
            if (bondSync != null) bondSync.SyncTriggered += HandleSync;
            if (combat != null) combat.Ricocheted += HandleRicochet;
            PlayerCombatEvents.BondComboTriggered += HandleCombo;
        }

        private void OnDisable()
        {
            if (shooter != null) { shooter.Fired -= HandleShot; shooter.Slashed -= HandleSlash; shooter.StaggerStruck -= HandleStagger; }
            if (energy != null) { energy.DryFired -= HandleDryFire; energy.ReloadStarted -= HandleReloadStart; energy.ReloadFinished -= HandleReloadFinish; energy.PerfectReloadTriggered -= HandlePerfectReload; }
            if (motor != null) motor.DashStarted -= HandleDash;
            if (hitFlash != null) hitFlash.Damaged -= HandleHit;
            if (altFire != null) { altFire.Fired -= HandleRail; altFire.Concussed -= HandleConcussion; altFire.Whirled -= HandleWhirlwind; }
            if (bondSync != null) bondSync.SyncTriggered -= HandleSync;
            if (combat != null) combat.Ricocheted -= HandleRicochet;
            PlayerCombatEvents.BondComboTriggered -= HandleCombo;
        }

        private void HandleShot(PlayerProjectile _)
        {
            if (shooter != null && shooter.CurrentWeapon == TheBond.Shared.WeaponId.Shotgun)
            {
                ShotgunPlays++;
                Play(shotgunClip, shotgunVolume, pitchJitter * 0.5f);
                return;
            }
            ShotPlays++;
            Play(shotVariants[Random.Range(0, shotVariants.Length)], shotVolume, pitchJitter);
        }
        private void HandleSlash(MeleeSlash _) { SlashPlays++; Play(slashClip, slashVolume, pitchJitter * 1.5f); }
        private void HandleDash(Vector3 _) { DashPlays++; Play(dashClip, dashVolume, pitchJitter); }
        private void HandleHit(float _) { HitPlays++; Play(hitClip, hitVolume, pitchJitter); }
        private void HandleRail(RailShot _) { RailPlays++; Play(railClip, railVolume, pitchJitter * 0.4f); }
        private void HandleConcussion(ConcussionBlast _) { ConcussionPlays++; Play(concussionClip, concussionVolume, pitchJitter * 0.3f); }
        private void HandleWhirlwind(WhirlwindSlash _) { WhirlwindPlays++; Play(whirlwindClip, whirlwindVolume, pitchJitter); }
        private void HandleSync(BondSyncTier _) { SyncPlays++; Play(syncClip, syncVolume, 0f); }
        private void HandleStagger(MeleeSlash _) { CrunchPlays++; Play(crunchClip, crunchVolume, pitchJitter * 0.5f); }
        private void HandleDryFire(TheBond.Shared.WeaponId _)
        {
            if (Time.unscaledTime < nextDryFireTime) return;
            nextDryFireTime = Time.unscaledTime + dryFireRepeat;
            DryFirePlays++;
            Play(dryFireClip, dryFireVolume, pitchJitter);
        }
        private void HandleReloadStart() { ReloadStartPlays++; Play(reloadStartClip, reloadStartVolume, pitchJitter * 0.3f); }
        private void HandleReloadFinish() { ReloadFinishPlays++; Play(reloadFinishClip, reloadFinishVolume, 0f); }
        private void HandlePerfectReload() { PerfectReloadPlays++; Play(perfectReloadClip, perfectReloadVolume, 0f); }
        private void HandleCombo(TheBond.Shared.Health _, Vector3 __) { ComboPlays++; Play(comboClip, comboVolume, 0f); }
        private void HandleRicochet(Vector3 _) { RicochetPlays++; Play(ricochetClip, ricochetVolume, pitchJitter * 2f); }

        private void Play(AudioClip clip, float volume, float jitter)
        {
            if (clip == null || source == null) return;
            source.pitch = 1f + Random.Range(-jitter, jitter);
            source.PlayOneShot(clip, volume);
        }

        // Synthesized clips are deterministic, so they are rendered once per session and shared by every player
        // instance (respawns and tests no longer pay the synthesis cost / frame hitch on each spawn).
        private static readonly System.Collections.Generic.Dictionary<string, AudioClip> synthCache =
            new System.Collections.Generic.Dictionary<string, AudioClip>();

        private static AudioClip Cached(string key, System.Func<AudioClip> synth)
        {
            if (synthCache.TryGetValue(key, out AudioClip clip) && clip != null) return clip;
            clip = synth();
            synthCache[key] = clip;
            return clip;
        }

        // ---------- synthesized layered clips (deterministic, mono, 44.1 kHz) ----------

        private delegate float Layer(float t, float u, System.Random r);

        private static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
        private static float Sin(float phase) => Mathf.Sin(phase * 2f * Mathf.PI);
        /// <summary>One-pole low-pass coefficient for a cutoff in Hz.</summary>
        private static float Lp(float hz) => 1f - Mathf.Exp(-2f * Mathf.PI * hz / SampleRate);

        private static float[] Render(string seed, float seconds, Layer layer)
        {
            int n = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[n];
            var rng = new System.Random(seed.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                data[i] = layer(t, t / seconds, rng);
            }
            return data;
        }

        /// <summary>Small room: parallel feedback combs (damped) mixed under the dry signal.</summary>
        private static void Room(float[] data, float wet, float feedback, float damping, params float[] delaysMs)
        {
            var wetSum = new float[data.Length];
            foreach (float ms in delaysMs)
            {
                int d = Mathf.Max(1, Mathf.RoundToInt(ms * 0.001f * SampleRate));
                var buf = new float[d];
                float lp = 0f;
                int idx = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    float y = buf[idx];
                    lp += (y - lp) * damping;
                    buf[idx] = data[i] + lp * feedback;
                    idx = (idx + 1) % d;
                    wetSum[i] += y;
                }
            }
            float g = wet / delaysMs.Length;
            for (int i = 0; i < data.Length; i++) data[i] += wetSum[i] * g;
        }

        /// <summary>Soft-clips, fades the last few ms and normalizes to the given peak.</summary>
        private static AudioClip Finish(string name, float[] data, float peak, float drive = 1.2f)
        {
            float max = 0f;
            int fade = Mathf.Min(data.Length, SampleRate / 200);
            for (int i = 0; i < data.Length; i++)
            {
                float v = data[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
                float x = (float)System.Math.Tanh(v * drive);
                if (i >= data.Length - fade) x *= (data.Length - 1 - i) / (float)fade;
                data[i] = x;
                max = Mathf.Max(max, Mathf.Abs(x));
            }
            if (max > 0f) for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Pistol: sharp high-passed crack, mechanical bolt click ~35 ms later, tight sub-bass punch, a mid "bark"
        /// and a short damped room tail. Variants differ slightly in pitch and noise.
        /// </summary>
        public static AudioClip SynthShot(int variant = 0)
        {
            float tune = 1f + (variant - 1) * 0.045f;
            float subPhase = 0f, clickPhase = 0f, hpLp = 0f, barkLp = 0f, clickLp = 0f;
            float aHp = Lp(1800f), aBark = Lp(1400f * tune), aClick = Lp(5200f);
            float[] d = Render("SFX_PlayerShot_" + variant, 0.32f, (t, u, r) =>
            {
                float n = Noise(r);
                hpLp += (n - hpLp) * aHp;
                float crack = (n - hpLp) * Mathf.Exp(-t * 300f) * 1.1f;

                barkLp += (n - barkLp) * aBark;
                float bark = barkLp * Mathf.Exp(-t * 48f) * 2.2f;

                float subFreq = Mathf.Lerp(165f, 62f, Mathf.Clamp01(t / 0.09f)) * tune;
                subPhase += subFreq / SampleRate;
                float sub = (Sin(subPhase) + Sin(subPhase * 2f) * 0.18f) * Mathf.Exp(-t * 26f) * Mathf.Clamp01(t * 1500f);

                float tc = t - 0.034f;
                float click = 0f;
                if (tc > 0f)
                {
                    clickLp += (n - clickLp) * aClick;
                    clickPhase += 3150f * tune / SampleRate;
                    float env = Mathf.Exp(-tc * 520f);
                    click = (clickLp * 0.8f + Sin(clickPhase) * 0.5f) * env * 0.45f;
                    float tc2 = tc - 0.018f; // the slide settling back
                    if (tc2 > 0f) click += clickLp * Mathf.Exp(-tc2 * 700f) * 0.3f;
                }
                return crack + bark + sub * 0.95f + click;
            });
            Room(d, 0.3f, 0.42f, 0.35f, 19f, 27f, 33f, 41f);
            return Finish("SFX_PlayerShot_Synth_" + variant, d, 0.95f, 1.6f);
        }

        /// <summary>
        /// Shotgun: a wide crack, a heavy chest-thump boom, a low-mid "body" roar from several pellets, the pump
        /// rack ~0.32 s later (two metallic clacks) and a larger room tail.
        /// </summary>
        public static AudioClip SynthShotgun()
        {
            float boomPhase = 0f, hpLp = 0f, bodyLp = 0f, bodyLp2 = 0f, rackLp = 0f, rackPhase = 0f;
            float aHp = Lp(1500f), aBody = Lp(700f), aRack = Lp(4200f);
            float[] d = Render("SFX_PlayerShotgun", 0.62f, (t, u, r) =>
            {
                float n = Noise(r);
                hpLp += (n - hpLp) * aHp;
                float crack = (n - hpLp) * Mathf.Exp(-t * 160f) * 1.3f;

                bodyLp += (n - bodyLp) * aBody;
                bodyLp2 += (bodyLp - bodyLp2) * aBody;
                float body = bodyLp2 * Mathf.Exp(-t * 18f) * 5.5f;

                float boomFreq = Mathf.Lerp(120f, 42f, Mathf.Clamp01(t / 0.16f));
                boomPhase += boomFreq / SampleRate;
                float boom = (Sin(boomPhase) + Sin(boomPhase * 2f) * 0.25f) * Mathf.Exp(-t * 11f) * Mathf.Clamp01(t * 900f) * 1.25f;

                float rack = 0f;
                foreach (float at in new[] { 0.32f, 0.41f })
                {
                    float tr = t - at;
                    if (tr <= 0f) continue;
                    rackLp += (n - rackLp) * aRack;
                    rackPhase += 2650f / SampleRate;
                    rack += (rackLp * 0.9f + Sin(rackPhase) * 0.45f) * Mathf.Exp(-tr * 260f) * 0.5f;
                }
                return crack + body + boom + rack;
            });
            Room(d, 0.34f, 0.5f, 0.3f, 23f, 31f, 43f, 53f);
            return Finish("SFX_PlayerShotgun_Synth", d, 0.97f, 1.7f);
        }

        /// <summary>
        /// Blade slice: a fast band-passed air swish, a bright metallic ring (inharmonic partials, like a drawn
        /// edge) and a short high "shing" sweep. Lightly roomed.
        /// </summary>
        public static AudioClip SynthSlash()
        {
            float lp1 = 0f, lp2 = 0f, hp = 0f, p1 = 0f, p2 = 0f, p3 = 0f, sweep = 0f;
            float[] d = Render("SFX_PlayerSlash", 0.38f, (t, u, r) =>
            {
                float n = Noise(r);
                float swell = Mathf.Sin(Mathf.Clamp01(t / 0.14f) * Mathf.PI);
                float a = Lp(Mathf.Lerp(1400f, 7200f, swell));
                lp1 += (n - lp1) * a;
                lp2 += (lp1 - lp2) * a;
                hp += (lp2 - hp) * Lp(900f);
                float swish = (lp2 - hp) * swell * 2.6f;

                p1 += 3100f / SampleRate;
                p2 += 4870f / SampleRate;
                p3 += 7330f / SampleRate;
                float ringEnv = Mathf.Clamp01((t - 0.02f) * 400f) * Mathf.Exp(-Mathf.Max(0f, t - 0.02f) * 14f);
                float ring = (Sin(p1) + Sin(p2) * 0.55f + Sin(p3) * 0.3f) * ringEnv * 0.32f;

                sweep += Mathf.Lerp(5200f, 8800f, Mathf.Clamp01(t / 0.08f)) / SampleRate;
                float shing = Sin(sweep) * Mathf.Exp(-t * 40f) * 0.25f;
                return swish + ring + shing;
            });
            Room(d, 0.2f, 0.4f, 0.4f, 13f, 21f, 29f);
            return Finish("SFX_PlayerSlash_Synth", d, 0.9f, 1.15f);
        }

        /// <summary>Rail Piercer: electric charge zap, hard crack, deep falling boom, low rumble and a larger room.</summary>
        public static AudioClip SynthRail()
        {
            float zapPhase = 0f, boomPhase = 0f, hpLp = 0f, rumble = 0f, rumble2 = 0f;
            float aHp = Lp(2400f), aRumble = Lp(140f);
            float[] d = Render("SFX_PlayerRail", 0.9f, (t, u, r) =>
            {
                float n = Noise(r);
                hpLp += (n - hpLp) * aHp;
                float crack = (n - hpLp) * Mathf.Exp(-t * 110f) * 1.2f;

                float zapFreq = Mathf.Lerp(2600f, 280f, Mathf.Clamp01(t / 0.09f));
                zapPhase += zapFreq / SampleRate;
                float saw = (zapPhase % 1f) * 2f - 1f;
                float zap = saw * Mathf.Exp(-t * 34f) * 0.35f;

                float boomFreq = Mathf.Lerp(110f, 36f, Mathf.Clamp01(t / 0.35f));
                boomPhase += boomFreq / SampleRate;
                float boom = (Sin(boomPhase) + Sin(boomPhase * 0.5f) * 0.45f) * Mathf.Exp(-t * 5.5f) * Mathf.Clamp01(t * 600f) * 1.3f;

                rumble += (n - rumble) * aRumble;
                rumble2 += (rumble - rumble2) * aRumble;
                float rum = rumble2 * Mathf.Exp(-t * 4f) * 6f;
                return crack + zap + boom + rum;
            });
            Room(d, 0.38f, 0.6f, 0.25f, 37f, 49f, 61f, 73f);
            return Finish("SFX_PlayerRail_Synth", d, 0.97f, 1.4f);
        }

        /// <summary>Dash: band-limited air whoosh sweeping up then down, with an air-bass swell underneath.</summary>
        public static AudioClip SynthDash()
        {
            float lp1 = 0f, lp2 = 0f, hp = 0f, bassPhase = 0f;
            float[] d = Render("SFX_PlayerDash", 0.3f, (t, u, r) =>
            {
                float n = Noise(r);
                float swell = Mathf.Sin(Mathf.Clamp01(u * 1.15f) * Mathf.PI);
                float cutoff = Mathf.Lerp(500f, 3800f, swell);
                float a = Lp(cutoff);
                lp1 += (n - lp1) * a;
                lp2 += (lp1 - lp2) * a;
                hp += (lp2 - hp) * Lp(220f);
                float air = (lp2 - hp) * swell * 2.4f;

                bassPhase += Mathf.Lerp(78f, 44f, u) / SampleRate;
                float bass = Sin(bassPhase) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u * Mathf.PI)), 1.5f) * 0.7f;
                return air + bass;
            });
            return Finish("SFX_PlayerDash_Synth", d, 0.9f, 1.1f);
        }

        /// <summary>Bond Sync: rising harmonic stack with a shimmer tremolo, a sub swell and a light room.</summary>
        public static AudioClip SynthSync()
        {
            float phase = 0f, subPhase = 0f;
            float[] d = Render("SFX_PlayerSync", 1.0f, (t, u, r) =>
            {
                float f = Mathf.Lerp(220f, 330f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 2f)));
                phase += f / SampleRate;
                float stack = Sin(phase) + Sin(phase * 2f) * 0.5f + Sin(phase * 3f) * 0.33f + Sin(phase * 5f) * 0.18f + Sin(phase * 8f) * 0.08f;
                float shimmer = 0.75f + 0.25f * Mathf.Sin(t * 2f * Mathf.PI * 13f);
                float env = Mathf.Clamp01(t / 0.06f) * Mathf.Exp(-Mathf.Max(0f, t - 0.25f) * 4.2f);
                subPhase += 55f / SampleRate;
                float sub = Sin(subPhase) * Mathf.Clamp01(t / 0.1f) * Mathf.Exp(-t * 3f) * 0.6f;
                return stack * shimmer * env * 0.45f + sub + Noise(r) * Mathf.Exp(-t * 60f) * 0.15f;
            });
            Room(d, 0.3f, 0.55f, 0.3f, 29f, 43f, 57f);
            return Finish("SFX_PlayerSync_Synth", d, 0.9f, 1.05f);
        }

        /// <summary>
        /// Concussion Blast: a dull compressed-air thud, a falling sub-bass boom with a long low rumble and a brief
        /// high air rip, in a big damped room.
        /// </summary>
        public static AudioClip SynthConcussion()
        {
            float boom = 0f, lp = 0f, lp2 = 0f, hpLp = 0f, rumble = 0f, rumble2 = 0f;
            float aLp = Lp(900f), aHp = Lp(3000f), aRumble = Lp(90f);
            float[] d = Render("SFX_PlayerConcussion", 1.25f, (t, u, r) =>
            {
                float n = Noise(r);
                lp += (n - lp) * aLp;
                lp2 += (lp - lp2) * aLp;
                float thud = lp2 * Mathf.Exp(-t * 26f) * 5f;
                hpLp += (n - hpLp) * aHp;
                float rip = (n - hpLp) * Mathf.Exp(-t * 60f) * 0.5f;
                boom += Mathf.Lerp(78f, 26f, Mathf.Clamp01(t / 0.5f)) / SampleRate;
                float sub = (Sin(boom) + Sin(boom * 0.5f) * 0.6f) * Mathf.Exp(-t * 3.6f) * Mathf.Clamp01(t * 400f) * 1.5f;
                rumble += (n - rumble) * aRumble;
                rumble2 += (rumble - rumble2) * aRumble;
                float rum = rumble2 * Mathf.Exp(-t * 2.6f) * 9f;
                return thud + rip + sub + rum;
            });
            Room(d, 0.42f, 0.66f, 0.3f, 41f, 57f, 71f, 89f);
            return Finish("SFX_PlayerConcussion_Synth", d, 0.98f, 1.5f);
        }

        /// <summary>
        /// Whirlwind: band-passed air spun around by a fast tremolo (three quick passes) with a rising plasma hum.
        /// </summary>
        public static AudioClip SynthWhirlwind()
        {
            float lp = 0f, hp = 0f, hum = 0f;
            float[] d = Render("SFX_PlayerWhirlwind", 0.55f, (t, u, r) =>
            {
                float n = Noise(r);
                float cutoff = Mathf.Lerp(900f, 3800f, Mathf.Sin(u * Mathf.PI));
                lp += (n - lp) * Lp(cutoff);
                hp += (lp - hp) * Lp(350f);
                float air = (lp - hp) * (0.55f + 0.45f * Mathf.Sin(t * 2f * Mathf.PI * 11f)) * Mathf.Sin(u * Mathf.PI) * 2.2f;
                hum += Mathf.Lerp(180f, 420f, u) / SampleRate;
                float plasma = (Sin(hum) + Sin(hum * 2.01f) * 0.4f) * Mathf.Sin(u * Mathf.PI) * 0.25f;
                return air + plasma;
            });
            Room(d, 0.2f, 0.45f, 0.4f, 23f, 37f);
            return Finish("SFX_PlayerWhirlwind_Synth", d, 0.9f, 1.15f);
        }

        /// <summary>
        /// Stagger crunch: a deep body thump, a gritty bone/armour crack (band-passed noise bursts) and a low metallic
        /// ring, layered under the blade slice for hits on staggered bosses.
        /// </summary>
        public static AudioClip SynthStaggerCrunch()
        {
            float thump = 0f, ring = 0f, lp = 0f, hp = 0f;
            float aLp = Lp(1800f), aHp = Lp(300f);
            float[] d = Render("SFX_PlayerStaggerCrunch", 0.42f, (t, u, r) =>
            {
                thump += Mathf.Lerp(95f, 42f, Mathf.Clamp01(t / 0.12f)) / SampleRate;
                float body = Sin(thump) * Mathf.Exp(-t * 16f) * 0.9f;
                float n = Noise(r);
                lp += (n - lp) * aLp;
                hp += (lp - hp) * aHp;
                float grit = lp - hp;
                float bursts = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float tk = t - k * 0.013f;
                    if (tk >= 0f) bursts += Mathf.Exp(-tk * 120f);
                }
                ring += 310f / SampleRate;
                float metal = (Sin(ring) + Sin(ring * 2.41f) * 0.5f) * Mathf.Exp(-t * 9f) * 0.22f;
                return body + grit * bursts * 1.4f + metal;
            });
            Room(d, 0.18f, 0.45f, 0.35f, 19f, 31f);
            return Finish("SFX_PlayerStaggerCrunch_Synth", d, 0.95f, 1.6f);
        }

        /// <summary>Dry fire: a crisp, dry mechanical double click (hammer on empty) with no blast or tail.</summary>
        public static AudioClip SynthDryFire()
        {
            float hp = 0f, prev = 0f, tick = 0f;
            float aHp = Lp(2500f);
            float[] d = Render("SFX_PlayerDryFire", 0.09f, (t, u, r) =>
            {
                float n = Noise(r);
                hp += (n - hp) * aHp;
                float bright = n - hp;
                float click = Mathf.Exp(-t * 900f) + Mathf.Exp(-Mathf.Max(0f, t - 0.022f) * 700f) * (t >= 0.022f ? 0.6f : 0f);
                tick += 3400f / SampleRate;
                float body = Sin(tick) * Mathf.Exp(-t * 260f) * 0.35f;
                float v = bright * click * 0.9f + body;
                float diff = v - prev; prev = v;
                return v * 0.7f + diff * 0.3f;
            });
            return Finish("SFX_PlayerDryFire_Synth", d, 0.6f, 1.1f);
        }

        /// <summary>
        /// Reload start (~0.18 s): a soft filtered vent hiss as the energy cell opens, a magnetic click at ~25 ms and a
        /// low charge hum that rises in pitch and swells toward the end.
        /// </summary>
        public static AudioClip SynthReloadStart()
        {
            float lp = 0f, hp = 0f, hum = 0f, hum2 = 0f, tick = 0f;
            float aLp = Lp(3200f), aHp = Lp(600f);
            float[] d = Render("SFX_PlayerReloadStart", 0.18f, (t, u, r) =>
            {
                float n = Noise(r);
                lp += (n - lp) * aLp;
                hp += (lp - hp) * aHp;
                float vent = (lp - hp) * Mathf.Exp(-t * 28f) * Mathf.Clamp01(t / 0.006f) * 0.55f;
                float ct = t - 0.025f;
                float click = 0f;
                if (ct >= 0f)
                {
                    tick += 2100f / SampleRate;
                    click = (Noise(r) * 0.6f + Sin(tick) * 0.7f) * Mathf.Exp(-ct * 520f);
                }
                float f = Mathf.Lerp(180f, 420f, u * u);
                hum += f / SampleRate;
                hum2 += f * 2.01f / SampleRate;
                float swell = Mathf.Clamp01((t - 0.02f) / 0.1f) * (0.6f + 0.4f * u);
                float charge = (Sin(hum) + Sin(hum2) * 0.25f) * swell * 0.32f;
                return vent + click * 0.75f + charge;
            });
            return Finish("SFX_PlayerReloadStart_Synth", d, 0.7f, 1.15f);
        }

        /// <summary>
        /// Reload finish (~0.20 s): a crisp metallic lock-in click (two partials) and a bright cyan harmonic ready chime
        /// (E6 over B5 with a soft octave shimmer), with a tiny room.
        /// </summary>
        public static AudioClip SynthReloadFinish()
        {
            float hp = 0f, m1 = 0f, m2 = 0f, c1 = 0f, c2 = 0f, c3 = 0f;
            float aHp = Lp(3000f);
            float[] d = Render("SFX_PlayerReloadFinish", 0.2f, (t, u, r) =>
            {
                float n = Noise(r);
                hp += (n - hp) * aHp;
                m1 += 3150f / SampleRate;
                m2 += 4870f / SampleRate;
                float clickEnv = Mathf.Exp(-t * 380f);
                float click = ((n - hp) * 0.8f + Sin(m1) * 0.6f + Sin(m2) * 0.35f) * clickEnv;
                float ct = Mathf.Max(0f, t - 0.012f);
                c1 += 1318.5f / SampleRate;
                c2 += 987.8f / SampleRate;
                c3 += 2637f / SampleRate;
                float env = Mathf.Clamp01(ct / 0.004f) * Mathf.Exp(-ct * 17f) * (t >= 0.012f ? 1f : 0f);
                float chime = (Sin(c1) * 0.55f + Sin(c2) * 0.35f + Sin(c3) * 0.18f * Mathf.Exp(-ct * 30f)) * env;
                return click * 0.9f + chime * 0.6f;
            });
            Room(d, 0.15f, 0.35f, 0.4f, 13f, 19f);
            return Finish("SFX_PlayerReloadFinish_Synth", d, 0.8f, 1.05f);
        }

        /// <summary>
        /// Perfect Reload (~0.5 s): a hard metallic latch strike, then a bright golden power-up chime - a fast rising
        /// E6 -> B6 -> E7 arpeggio of bell tones with inharmonic metallic partials (x2.76, x5.4) over a warm E5 bed,
        /// a fizzing high shimmer and a short bright room.
        /// </summary>
        public static AudioClip SynthPerfectReload()
        {
            float hp = 0f, k1 = 0f, k2 = 0f, b = 0f, bed = 0f, sh = 0f;
            float aHp = Lp(2600f);
            float[] d = Render("SFX_PlayerPerfectReload", 0.5f, (t, u, r) =>
            {
                float n = Noise(r);
                hp += (n - hp) * aHp;
                k1 += 3520f / SampleRate;
                k2 += 5280f / SampleRate;
                float strike = ((n - hp) * 0.7f + Sin(k1) * 0.55f + Sin(k2) * 0.3f) * Mathf.Exp(-t * 300f);

                // Rising arpeggio: each note re-strikes the bell envelope.
                float noteT; float f;
                if (t < 0.045f) { f = 1318.5f; noteT = t; }
                else if (t < 0.09f) { f = 1975.5f; noteT = t - 0.045f; }
                else { f = 2637f; noteT = t - 0.09f; }
                b += f / SampleRate;
                float decay = t < 0.09f ? 22f : 6.5f;
                float bellEnv = Mathf.Clamp01(noteT / 0.003f) * Mathf.Exp(-noteT * decay);
                float bell = (Sin(b) + Sin(b * 2.76f) * 0.32f + Sin(b * 5.4f) * 0.12f * Mathf.Exp(-noteT * 25f)) * bellEnv;

                bed += 659.25f / SampleRate;
                float warm = (Sin(bed) + Sin(bed * 1.5f) * 0.4f) * Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 5.5f) * 0.35f;

                sh += 5274f / SampleRate;
                float shimmer = Sin(sh) * (0.55f + 0.45f * Mathf.Sin(t * 2f * Mathf.PI * 37f))
                                * Mathf.Clamp01((t - 0.08f) / 0.03f) * Mathf.Exp(-Mathf.Max(0f, t - 0.08f) * 9f) * 0.16f;
                return strike * 0.8f + bell * 0.6f + warm + shimmer;
            });
            Room(d, 0.22f, 0.48f, 0.3f, 17f, 29f, 41f);
            return Finish("SFX_PlayerPerfectReload_Synth", d, 0.85f, 1.05f);
        }

        /// <summary>
        /// Bond Combo chime: an electric shock crack, then a bright rising two-note bell (cyan) over a warm fifth (amber),
        /// with a short shimmer tail.
        /// </summary>
        public static AudioClip SynthComboChime()
        {
            float p1 = 0f, p2 = 0f, p3 = 0f;
            float[] d = Render("SFX_PlayerBondCombo", 0.75f, (t, u, r) =>
            {
                float crack = Noise(r) * Mathf.Exp(-t * 90f) * 0.6f;
                float f1 = t < 0.07f ? 880f : 1318.5f;
                p1 += f1 / SampleRate;
                p2 += 659.25f / SampleRate;
                p3 += 2637f / SampleRate;
                float bell = (Sin(p1) + Sin(p1 * 2.76f) * 0.3f) * Mathf.Exp(-Mathf.Max(0f, t - (t < 0.07f ? 0f : 0.07f)) * 6.5f);
                float warm = Sin(p2) * Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 4.5f) * 0.45f;
                float sparkle = Sin(p3) * Mathf.Exp(-t * 14f) * 0.2f * (0.6f + 0.4f * Mathf.Sin(t * 2f * Mathf.PI * 31f));
                return crack + bell * 0.55f + warm + sparkle;
            });
            Room(d, 0.25f, 0.5f, 0.3f, 23f, 37f, 51f);
            return Finish("SFX_PlayerBondCombo_Synth", d, 0.85f, 1.05f);
        }

        /// <summary>Ricochet: noise tick plus inharmonic metallic partials with a slight falling (doppler) pitch.</summary>
        public static AudioClip SynthRicochet()
        {
            float p1 = 0f, p2 = 0f, p3 = 0f;
            float[] d = Render("SFX_PlayerRicochet", 0.35f, (t, u, r) =>
            {
                float bend = Mathf.Lerp(1f, 0.82f, u);
                p1 += 2350f * bend / SampleRate;
                p2 += 3720f * bend / SampleRate;
                p3 += 5180f * bend / SampleRate;
                float ring = Sin(p1) * Mathf.Exp(-t * 11f) + Sin(p2) * Mathf.Exp(-t * 16f) * 0.6f + Sin(p3) * Mathf.Exp(-t * 24f) * 0.4f;
                float tick = Noise(r) * Mathf.Exp(-t * 400f);
                return ring * 0.55f + tick * 0.8f;
            });
            Room(d, 0.18f, 0.4f, 0.4f, 17f, 23f);
            return Finish("SFX_PlayerRicochet_Synth", d, 0.85f, 1.1f);
        }

        /// <summary>Damage: falling low thud, a short crunch and a cloth/armour slap.</summary>
        public static AudioClip SynthHit()
        {
            float phase = 0f, lp = 0f;
            float[] d = Render("SFX_PlayerHit", 0.18f, (t, u, r) =>
            {
                float freq = Mathf.Lerp(170f, 55f, u);
                phase += freq / SampleRate;
                float thud = Sin(phase) * Mathf.Exp(-t * 22f);
                float n = Noise(r);
                lp += (n - lp) * Lp(900f);
                float crunch = n * Mathf.Exp(-t * 60f) * 0.4f + lp * Mathf.Exp(-t * 30f) * 1.2f;
                return thud + crunch;
            });
            return Finish("SFX_PlayerHit_Synth", d, 0.9f, 1.2f);
        }
    }
}
