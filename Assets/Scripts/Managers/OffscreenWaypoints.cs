using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TheBond.Managers
{
    [DisallowMultipleComponent, RequireComponent(typeof(Canvas))]
    public sealed class OffscreenWaypoints : MonoBehaviour
    {
        [Tooltip("Assign the player for exact distances. Defaults to the camera's ground focus.")]
        [SerializeField] Transform distanceOrigin = null;

        readonly List<Widget> pool = new List<Widget>();
        Canvas hud;
        RectTransform overlay;
        Font font;
        int shown;

        // Preformat once so walking across meter boundaries creates no strings.
        static readonly string[] meters = BuildDistances();

        static string[] BuildDistances()
        {
            var values = new string[1001];
            for (int i = 0; i < 1000; i++) values[i] = i + "m";
            values[1000] = "999+m";
            return values;
        }

        void Awake()
        {
            hud = GetComponent<Canvas>().rootCanvas;
            overlay = Rect("Waypoints", transform);
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.sizeDelta = Vector2.zero;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void OnDisable() => HideAfter(0);

        void OnDestroy()
        {
            if (overlay) Destroy(overlay.gameObject);
        }

        void HideAfter(int count)
        {
            while (shown > count) pool[--shown].Root.gameObject.SetActive(false);
            shown = count;
        }

        void LateUpdate()
        {
            Camera cam = Camera.main;
            if (!cam || !hud || !hud.isActiveAndEnabled)
            {
                HideAfter(0);
                return;
            }

            Camera uiCamera = hud.renderMode == RenderMode.ScreenSpaceOverlay ? null : hud.worldCamera;
            Rect frame = cam.pixelRect;
            Vector2 half = frame.size * 0.5f;
            Vector2 limit = Vector2.Max(Vector2.one, half - Vector2.one * 56f);
            Ray center = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            Vector3 origin = distanceOrigin ? distanceOrigin.position : cam.transform.position;
            if (!distanceOrigin && new Plane(Vector3.up, 0f).Raycast(center, out float hit))
                origin = center.GetPoint(hit);

            int count = 0;
            var markers = WaypointMarker.ActiveMarkers;
            for (int i = 0; i < markers.Count; i++)
            {
                WaypointMarker marker = markers[i];
                if (!marker || !marker.IsVisible) continue;
                Vector3 position = marker.transform.position;
                Vector3 view = cam.WorldToViewportPoint(position + marker.WorldOffset);
                if (view.z > 0f && view.x >= 0.05f && view.x <= 0.95f &&
                    view.y >= 0.05f && view.y <= 0.95f) continue;

                Vector2 delta = new Vector2((view.x - 0.5f) * frame.width, (view.y - 0.5f) * frame.height);
                // Only perspective projection mirrors points behind the eye.
                if (view.z < 0f && !cam.orthographic) delta = -delta;
                if (delta.sqrMagnitude < 0.001f) delta = Vector2.down;
                float ratio = Mathf.Max(Mathf.Abs(delta.x) / limit.x, Mathf.Abs(delta.y) / limit.y);
                Vector2 pixel = frame.center + delta / ratio;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, pixel, uiCamera, out Vector2 local))
                    continue;

                if (count == pool.Count) pool.Add(new Widget(overlay, font));
                Widget widget = pool[count++];
                widget.Root.anchoredPosition = local;
                widget.Root.localScale = Vector3.one / Mathf.Max(0.01f, hud.scaleFactor);
                int distance = Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(origin, position)), 0, 1000);
                widget.Show(marker, delta, meters[distance]);
            }
            HideAfter(count);
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        sealed class Widget
        {
            public readonly RectTransform Root;
            readonly RectTransform pointer;
            readonly Image[] strokes = new Image[4];
            readonly Image halo;
            readonly Image badge;
            readonly Image detail;
            readonly Text caption;
            WaypointMarker target;
            float angle;

            static Image Bar(Transform parent, float x, float y, float w, float h, float rotation = 0f)
            {
                RectTransform rect = Rect("Stroke", parent);
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(w, h);
                rect.localRotation = Quaternion.Euler(0f, 0f, rotation);
                var image = rect.gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                return image;
            }

            public Widget(Transform parent, Font font)
            {
                Root = Rect("Edge indicator", parent);
                pointer = Rect("Heading", Root);
                for (int i = 0; i < 2; i++)
                {
                    float y = 27f + 8f * i;
                    strokes[i * 2] = Bar(pointer, -5f, y, 15f, 4f, 42f);
                    strokes[i * 2 + 1] = Bar(pointer, 5f, y, 15f, 4f, -42f);
                }

                Color dark = new Color(0.025f, 0.04f, 0.08f, 0.94f);
                halo = Bar(Root, 0, 0, 26, 26);
                badge = Bar(halo.transform, 0, 0, 20, 20);
                Bar(badge.transform, 0, 0, 15, 15).color = dark;
                detail = Bar(halo.transform, 0, 0, 6, 6);
                Image plate = Bar(Root, 0, -27, 86, 20);
                plate.color = dark;
                caption = Rect("Caption", plate.transform).gameObject.AddComponent<Text>();
                caption.rectTransform.sizeDelta = plate.rectTransform.sizeDelta;
                caption.font = font;
                caption.fontSize = 14;
                caption.fontStyle = FontStyle.Bold;
                caption.alignment = TextAnchor.MiddleCenter;
                caption.raycastTarget = false;
                caption.horizontalOverflow = HorizontalWrapMode.Overflow;
                caption.verticalOverflow = VerticalWrapMode.Overflow;
            }

            public void Show(WaypointMarker marker, Vector2 delta, string distance)
            {
                float heading = Mathf.Atan2(-delta.x, delta.y) * Mathf.Rad2Deg;
                angle = target != marker || !Root.gameObject.activeSelf ? heading :
                    Mathf.LerpAngle(angle, heading, 1f - Mathf.Exp(-22f * Time.unscaledDeltaTime));
                target = marker;
                pointer.localRotation = Quaternion.Euler(0, 0, angle);
                WaypointKind kind = marker.Kind;
                bool boss = kind == WaypointKind.Boss;
                bool crate = kind == WaypointKind.LootCache;
                bool station = crate || kind == WaypointKind.BuffTerminal;
                Color tint = WaypointMarker.Tint(kind);
                foreach (Image stroke in strokes) stroke.color = tint;
                strokes[2].gameObject.SetActive(boss);
                strokes[3].gameObject.SetActive(boss);
                halo.gameObject.SetActive(station);
                halo.color = new Color(tint.r, tint.g, tint.b, 0.22f);
                badge.color = detail.color = caption.color = tint;
                halo.rectTransform.localRotation = Quaternion.Euler(0, 0, crate ? 0f : 45f);
                detail.rectTransform.sizeDelta = crate ? new Vector2(16, 3) : new Vector2(6, 6);
                caption.text = station ? marker.Label : distance;
                // Keep the text upright and on the inward side of the arrow.
                float offset = station ? 27f : 13f;
                caption.transform.parent.localPosition = new Vector3(0, delta.y < 0f ? offset : -offset, 0);
                if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
            }
        }
    }
}
