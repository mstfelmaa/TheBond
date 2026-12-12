using UnityEngine;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>Optional scene component. The first call also works without a prebuilt HUD.</summary>
    [DisallowMultipleComponent]
    public sealed class FloatingDamageNumbers : MonoBehaviour
    {
        const int Capacity = 48;
        static FloatingDamageNumbers active;
        static readonly string[] numbers = BuildNumbers("D");
        static readonly string[] triples = BuildNumbers("D3");

        struct Entry
        {
            public Text Label;
            public RectTransform Rect;
            public Vector3 Position;
            public Vector2 Drift;
            public float Age, Duration, Scale, Alpha, OffsetX;
        }

        readonly Entry[] entries = new Entry[Capacity];
        Canvas overlay;
        int next;
        int live;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetActive() => active = null;

        static string[] BuildNumbers(string format)
        {
            var values = new string[1000];
            for (int i = 0; i < values.Length; i++) values[i] = i.ToString(format);
            return values;
        }

        public static void Show(Vector3 worldPos, string text, Color color, float scale = 1f)
        {
            Spawn(worldPos, text, color, scale, false);
        }

        public static void ShowHit(Vector3 worldPos, float damage, bool isStaggerCrit)
        {
            if (!(damage > 0f)) return;
            int amount = Mathf.Max(1, Mathf.RoundToInt(damage));
            Color color = isStaggerCrit ? new Color32(255, 184, 48, 255) : new Color32(245, 248, 255, 255);
            float scale = isStaggerCrit ? 1.45f : 1f;
            if (amount < numbers.Length)
            {
                Show(worldPos, numbers[amount], color, scale);
                return;
            }

            // Large hits share a trajectory across cached groups of three digits.
            // LegacyRuntime uses tabular figures at roughly 14.5 px for a 26 px font.
            FloatingDamageNumbers pool = GetPool();
            int lane = pool.next;
            int digits = 1;
            for (int n = amount; n >= 10; n /= 10) digits++;
            float right = digits * 0.5f;
            while (amount > 0)
            {
                string group = amount < 1000 ? numbers[amount] : triples[amount % 1000];
                pool.Emit(worldPos, group, color, scale, false, lane, (right - group.Length * 0.5f) * 14.5f);
                right -= group.Length;
                amount /= 1000;
            }
        }

        public static void ShowCallout(Vector3 worldPos, string label, Color color)
        {
            Spawn(worldPos, label, color, 1.2f, true);
        }

        static void Spawn(Vector3 position, string text, Color color, float scale, bool callout)
        {
            if (string.IsNullOrEmpty(text) || scale <= 0f) return;
            FloatingDamageNumbers pool = GetPool();
            pool.Emit(position, text, color, scale, callout, pool.next, 0f);
        }

        static FloatingDamageNumbers GetPool()
        {
            if (!active)
                new GameObject("Floating damage numbers").AddComponent<FloatingDamageNumbers>();
            return active;
        }

        void OnEnable()
        {
            if (active && active != this)
            {
                enabled = false;
                return;
            }
            active = this;
            if (overlay) return;

            // Keep the text on its own canvas so animation cannot invalidate the HUD layout.
            overlay = new GameObject("Combat text", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(overlay.gameObject, gameObject.scene);
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 11;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for (int i = 0; i < Capacity; i++)
            {
                var node = new GameObject("Number", typeof(RectTransform));
                node.SetActive(false);
                var rect = (RectTransform)node.transform;
                rect.SetParent(overlay.transform, false);
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.sizeDelta = new Vector2(640f, 64f);
                Text label = node.AddComponent<Text>();
                label.font = font;
                label.fontSize = 26;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.supportRichText = false;
                label.raycastTarget = false;
                var shadow = node.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2(1f, -2f);
                shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                entries[i].Label = label;
                entries[i].Rect = rect;
            }
        }

        void Emit(Vector3 position, string text, Color color, float scale, bool callout, int lane, float offsetX)
        {
            // Prefer a free slot, then recycle the oldest when the entire pool is busy.
            for (int i = 0; i < Capacity && live < Capacity && entries[next].Duration > 0f; i++)
                next = (next + 1) % Capacity;

            ref Entry entry = ref entries[next];
            if (entry.Duration == 0f) live++;
            next = (next + 1) % Capacity;
            entry.Position = position;
            entry.OffsetX = offsetX;
            entry.Drift = callout ? new Vector2(0f, 98f) : new Vector2((lane % 5 - 2) * 17f, 68f);
            entry.Age = 0f;
            entry.Duration = callout ? 1.35f : 0.8f;
            entry.Scale = scale;
            entry.Alpha = color.a;
            entry.Label.text = text;
            color.a = 1f;
            entry.Label.color = color;
            entry.Label.canvasRenderer.SetAlpha(0f);
            entry.Rect.gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            if (live == 0) return;
            Camera cam = Camera.main;
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < Capacity; i++)
            {
                ref Entry entry = ref entries[i];
                if (entry.Duration == 0f) continue;
                entry.Age += dt;
                if (entry.Age >= entry.Duration)
                {
                    entry.Rect.gameObject.SetActive(false);
                    entry.Duration = 0f;
                    live--;
                    continue;
                }

                Vector3 screen = cam ? cam.WorldToScreenPoint(entry.Position) : Vector3.zero;
                if (screen.z <= 0f)
                {
                    entry.Label.canvasRenderer.SetAlpha(0f);
                    continue;
                }

                float t = entry.Age / entry.Duration;
                float rise = t * (2f - t);
                float pop = Mathf.Max(0f, 1f - 5f * t);
                float scale = entry.Scale * (1f + 0.3f * pop * pop);
                screen.x += entry.OffsetX * scale;
                entry.Rect.anchoredPosition = (Vector2)screen + entry.Drift * rise;
                entry.Rect.localScale = Vector3.one * scale;
                float fade = Mathf.InverseLerp(0.45f, 1f, t);
                entry.Label.canvasRenderer.SetAlpha(entry.Alpha * Mathf.SmoothStep(1f, 0f, fade));
            }
        }

        void OnDisable()
        {
            if (active == this) active = null;
            if (!overlay) return;
            overlay.gameObject.SetActive(false);
            Destroy(overlay.gameObject);
            overlay = null;
            live = next = 0;
            System.Array.Clear(entries, 0, entries.Length);
        }
    }
}
