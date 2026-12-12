using TheBond.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace TheBond.Managers
{
    [DisallowMultipleComponent]
    public sealed class WorldBeaconIndicator : MonoBehaviour
    {
        [SerializeField] WaypointKind kind = WaypointKind.BuffTerminal;
        [SerializeField] bool beaconActive = true;

        BuffTerminal terminal;
        LootCache cache;
        Transform visuals;
        Transform ring;
        Transform diamond;
        LineRenderer beam;
        Material glow;
        Color tint;
        float radius;
        bool configured;

        void Awake()
        {
            TryGetComponent(out terminal);
            TryGetComponent(out cache);
            if (!configured)
            {
                if (cache) kind = WaypointKind.LootCache;
                Configure(kind, WaypointMarker.Tint(kind), DefaultRadius(kind));
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                Debug.LogWarning("Beacon requires the built-in Sprites/Default shader.", this);
                enabled = false;
                return;
            }

            glow = new Material(shader) { name = "Waypoint glow" };
            visuals = Child(transform, "Beacon");
            // Keep the measurements in meters on stations scaled to fit their prefab.
            Vector3 scale = transform.lossyScale;
            visuals.localScale = new Vector3(Inverse(scale.x), Inverse(scale.y), Inverse(scale.z));
            ring = Child(visuals, "Ground ring");
            ring.localPosition = Vector3.up * 0.06f;
            const int segments = 10;
            for (int i = 0; i < segments; i++)
            {
                LineRenderer arc = Line(ring, "Arc", 0.055f, 9);
                for (int j = 0; j < arc.positionCount; j++)
                {
                    float angle = (i + 0.8f * j / (arc.positionCount - 1)) * 2f * Mathf.PI / segments;
                    arc.SetPosition(j, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
                }
            }

            beam = Line(visuals, "Pulse", 0.3f, 2);
            beam.SetPosition(0, Vector3.up * 0.08f);
            beam.SetPosition(1, Vector3.up * 2.65f);
            beam.endWidth = 0.09f;
            diamond = Child(visuals, "Signal");
            LineRenderer outline = Line(diamond, "Diamond", 0.055f, 4);
            outline.loop = true;
            outline.SetPosition(0, Vector3.up * 0.25f);
            outline.SetPosition(1, Vector3.right * 0.2f);
            outline.SetPosition(2, Vector3.down * 0.25f);
            outline.SetPosition(3, Vector3.left * 0.2f);
            LineRenderer chevron = Line(diamond, "Chevron", 0.045f, 3);
            chevron.SetPosition(0, new Vector3(-0.15f, -0.25f, 0f));
            chevron.SetPosition(1, Vector3.down * 0.39f);
            chevron.SetPosition(2, new Vector3(0.15f, -0.25f, 0f));
            ApplyStyle();
            LateUpdate();
        }

        static float Inverse(float value) => Mathf.Abs(value) > 0.0001f ? 1f / value : 1f;
        static float DefaultRadius(WaypointKind type) => type == WaypointKind.LootCache ? 1.25f : 1.6f;

        public void Configure(WaypointKind kind, Color color, float ringRadius)
        {
            configured = true;
            this.kind = kind;
            tint = color;
            radius = ringRadius > 0f ? ringRadius : DefaultRadius(kind);
            if (glow) ApplyStyle();
        }

        void ApplyStyle()
        {
            glow.color = new Color(tint.r * 2f, tint.g * 2f, tint.b * 2f, tint.a);
            ring.localScale = Vector3.one * radius;
        }

        public void SetBeaconActive(bool active)
        {
            beaconActive = active;
            RefreshVisibility();
        }

        void OnEnable() => RefreshVisibility();
        void OnDisable() => RefreshVisibility();

        void RefreshVisibility()
        {
            if (!visuals) return;
            bool show = isActiveAndEnabled && beaconActive && (!terminal || !terminal.IsUsed)
                && (!cache || !cache.IsOpened);
            if (visuals.gameObject.activeSelf != show) visuals.gameObject.SetActive(show);
        }

        void LateUpdate()
        {
            RefreshVisibility();
            if (!visuals || !visuals.gameObject.activeSelf) return;
            float time = Time.time;
            ring.localRotation = Quaternion.Euler(0f, time * 16f, 0f);
            diamond.localPosition = Vector3.up * (2.85f + 0.25f * Mathf.Sin(time * 2.4f));
            Camera cam = Camera.main;
            if (cam) diamond.rotation = cam.transform.rotation;
            beam.startColor = new Color(1f, 1f, 1f, 0.2f + 0.07f * Mathf.Sin(time * 3f));
            beam.endColor = new Color(1f, 1f, 1f, 0.035f);
        }

        static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name) { layer = parent.gameObject.layer };
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        LineRenderer Line(Transform parent, string name, float width, int count)
        {
            var line = Child(parent, name).gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = glow;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startWidth = line.endWidth = width;
            line.positionCount = count;
            line.numCornerVertices = 2;
            return line;
        }

        void OnDestroy()
        {
            if (visuals) Destroy(visuals.gameObject);
            if (glow) Destroy(glow);
        }
    }
}
