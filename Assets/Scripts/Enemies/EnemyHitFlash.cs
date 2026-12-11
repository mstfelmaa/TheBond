using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Briefly flashes the enemy's renderers when its Health accepts damage (including the killing hit).
    /// Uses a MaterialPropertyBlock, so shared materials are never modified.
    /// Health has no "damaged" event, so a drop in CurrentHealth is detected each frame.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class EnemyHitFlash : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] float flashDuration = 0.1f;
        [SerializeField] Color flashColor = Color.white;
        [SerializeField, ColorUsage(false, true)] Color flashEmission = new Color(2f, 2f, 2f);
        [Tooltip("Renderers to flash. Empty = every MeshRenderer/SkinnedMeshRenderer under this enemy.")]
        [SerializeField] Renderer[] renderers;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        Health _health;
        MaterialPropertyBlock _block;
        float _lastHealth;
        float _flashEndTime;
        bool _flashing;

        public bool IsFlashing => _flashing;

        void Awake()
        {
            _health = GetComponent<Health>();
            _block = new MaterialPropertyBlock();
            if (renderers == null || renderers.Length == 0)
                renderers = System.Array.FindAll(GetComponentsInChildren<Renderer>(true),
                    r => (r is MeshRenderer || r is SkinnedMeshRenderer) && !IsHealthBarPart(r.transform));
            _lastHealth = _health.CurrentHealth;
            // Subscribed for the object's lifetime: EnemyDeathHandler disables behaviours on death,
            // and the killing hit should still flash.
            _health.Died += OnDied;
        }

        bool IsHealthBarPart(Transform t)
        {
            for (; t != null && t != transform; t = t.parent)
                if (t.name == EnemyHealthBar.BarObjectName) return true;
            return false;
        }

        void OnDestroy()
        {
            if (_health != null) _health.Died -= OnDied;
        }

        void OnDied(Health _) => Flash();

        void LateUpdate()
        {
            float current = _health.CurrentHealth;
            if (current < _lastHealth)
                Flash();
            _lastHealth = current;

            if (_flashing && Time.time >= _flashEndTime)
                Clear();
        }

        void OnDisable()
        {
            // Keep the flash of a killing hit visible until the enemy is removed.
            if (_health == null || !_health.IsDead)
                Clear();
        }

        public void Flash()
        {
            _flashEndTime = Time.time + flashDuration;
            _lastHealth = _health.CurrentHealth;
            if (_flashing) return;
            _flashing = true;
            _block.Clear();
            _block.SetColor(BaseColorId, flashColor);
            _block.SetColor(ColorId, flashColor);
            _block.SetColor(EmissionColorId, flashEmission);
            foreach (Renderer r in renderers)
                if (r != null) r.SetPropertyBlock(_block);
        }

        void Clear()
        {
            if (!_flashing) return;
            _flashing = false;
            foreach (Renderer r in renderers)
                if (r != null) r.SetPropertyBlock(null);
        }
    }
}
