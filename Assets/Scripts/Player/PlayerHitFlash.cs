using System;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Briefly tints the player's renderers when their Health drops.
    /// The shared Health contract has no damage event, so this watches CurrentHealth.
    /// Uses MaterialPropertyBlocks, so shared material assets are never modified.
    /// </summary>
    public class PlayerHitFlash : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Health health;
        [Tooltip("Renderers to tint (MeshRenderer or SkinnedMeshRenderer). Leave empty to use every mesh/skinned renderer under this object.")]
        [SerializeField] private Renderer[] renderers;
        [SerializeField] private Color flashColor = new Color(1f, 0.35f, 0.25f, 1f);
        [SerializeField, Min(0.01f)] private float flashDuration = 0.12f;

        private MaterialPropertyBlock block;
        private float lastHealth;
        private float remaining;

        public bool IsFlashing => remaining > 0f;
        public int FlashCount { get; private set; }

        /// <summary>Raised with the amount lost whenever the watched Health drops.</summary>
        public event Action<float> Damaged;

        private void Awake()
        {
            if (health == null) health = GetComponentInParent<Health>();
            if (renderers == null || renderers.Length == 0)
            {
                // Only character/weapon meshes: line/trail renderers (laser, ring, trails) are left alone.
                var found = new System.Collections.Generic.List<Renderer>();
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                    if (r is MeshRenderer || r is SkinnedMeshRenderer) found.Add(r);
                renderers = found.ToArray();
            }
            block = new MaterialPropertyBlock();
        }

        private void Start()
        {
            lastHealth = health != null ? health.CurrentHealth : 0f;
        }

        private void Update()
        {
            if (health != null)
            {
                float current = health.CurrentHealth;
                if (current < lastHealth)
                {
                    FlashCount++;
                    remaining = flashDuration;
                    Damaged?.Invoke(lastHealth - current);
                }
                lastHealth = current;
            }

            if (remaining <= 0f) return;
            remaining = Mathf.Max(0f, remaining - Time.deltaTime);
            Apply(remaining / flashDuration);
        }

        private void OnDisable()
        {
            remaining = 0f;
            Apply(0f);
        }

        private void Apply(float strength)
        {
            if (renderers == null) return;
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (strength <= 0f || mats[i] == null || !mats[i].HasProperty(BaseColorId))
                    {
                        r.SetPropertyBlock(null, i);
                        continue;
                    }
                    block.Clear();
                    block.SetColor(BaseColorId, Color.Lerp(mats[i].GetColor(BaseColorId), flashColor, strength));
                    r.SetPropertyBlock(block, i);
                }
            }
        }
    }
}
