using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// The digital partner automatically zaps the nearest living Digital-domain Health in range.
    /// Only Digital damage is dealt, so physical enemies and the player are never affected.
    /// </summary>
    public class PartnerAutoAttack : MonoBehaviour
    {
        [SerializeField, Min(0f)] float range = 6f;
        [SerializeField, Min(0f)] float damage = 25f;
        [SerializeField, Min(0.05f)] float attackInterval = 0.6f;
        [Tooltip("Optional: the partner's own Health, excluded from targeting.")]
        [SerializeField] Health ownHealth;
        [SerializeField] PartnerFollower follower;
        [SerializeField] LineRenderer beam;
        [Tooltip("How long the beam stays visible. It tracks the target and thins out over this time.")]
        [SerializeField, Min(0f)] float beamDuration = 0.18f;
        [Tooltip("Beam width multiplier at the moment of the hit; shrinks to 0 by the end of beamDuration.")]
        [SerializeField, Min(0f)] float beamStartWidth = 1.6f;
        [SerializeField] Vector3 beamTargetOffset = new Vector3(0f, 0.9f, 0f);
        [Tooltip("Optional: plays the digital zap when an attack lands.")]
        [SerializeField] CombatAudio combatAudio;
        [SerializeField] Vector3 beamOriginOffset = new Vector3(0f, 1.2f, 0f);

        [Header("Twin beam / Resonance Surge")]
        [Tooltip("Upgrade: each attack also zaps the second-nearest digital target.")]
        [SerializeField] bool twinBeamEnabled = false;
        [Tooltip("Material of the Resonance Surge shockwave ring (cyan glow).")]
        [SerializeField] Material surgeRingMaterial;
        [SerializeField] Color surgeRingColor = new Color(0.45f, 1f, 1f, 1f);
        [Tooltip("Physical enemies caught by the surge move at this speed fraction...")]
        [SerializeField, Range(0f, 1f)] float surgeSlowMultiplier = 0.45f;
        [Tooltip("...for this long.")]
        [SerializeField, Min(0f)] float surgeSlowDuration = 1.5f;

        [Header("Pulse Nova (autonomous skill)")]
        [Tooltip("When enough living digital enemies crowd the partner, it emits a cyan shockwave.")]
        [SerializeField] bool pulseNovaEnabled = true;
        [SerializeField, Min(0.1f)] float pulseNovaCooldown = 7f;
        [SerializeField, Min(0.1f)] float pulseNovaRadius = 4.8f;
        [SerializeField, Min(0f)] float pulseNovaDamage = 30f;
        [SerializeField, Min(1)] int pulseNovaMinTargets = 2;
        [Tooltip("Pulse Nova arms this long after the partner spawns, so it never fires on the very first frame of a fight.")]
        [SerializeField, Min(0f)] float pulseNovaInitialDelay = 1.5f;
        [SerializeField] Color pulseNovaColor = new Color(0.35f, 1f, 1f, 1f);

        [Header("Chain Arc (autonomous skill)")]
        [Tooltip("Every Nth accepted primary shot also arcs to a second digital enemy near the first.")]
        [SerializeField] bool chainArcEnabled = true;
        [SerializeField, Min(1)] int chainArcEveryNthShot = 4;
        [SerializeField, Min(0.1f)] float chainArcRange = 5.5f;
        [SerializeField, Min(0f)] float chainArcDamage = 22f;
        [SerializeField, Min(0.01f)] float chainArcDuration = 0.22f;
        [SerializeField] Color chainArcColor = new Color(0.55f, 1f, 1f, 1f);
        [SerializeField, Min(0f)] float chainArcWidth = 0.12f;

        const DamageDomain AttackDomain = DamageDomain.Digital;
        readonly Collider[] _buffer = new Collider[32];
        float _nextAttackTime;
        float _beamOffTime;
        Transform _beamTarget;
        Vector3 _beamEndPoint;

        public Health CurrentTarget { get; private set; }

        [Header("Buff / debuff visual")]
        [Tooltip("Partner glow light tinted by SetBuffVisual. Empty = child named GlowLight.")]
        [SerializeField] Light buffLight;
        [SerializeField] Color boostedLightColor = new Color(0.55f, 1f, 1f);
        [SerializeField, Min(0f)] float boostedLightScale = 1.7f;
        [SerializeField] Color debuffedLightColor = new Color(1f, 0.25f, 0.45f);
        [SerializeField, Min(0f)] float debuffedLightScale = 0.55f;
        [SerializeField, Min(0f)] float boostedBeamWidthScale = 1.35f;
        [SerializeField, Min(0f)] float debuffedBeamWidthScale = 0.6f;

        float _damageMultiplier = 1f, _fireRateMultiplier = 1f, _rangeMultiplier = 1f;
        Color _baseLightColor;
        float _baseLightIntensity;
        Gradient _baseBeamGradient;

        /// <summary>Runtime damage scale for upgrades/Bond buffs (1 = authored damage, never below 0).</summary>
        public float DamageMultiplier { get => _damageMultiplier; set => _damageMultiplier = Mathf.Max(0f, value); }
        /// <summary>Runtime attack-rate scale: 2 attacks twice as often (clamped to at least 0.05).</summary>
        public float FireRateMultiplier { get => _fireRateMultiplier; set => _fireRateMultiplier = Mathf.Max(0.05f, value); }
        /// <summary>Runtime targeting-range scale (never below 0).</summary>
        public float RangeMultiplier { get => _rangeMultiplier; set => _rangeMultiplier = Mathf.Max(0f, value); }

        public float EffectiveDamage => damage * _damageMultiplier;
        public float EffectiveInterval => attackInterval / _fireRateMultiplier;
        public float EffectiveRange => range * _rangeMultiplier;

        public bool IsBoosted { get; private set; }
        public bool IsDebuffed { get; private set; }

        /// <summary>
        /// Visual state for buffs/debuffs: boosted = brighter cyan glow and wider beam; debuffed =
        /// dim red-magenta glitch glow and thin beam; both = debuff look wins. Stats are separate
        /// (set the multipliers); this only changes how the partner reads.
        /// </summary>
        public void SetBuffVisual(bool boosted, bool debuffed)
        {
            IsBoosted = boosted;
            IsDebuffed = debuffed;
            if (buffLight != null)
            {
                buffLight.color = debuffed ? debuffedLightColor : boosted ? boostedLightColor : _baseLightColor;
                buffLight.intensity = _baseLightIntensity * (debuffed ? debuffedLightScale : boosted ? boostedLightScale : 1f);
            }
            if (beam != null && _baseBeamGradient != null)
            {
                if (!debuffed && !boosted) { beam.colorGradient = _baseBeamGradient; return; }
                Color tint = debuffed ? debuffedLightColor : Color.white;
                var g = new Gradient();
                var keys = _baseBeamGradient.colorKeys;
                for (int i = 0; i < keys.Length; i++) keys[i].color = Color.Lerp(keys[i].color, tint, debuffed ? 0.6f : 0.35f);
                g.SetKeys(keys, _baseBeamGradient.alphaKeys);
                beam.colorGradient = g;
            }
        }

        float BeamWidthScale => IsDebuffed ? debuffedBeamWidthScale : IsBoosted ? boostedBeamWidthScale : 1f;

        /// <summary>Raised after each accepted hit (the beam and zap play at the same moment).</summary>
        public event System.Action<Health> Attacked;

        /// <summary>Number of accepted hits (for tests and debugging).</summary>
        public int SuccessfulAttacks { get; private set; }

        /// <summary>Raised when a partner beam or surge kills a digital enemy (for Tether Siphon etc.).</summary>
        public event System.Action<Health> PartnerKillReward;
        /// <summary>Raised when a Resonance Surge goes off (for visuals).</summary>
        public event System.Action<float> SurgeTriggered;

        public int Kills { get; private set; }
        public int SurgeCount { get; private set; }

        /// <summary>When true, every attack also hits a second digital target in range.</summary>
        public bool TwinBeamEnabled { get => twinBeamEnabled; set => twinBeamEnabled = value; }
        public Health SecondTarget { get; private set; }
        public bool IsTwinBeamVisible => _twinBeam != null && _twinBeam.enabled;

        float _disruptedUntil = -1f;
        /// <summary>True while a disruptor pulse stops the partner from attacking.</summary>
        public bool IsDisrupted => Time.time < _disruptedUntil;

        /// <summary>A disruption pulse: no attacks for <paramref name="seconds"/>. Never damages the partner.</summary>
        public void Disrupt(float seconds)
        {
            _disruptedUntil = Mathf.Max(_disruptedUntil, Time.time + Mathf.Max(0f, seconds));
        }

        float _offlineUntil = -1f;
        /// <summary>True while the partner is knocked offline (Last Stand): no attacks, dimmed core and tether.</summary>
        public bool IsOffline => Time.time < _offlineUntil;
        public float OfflineRemaining => Mathf.Max(0f, _offlineUntil - Time.time);
        /// <summary>Raised when the partner goes offline (true) and when it comes back (false).</summary>
        public event System.Action<bool> OfflineChanged;
        bool _wasOffline;

        /// <summary>
        /// Takes the partner offline for <paramref name="seconds"/> (12 s by default, for Last Stand): attacks
        /// pause, beams hide, and the SurrealCore and Bond tether dim until it recovers. Never damages it.
        /// Calling again extends to the later end time; 0 brings it back immediately.
        /// </summary>
        public void SetOffline(float seconds = 12f)
        {
            _offlineUntil = seconds <= 0f ? -1f : Mathf.Max(_offlineUntil, Time.time + seconds);
            ApplyOffline(IsOffline);
        }

        void ApplyOffline(bool offline)
        {
            if (offline == _wasOffline) return;
            _wasOffline = offline;
            if (offline)
            {
                CurrentTarget = null;
                SecondTarget = null;
                if (beam != null) beam.enabled = false;
                if (_twinBeam != null) _twinBeam.enabled = false;
                if (_chainArc != null) _chainArc.enabled = false;
            }
            foreach (var core in GetComponentsInChildren<PartnerSurrealCoreMotion>(true)) core.SetDimmed(offline);
            foreach (var tether in GetComponentsInChildren<PartnerBondTether>(true)) tether.SetDimmed(offline);
            OfflineChanged?.Invoke(offline);
        }

        LineRenderer _twinBeam;
        float _twinOffTime;
        Transform _twinTarget;
        Vector3 _twinEndPoint;
        readonly Collider[] _surgeBuffer = new Collider[64];

        /// <summary>
        /// Resonance Surge: an expanding cyan shockwave. Every living Digital enemy within
        /// <paramref name="radius"/> takes <paramref name="digitalDamage"/> Digital damage; Physical
        /// enemies (anything with an EnemyPursuer) are briefly slowed, never damaged. Returns the
        /// number of digital enemies hit.
        /// </summary>
        public int TriggerResonanceSurge(float radius, float digitalDamage)
        {
            SurgeCount++;
            Vector3 center = transform.position;
            int hits = 0;
            int n = Physics.OverlapSphereNonAlloc(center, radius, _surgeBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var seen = new System.Collections.Generic.HashSet<Health>();
            for (int i = 0; i < n; i++)
            {
                Health h = _surgeBuffer[i] != null ? _surgeBuffer[i].GetComponentInParent<Health>() : null;
                if (h == null || !seen.Add(h) || h == ownHealth || h.gameObject == gameObject || h.IsDead) continue;
                if (h.Domain == AttackDomain)
                {
                    if (h.TryDamage(digitalDamage, AttackDomain))
                    {
                        hits++;
                        if (h.IsDead) RewardKill(h);
                    }
                }
                else
                {
                    var pursuer = h.GetComponent<TheBond.Enemies.EnemyPursuer>();
                    if (pursuer != null) pursuer.ApplySlow(surgeSlowMultiplier, surgeSlowDuration);
                }
            }
            Material mat = surgeRingMaterial != null ? surgeRingMaterial : beam != null ? beam.sharedMaterial : null;
            ExpandingRing.Spawn(center, radius, 0.45f, surgeRingColor, 0.35f, mat);
            if (combatAudio != null) combatAudio.Play(CombatSfx.ResonanceSurge);
            SurgeTriggered?.Invoke(radius);
            return hits;
        }

        // ---------------- Pulse Nova ----------------

        float _nextPulseNovaTime;
        readonly Collider[] _novaBuffer = new Collider[64];
        readonly System.Collections.Generic.List<Health> _novaTargets = new System.Collections.Generic.List<Health>();

        public bool PulseNovaEnabled { get => pulseNovaEnabled; set => pulseNovaEnabled = value; }
        public float PulseNovaRadius => pulseNovaRadius;
        public float PulseNovaCooldown => pulseNovaCooldown;
        public int PulseNovaCount { get; private set; }
        public int LastPulseNovaHits { get; private set; }
        /// <summary>Seconds until Pulse Nova is ready again (0 = ready).</summary>
        public float PulseNovaCooldownRemaining => Mathf.Max(0f, _nextPulseNovaTime - Time.time);
        /// <summary>Raised when a Pulse Nova goes off, with the number of digital enemies it hit.</summary>
        public event System.Action<int> PulseNovaTriggered;

        void CollectNovaTargets()
        {
            _novaTargets.Clear();
            int n = Physics.OverlapSphereNonAlloc(transform.position, pulseNovaRadius, _novaBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                Collider c = _novaBuffer[i];
                _novaBuffer[i] = null;
                Health h = c != null ? c.GetComponentInParent<Health>() : null;
                if (h == null || !h.isActiveAndEnabled || !IsValidTarget(h) || h.gameObject == gameObject || _novaTargets.Contains(h)) continue;
                if (FlatMotion.FlatDistance(transform.position, h.transform.position) > pulseNovaRadius) continue;
                _novaTargets.Add(h);
            }
        }

        void TryAutoPulseNova()
        {
            if (!pulseNovaEnabled || Time.time < _nextPulseNovaTime) return;
            CollectNovaTargets();
            if (_novaTargets.Count < pulseNovaMinTargets) return;
            FirePulseNova();
        }

        /// <summary>
        /// Fires Pulse Nova now (ignores the cooldown and the crowd check, but restarts the cooldown): a bright
        /// cyan ring that deals Pulse Nova damage (Digital) to every living digital enemy in range. Returns the hits.
        /// </summary>
        public int TriggerPulseNova()
        {
            CollectNovaTargets();
            return FirePulseNova();
        }

        int FirePulseNova()
        {
            _nextPulseNovaTime = Time.time + pulseNovaCooldown;
            PulseNovaCount++;
            int hits = 0;
            float amount = pulseNovaDamage * _damageMultiplier;
            for (int i = 0; i < _novaTargets.Count; i++)
            {
                Health h = _novaTargets[i];
                if (h == null || h.IsDead) continue;
                if (h.TryDamage(amount, AttackDomain))
                {
                    hits++;
                    if (h.IsDead) RewardKill(h);
                }
            }
            _novaTargets.Clear();
            LastPulseNovaHits = hits;
            Material mat = surgeRingMaterial != null ? surgeRingMaterial : beam != null ? beam.sharedMaterial : null;
            ExpandingRing.Spawn(transform.position, pulseNovaRadius, 0.4f, pulseNovaColor, 0.42f, mat);
            ExpandingRing.Spawn(transform.position, pulseNovaRadius * 0.6f, 0.3f, Color.white, 0.18f, mat); // bright inner flash
            if (combatAudio != null) combatAudio.Play(CombatSfx.ResonanceSurge);
            PulseNovaTriggered?.Invoke(hits);
            return hits;
        }

        // ---------------- Chain Arc ----------------

        LineRenderer _chainArc;
        float _chainArcOffTime;
        Transform _chainFrom, _chainTo;
        Vector3 _chainFromPoint, _chainToPoint;
        const int ChainArcPoints = 9;

        public bool ChainArcEnabled { get => chainArcEnabled; set => chainArcEnabled = value; }
        /// <summary>Accepted primary-beam hits (Chain Arc fires on every Nth one).</summary>
        public int PrimaryShotCount { get; private set; }
        public int ChainArcCount { get; private set; }
        public Health LastChainArcTarget { get; private set; }
        public bool IsChainArcVisible => _chainArc != null && _chainArc.enabled;
        /// <summary>Raised when a Chain Arc lands: (primary target, arc target).</summary>
        public event System.Action<Health, Health> ChainArcTriggered;

        void TryChainArc(Health first)
        {
            if (!chainArcEnabled || chainArcEveryNthShot <= 0 || PrimaryShotCount % chainArcEveryNthShot != 0) return;
            Vector3 from = first.transform.position;
            Health second = CombatTargeting.FindNearest<Health>(from, chainArcRange, _buffer, h => IsValidTarget(h) && h != first);
            if (second == null || !second.TryDamage(chainArcDamage * _damageMultiplier, AttackDomain)) return;
            ChainArcCount++;
            LastChainArcTarget = second;
            ShowChainArc(first.transform, second.transform);
            if (combatAudio != null) combatAudio.Play(CombatSfx.DigitalZap);
            ChainArcTriggered?.Invoke(first, second);
            if (second.IsDead) RewardKill(second);
        }

        void EnsureChainArcLine()
        {
            if (_chainArc != null) return;
            var go = new GameObject("ChainArc");
            go.transform.SetParent(transform, false);
            _chainArc = go.AddComponent<LineRenderer>();
            _chainArc.sharedMaterial = beam != null ? beam.sharedMaterial : null;
            _chainArc.useWorldSpace = true;
            _chainArc.positionCount = ChainArcPoints;
            _chainArc.numCapVertices = 2;
            _chainArc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _chainArc.receiveShadows = false;
            _chainArc.enabled = false;
        }

        void ShowChainArc(Transform from, Transform to)
        {
            EnsureChainArcLine();
            _chainFrom = from;
            _chainTo = to;
            _chainFromPoint = from.position + beamTargetOffset;
            _chainToPoint = to.position + beamTargetOffset;
            _chainArcOffTime = Time.time + chainArcDuration;
            _chainArc.startColor = chainArcColor;
            _chainArc.endColor = Color.Lerp(chainArcColor, Color.white, 0.5f);
            _chainArc.enabled = true;
            UpdateChainArc();
        }

        void UpdateChainArc()
        {
            if (_chainArc == null || !_chainArc.enabled) return;
            float remaining = _chainArcOffTime - Time.time;
            if (remaining <= 0f) { _chainArc.enabled = false; _chainFrom = _chainTo = null; return; }
            if (_chainFrom != null) _chainFromPoint = _chainFrom.position + beamTargetOffset;
            if (_chainTo != null) _chainToPoint = _chainTo.position + beamTargetOffset;
            Vector3 span = _chainToPoint - _chainFromPoint;
            Vector3 side = Vector3.Cross(Vector3.up, span).normalized;
            float jag = Mathf.Min(0.45f, span.magnitude * 0.12f);
            for (int i = 0; i < ChainArcPoints; i++)
            {
                float t = i / (float)(ChainArcPoints - 1);
                Vector3 p = _chainFromPoint + span * t;
                if (i > 0 && i < ChainArcPoints - 1) // crisp electric zig-zag, re-rolled every frame
                    p += side * Random.Range(-jag, jag) + Vector3.up * Random.Range(-jag, jag) * 0.5f;
                _chainArc.SetPosition(i, p);
            }
            _chainArc.widthMultiplier = chainArcWidth * BeamWidthScale * Mathf.Lerp(0.4f, 1.4f, Mathf.Clamp01(remaining / chainArcDuration));
        }

        void RewardKill(Health h)
        {
            Kills++;
            PartnerKillReward?.Invoke(h);
        }

        void Awake()
        {
            if (ownHealth == null) ownHealth = GetComponent<Health>(); // never target ourselves
            if (follower == null) follower = GetComponent<PartnerFollower>();
            _nextPulseNovaTime = Time.time + pulseNovaInitialDelay;
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();
            if (beam != null)
            {
                beam.enabled = false;
                _baseBeamGradient = beam.colorGradient;
                var twin = new GameObject("TwinBeam");
                twin.transform.SetParent(transform, false);
                _twinBeam = twin.AddComponent<LineRenderer>();
                _twinBeam.sharedMaterial = beam.sharedMaterial;
                _twinBeam.colorGradient = beam.colorGradient;
                _twinBeam.widthCurve = beam.widthCurve;
                _twinBeam.numCapVertices = beam.numCapVertices;
                _twinBeam.useWorldSpace = true;
                _twinBeam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _twinBeam.positionCount = 2;
                _twinBeam.enabled = false;
            }
            if (buffLight == null)
            {
                Transform glow = transform.Find("GlowLight");
                if (glow != null) buffLight = glow.GetComponent<Light>();
            }
            if (buffLight != null)
            {
                _baseLightColor = buffLight.color;
                _baseLightIntensity = buffLight.intensity;
            }
        }

        bool IsValidTarget(Health h) => h != ownHealth && !h.IsDead && h.Domain == AttackDomain;

        void Update()
        {
            if (_wasOffline != IsOffline) ApplyOffline(IsOffline);
            if (IsOffline)
            {
                if (follower != null) follower.LookTarget = null;
                return;
            }
            UpdateBeam();
            UpdateTwinBeam();
            UpdateChainArc();

            if (!IsDisrupted) TryAutoPulseNova();

            if (CurrentTarget == null || !IsValidTarget(CurrentTarget) ||
                FlatMotion.FlatDistance(transform.position, CurrentTarget.transform.position) > EffectiveRange)
            {
                CurrentTarget = CombatTargeting.FindNearest<Health>(transform.position, EffectiveRange, _buffer, IsValidTarget);
            }

            if (follower != null)
                follower.LookTarget = CurrentTarget != null ? CurrentTarget.transform : null;

            if (CurrentTarget == null || Time.time < _nextAttackTime || IsDisrupted)
                return;

            _nextAttackTime = Time.time + EffectiveInterval;
            Health first = CurrentTarget;
            Transform hitTarget = first.transform;
            if (first.TryDamage(EffectiveDamage, AttackDomain))
            {
                ShowBeam(hitTarget);
                if (combatAudio != null) combatAudio.Play(CombatSfx.DigitalZap);
                SuccessfulAttacks++;
                PrimaryShotCount++;
                if (follower != null) follower.NotifyFired(hitTarget);
                Attacked?.Invoke(first);
                if (first.IsDead) RewardKill(first);
                TryChainArc(first);
            }

            SecondTarget = null;
            if (twinBeamEnabled)
            {
                Health second = CombatTargeting.FindNearest<Health>(transform.position, EffectiveRange, _buffer,
                    h => IsValidTarget(h) && h != first);
                if (second != null && second.TryDamage(EffectiveDamage, AttackDomain))
                {
                    SecondTarget = second;
                    ShowTwinBeam(second.transform);
                    if (second.IsDead) RewardKill(second);
                }
            }
        }

        void ShowTwinBeam(Transform target)
        {
            if (_twinBeam == null) return;
            _twinTarget = target;
            _twinEndPoint = target.position + beamTargetOffset;
            _twinOffTime = Time.time + beamDuration;
            _twinBeam.colorGradient = beam.colorGradient;
            _twinBeam.enabled = true;
            UpdateTwinBeam();
        }

        void UpdateTwinBeam()
        {
            if (_twinBeam == null || !_twinBeam.enabled) return;
            float remaining = _twinOffTime - Time.time;
            if (remaining <= 0f || beamDuration <= 0f) { _twinBeam.enabled = false; _twinTarget = null; return; }
            if (_twinTarget != null) _twinEndPoint = _twinTarget.position + beamTargetOffset;
            _twinBeam.SetPosition(0, transform.position + beamOriginOffset);
            _twinBeam.SetPosition(1, _twinEndPoint);
            _twinBeam.widthMultiplier = beamStartWidth * BeamWidthScale * Mathf.Clamp01(remaining / beamDuration);
        }

        /// <summary>True while the attack beam is visible (for tests and debugging).</summary>
        public bool IsBeamVisible => beam != null && beam.enabled;

        void ShowBeam(Transform target)
        {
            if (beam == null) return;
            _beamTarget = target;
            _beamEndPoint = target.position + beamTargetOffset;
            _beamOffTime = Time.time + beamDuration;
            beam.positionCount = 2;
            beam.enabled = true;
            UpdateBeam();
        }

        void UpdateBeam()
        {
            if (beam == null || !beam.enabled)
                return;
            float remaining = _beamOffTime - Time.time;
            if (remaining <= 0f || beamDuration <= 0f)
            {
                beam.enabled = false;
                _beamTarget = null;
                return;
            }
            if (_beamTarget != null) // follow the target while it lives; keep the last point if it was removed
                _beamEndPoint = _beamTarget.position + beamTargetOffset;
            beam.SetPosition(0, transform.position + beamOriginOffset);
            beam.SetPosition(1, _beamEndPoint);
            beam.widthMultiplier = beamStartWidth * BeamWidthScale * Mathf.Clamp01(remaining / beamDuration);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
