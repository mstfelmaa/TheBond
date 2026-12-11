using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Brief visual cue when the player dashes: turns a TrailRenderer on for a short time.
    /// </summary>
    public class PlayerDashCue : MonoBehaviour
    {
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private TrailRenderer trail;
        [SerializeField, Min(0.01f)] private float cueDuration = 0.25f;

        private float remaining;

        public bool IsCueActive => remaining > 0f;
        public int CueCount { get; private set; }

        private void Awake()
        {
            if (motor == null) motor = GetComponentInParent<PlayerMotor>();
            if (trail != null) trail.emitting = false;
        }

        private void OnEnable() { if (motor != null) motor.DashStarted += HandleDash; }
        private void OnDisable() { if (motor != null) motor.DashStarted -= HandleDash; StopCue(); }

        private void Update()
        {
            if (remaining <= 0f) return;
            remaining -= Time.deltaTime;
            if (remaining <= 0f) StopCue();
        }

        private void HandleDash(Vector3 _)
        {
            CueCount++;
            remaining = cueDuration;
            if (trail != null) { trail.Clear(); trail.emitting = true; }
        }

        private void StopCue()
        {
            remaining = 0f;
            if (trail != null) trail.emitting = false;
        }
    }
}
