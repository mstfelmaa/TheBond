using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Small world-space health bar above an enemy. Hidden at full health and after death; shown once
    /// the enemy is damaged. Built from two quads at runtime (no canvas), faces the main camera.
    /// </summary>
    [RequireComponent(typeof(Health))]
    [DisallowMultipleComponent]
    public class EnemyHealthBar : MonoBehaviour
    {
        [SerializeField] Material backgroundMaterial;
        [SerializeField] Material fillMaterial;
        [SerializeField] Color fillColor = new Color(1f, 0.45f, 0.1f);
        [SerializeField] Vector3 offset = new Vector3(0f, 2.5f, 0f);
        [SerializeField] Vector2 size = new Vector2(1f, 0.12f);

        public const string BarObjectName = "HealthBar";
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        Health _health;
        Transform _bar;
        Transform _fill;
        MaterialPropertyBlock _block;

        public bool IsVisible => _bar != null && _bar.gameObject.activeSelf;
        public float FillFraction => _fill != null ? _fill.localScale.x : 0f;

        void Awake()
        {
            _health = GetComponent<Health>();
            Build();
            Refresh();
            _health.Died += HideOnDeath; // behaviours are disabled on death, so hide right away
        }

        void OnDestroy()
        {
            if (_health != null) _health.Died -= HideOnDeath;
        }

        void HideOnDeath(Health _)
        {
            if (_bar != null) _bar.gameObject.SetActive(false);
        }

        void Build()
        {
            _bar = new GameObject(BarObjectName).transform;
            _bar.SetParent(transform, false);
            _bar.localPosition = offset;

            Transform back = Quad("Background", backgroundMaterial, _bar);
            back.localScale = new Vector3(size.x + 0.06f, size.y + 0.06f, 1f);
            back.localPosition = new Vector3(0f, 0f, 0.002f);

            var pivot = new GameObject("FillPivot").transform; // left-anchored fill
            pivot.SetParent(_bar, false);
            pivot.localPosition = new Vector3(-size.x * 0.5f, 0f, 0f);
            _fill = pivot;
            Transform fillQuad = Quad("Fill", fillMaterial, pivot);
            fillQuad.localScale = new Vector3(size.x, size.y, 1f);
            fillQuad.localPosition = new Vector3(size.x * 0.5f, 0f, 0f);

            _block = new MaterialPropertyBlock();
            _block.SetColor(BaseColorId, fillColor);
            fillQuad.GetComponent<MeshRenderer>().SetPropertyBlock(_block);
        }

        static Transform Quad(string name, Material material, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>()); // never part of physics or targeting
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        void LateUpdate()
        {
            Refresh();
            if (_bar.gameObject.activeSelf)
            {
                Camera cam = Camera.main;
                if (cam != null)
                    _bar.rotation = cam.transform.rotation; // billboard, no scale change
            }
        }

        void Refresh()
        {
            float max = Mathf.Max(0.0001f, _health.MaxHealth);
            float fraction = Mathf.Clamp01(_health.CurrentHealth / max);
            bool show = !_health.IsDead && fraction < 0.999f;
            if (_bar.gameObject.activeSelf != show)
                _bar.gameObject.SetActive(show);
            _fill.localScale = new Vector3(fraction, 1f, 1f);
        }
    }
}
