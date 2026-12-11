using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Very short emissive burst and point light at the muzzle each time the player fires.
    /// </summary>
    public class PlayerMuzzleFlash : MonoBehaviour
    {
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private Renderer flashRenderer;
        [SerializeField] private Light flashLight;
        [SerializeField, Min(0.01f)] private float flashDuration = 0.05f;
        [SerializeField, Range(0f, 0.5f)] private float scaleJitter = 0.25f;

        private Vector3 baseScale = Vector3.one;
        private float remaining;

        public bool IsFlashing => remaining > 0f;
        public int FlashCount { get; private set; }

        private void Awake()
        {
            if (shooter == null) shooter = GetComponentInParent<PlayerShooter>();
            if (flashRenderer != null) baseScale = flashRenderer.transform.localScale;
            SetVisible(false);
        }

        private void OnEnable() { if (shooter != null) shooter.Fired += HandleFired; }
        private void OnDisable() { if (shooter != null) shooter.Fired -= HandleFired; remaining = 0f; SetVisible(false); }

        private void Update()
        {
            if (remaining <= 0f) return;
            remaining -= Time.deltaTime;
            if (remaining <= 0f) SetVisible(false);
        }

        private void HandleFired(PlayerProjectile _)
        {
            FlashCount++;
            remaining = flashDuration;
            if (flashRenderer != null)
            {
                Transform t = flashRenderer.transform;
                t.localScale = baseScale * (1f + Random.Range(-scaleJitter, scaleJitter));
                t.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            }
            SetVisible(true);
        }

        private void SetVisible(bool on)
        {
            if (flashRenderer != null) flashRenderer.enabled = on;
            if (flashLight != null) flashLight.enabled = on;
        }
    }
}
