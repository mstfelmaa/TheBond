using System;
using System.Collections;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Crisp micro-hitstop: briefly drops Time.timeScale to <see cref="StopScale"/> for <see cref="Duration"/> real
    /// seconds on Melee Blade hits, Bond Combo bursts and point-blank Shotgun kills.
    /// Pause safety: it only starts while Time.timeScale &gt; 0.5 (never during Pause/Picker at 0), restores only if
    /// the time scale is still its own value (a pause that started meanwhile is left alone), and restores in
    /// OnDisable/OnDestroy, so it can never leave the game slowed or frozen.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHitStop : MonoBehaviour
    {
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private PlayerCombatEvents combat;

        [SerializeField, Min(0f)] private float duration = 0.035f;
        [Tooltip("Time.timeScale during the stop. Kept above 0 so pause checks (timeScale == 0) never see it.")]
        [SerializeField, Range(0.01f, 0.5f)] private float stopScale = 0.05f;
        [Tooltip("Hitstop only starts while Time.timeScale is above this.")]
        [SerializeField, Range(0f, 1f)] private float minTimeScale = 0.5f;
        [Tooltip("A Shotgun kill within this distance (m, XZ) counts as point-blank.")]
        [SerializeField, Min(0f)] private float pointBlankRange = 3f;

        private Coroutine routine;
        private float restoreScale = 1f;
        private float stopUntil;

        public float Duration => duration;
        public float StopScale => stopScale;
        public float PointBlankRange => pointBlankRange;
        /// <summary>True while this component holds Time.timeScale down.</summary>
        public bool IsStopping => routine != null;
        public int StopCount { get; private set; }
        /// <summary>Requests refused because the game was paused or already slowed.</summary>
        public int RefusedCount { get; private set; }

        public event Action<float> HitStopStarted;

        private void Awake()
        {
            if (shooter == null) shooter = GetComponent<PlayerShooter>();
            if (combat == null) combat = GetComponent<PlayerCombatEvents>();
        }

        private void OnEnable()
        {
            if (shooter != null) shooter.Slashed += HandleSlash;
            if (combat != null) combat.Killed += HandleKill;
            PlayerCombatEvents.BondComboTriggered += HandleCombo;
        }

        private void OnDisable()
        {
            if (shooter != null) shooter.Slashed -= HandleSlash;
            if (combat != null) combat.Killed -= HandleKill;
            PlayerCombatEvents.BondComboTriggered -= HandleCombo;
            Restore();
        }

        private void OnDestroy() => Restore();

        /// <summary>
        /// Starts (or extends) a hitstop for seconds of real time. Returns false while paused or slowed
        /// (Time.timeScale &lt;= 0.5), when disabled, or for non-positive durations.
        /// </summary>
        public bool Trigger(float seconds)
        {
            if (!isActiveAndEnabled || !(seconds > 0f)) return false;
            if (routine != null)
            {
                // Already stopping: extend only if the game was not paused meanwhile.
                if (!Mathf.Approximately(Time.timeScale, stopScale)) { RefusedCount++; return false; }
                stopUntil = Mathf.Max(stopUntil, Time.unscaledTime + seconds);
                StopCount++;
                HitStopStarted?.Invoke(seconds);
                return true;
            }
            if (!(Time.timeScale > minTimeScale)) { RefusedCount++; return false; }
            restoreScale = Time.timeScale;
            Time.timeScale = stopScale;
            stopUntil = Time.unscaledTime + seconds;
            StopCount++;
            routine = StartCoroutine(Hold());
            HitStopStarted?.Invoke(seconds);
            return true;
        }

        /// <summary>The default crisp hitstop.</summary>
        public bool Trigger() => Trigger(duration);

        private IEnumerator Hold()
        {
            while (Time.unscaledTime < stopUntil) yield return null;
            routine = null;
            Restore();
        }

        // Puts the time scale back only when it is still the hitstop's own value.
        private void Restore()
        {
            if (routine != null) { StopCoroutine(routine); routine = null; }
            if (Mathf.Approximately(Time.timeScale, stopScale)) Time.timeScale = restoreScale > minTimeScale ? restoreScale : 1f;
        }

        private void HandleSlash(MeleeSlash slash)
        {
            if (slash.TargetsHit > 0) Trigger();
        }

        private void HandleCombo(Health _, Vector3 __) => Trigger();

        private void HandleKill(Health target, Vector3 point, PlayerDamageSource source)
        {
            if (source != PlayerDamageSource.Bolt || shooter == null || shooter.CurrentWeapon != WeaponId.Shotgun) return;
            Vector3 d = point - transform.position; d.y = 0f;
            if (d.magnitude <= pointBlankRange) Trigger();
        }
    }
}
