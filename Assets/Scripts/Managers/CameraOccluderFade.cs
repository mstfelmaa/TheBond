using System.Collections.Generic;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace TheBond.Managers
{
    /// <summary>
    /// Fades solid architecture (columns, arches, walls) that hides the operative from the fixed camera. Each frame a
    /// <see cref="Radius"/> m sphere is cast from the camera to her chest; blocking renderers swap to runtime transparent
    /// clones of their URP materials and ease to <see cref="FadedAlpha"/>, then ease back and get their exact original
    /// shared materials once she steps clear. Floors (tops at or below her feet), triggers and anything with Health (player, partner, enemies) or a
    /// NavMeshAgent are ignored. Added to Camera.main by ArenaFlow.
    /// </summary>
    [DisallowMultipleComponent]
    public class CameraOccluderFade : MonoBehaviour
    {
        public const float Radius = 0.45f, FadedAlpha = 0.28f, ChestHeight = 1.1f;
        /// <summary>Alpha change per second (unscaled), so a fade takes ~0.2 s.</summary>
        public const float FadeSpeed = 4f;
        /// <summary>Renderers larger than this (m, on X or Z) are floors / shells, never faded.</summary>
        public const float MaxOccluderSpan = 14f;

        [SerializeField] Transform target;

        sealed class Faded
        {
            public Renderer Renderer;
            public Material[] Originals;
            public Material[] Clones;
            public float Alpha = 1f;
            public bool Blocking;
        }

        readonly Dictionary<Renderer, Faded> faded = new Dictionary<Renderer, Faded>();
        readonly List<Renderer> scratch = new List<Renderer>();
        readonly HashSet<Renderer> blockingNow = new HashSet<Renderer>();
        RaycastHit[] hits = new RaycastHit[32];

        public Transform Target => target;
        /// <summary>Renderers currently swapped to transparent clones (fading out, faded, or fading back).</summary>
        public int FadedCount => faded.Count;
        public bool IsFaded(Renderer r) => r != null && faded.ContainsKey(r);
        public float AlphaOf(Renderer r) => r != null && faded.TryGetValue(r, out Faded f) ? f.Alpha : 1f;

        public void Configure(Transform operative) => target = operative;

        void LateUpdate()
        {
            blockingNow.Clear();
            if (target != null && target.gameObject.activeInHierarchy) FindBlockers();
            float step = FadeSpeed * Time.unscaledDeltaTime;
            scratch.Clear();
            foreach (KeyValuePair<Renderer, Faded> pair in faded)
            {
                Faded f = pair.Value;
                if (f.Renderer == null) { scratch.Add(pair.Key); continue; }
                f.Blocking = blockingNow.Contains(f.Renderer);
                f.Alpha = Mathf.MoveTowards(f.Alpha, f.Blocking ? FadedAlpha : 1f, step);
                if (!f.Blocking && f.Alpha >= 1f) { scratch.Add(pair.Key); continue; }
                SetAlpha(f);
            }
            foreach (Renderer r in scratch) Restore(r);
        }

        void FindBlockers()
        {
            Vector3 origin = transform.position;
            Vector3 chest = target.position + Vector3.up * ChestHeight;
            Vector3 toChest = chest - origin;
            float distance = toChest.magnitude - Radius;
            if (distance <= 0.01f) return;
            int count = Physics.SphereCastNonAlloc(origin, Radius, toChest / toChest.magnitude, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) hits = new RaycastHit[hits.Length * 2];
            for (int i = 0; i < count; i++)
            {
                Collider c = hits[i].collider;
                if (!IsOccluder(c, hits[i])) continue;
                foreach (Renderer r in RenderersOf(c))
                {
                    blockingNow.Add(r);
                    if (!faded.ContainsKey(r)) Begin(r);
                }
            }
        }

        bool IsOccluder(Collider c, RaycastHit hit)
        {
            if (c == null || c.isTrigger) return false;
            if (c.transform.IsChildOf(target) || c.GetComponentInParent<Health>() != null || c.GetComponentInParent<NavMeshAgent>() != null) return false;
            Bounds b = c.bounds;
            // Floors: anything whose top is at or below her feet. (The hit normal is not used: from a 45-degree camera the
            // sweep often meets a column's top face first, which faces up but still hides her.)
            if (b.max.y <= target.position.y + 0.35f) return false;
            return b.size.x <= MaxOccluderSpan || b.size.z <= MaxOccluderSpan;
        }

        IEnumerable<Renderer> RenderersOf(Collider c)
        {
            var list = new List<Renderer>();
            Collect(c.transform, list);
            // A collider on a bare prefab root, or a sibling collider beside its model: look one level up (small groups only).
            if (list.Count == 0 && c.transform.parent != null && c.transform.parent.childCount <= 8) Collect(c.transform.parent, list);
            return list;
        }

        static void Collect(Transform root, List<Renderer> into)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (!r.enabled || r.GetComponentInParent<Health>() != null) continue;
                Bounds b = r.bounds;
                if (b.size.x > MaxOccluderSpan && b.size.z > MaxOccluderSpan) continue;
                into.Add(r);
            }
        }

        void Begin(Renderer r)
        {
            Material[] originals = r.sharedMaterials;
            var clones = new Material[originals.Length];
            bool any = false;
            for (int i = 0; i < originals.Length; i++)
            {
                Material source = originals[i];
                if (source == null || !(source.HasProperty("_BaseColor") || source.HasProperty("_Color"))) { clones[i] = source; continue; }
                var clone = new Material(source) { name = source.name + " (Occluder Fade)", hideFlags = HideFlags.DontSave };
                MakeTransparent(clone);
                clones[i] = clone;
                any = true;
            }
            if (!any) return;
            r.sharedMaterials = clones;
            faded[r] = new Faded { Renderer = r, Originals = originals, Clones = clones };
        }

        /// <summary>URP Lit / Unlit surface switch to alpha-blended transparent.</summary>
        static void MakeTransparent(Material m)
        {
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        static void SetAlpha(Faded f)
        {
            foreach (Material m in f.Clones)
            {
                if (m == null || System.Array.IndexOf(f.Originals, m) >= 0) continue;
                string property = m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                Color c = m.GetColor(property);
                c.a = f.Alpha;
                m.SetColor(property, c);
            }
        }

        void Restore(Renderer key)
        {
            if (!faded.TryGetValue(key, out Faded f)) return;
            faded.Remove(key);
            if (f.Renderer != null) f.Renderer.sharedMaterials = f.Originals;
            foreach (Material m in f.Clones)
                if (m != null && System.Array.IndexOf(f.Originals, m) < 0) Destroy(m);
        }

        /// <summary>Puts every faded renderer back on its original shared materials and frees the clones.</summary>
        public void RestoreAll()
        {
            scratch.Clear();
            scratch.AddRange(faded.Keys);
            foreach (Renderer r in scratch) Restore(r);
        }

        void OnDisable() => RestoreAll();
        void OnDestroy() => RestoreAll();
    }
}
