using TheBond.Narrative;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// The Awakening Chamber and entry corridor before Sector 01: no enemies, no hazards, full Operative controls.
    /// A quiet header names the room and the way on; walking past <see cref="EntryTriggerX"/> at the corridor's end
    /// banks the run's buffs as the sector checkpoint and loads Sector 01. ESC returns to the main menu, and a safety
    /// net puts the Operative back on the NavMesh if she ever drops below y = -1.5.
    /// </summary>
    public class StartCorridorController : MonoBehaviour
    {
        public const string HeaderTitle = "AWAKENING CHAMBER";
        public const string HeaderHint = "PROCEED THROUGH THE CORRIDOR → SECTOR 01";
        public const string MenuHint = "[ESC] MAIN MENU";
        public const float FallLimit = -1.5f;
        const float FadeSeconds = 0.3f;
        /// <summary>Seconds each opening subtitle line stays up.</summary>
        public const float SubtitleSeconds = 3.5f;

        /// <summary>The awakening exchange shown in the bottom subtitle strip, one line at a time.</summary>
        public static readonly NarrativeLine[] OpeningLines =
        {
            new NarrativeLine(NarrativeSpeaker.DigitalPartner, "You're awake. They tore me out of you—but the tether held."),
            new NarrativeLine(NarrativeSpeaker.Operative, "My own voice. Through the corridor—let's see what they built."),
        };

        [SerializeField] Transform player;
        [SerializeField] float entryTriggerX = 25f;
        [SerializeField] string targetScene = "FirstArena";
        [SerializeField] string menuScene = "MainMenu";

        Vector3 spawn;
        Image fade;
        Text titleText, hintText, subtitleSpeaker, subtitleText;
        GameObject subtitleStrip;
        float subtitleStart;
        float transitionAt = -1f;
        bool loading;

        public float EntryTriggerX => entryTriggerX;
        public string TargetScene => targetScene;
        public bool TransitionTriggered { get; private set; }
        public int SafetySnaps { get; private set; }
        public Transform Player => player;
        /// <summary>Index of the opening line on screen, or -1 once the strip has hidden.</summary>
        public int SubtitleIndex { get; private set; } = -1;
        public bool SubtitleVisible => subtitleStrip != null && subtitleStrip.activeSelf;
        public string SubtitleText => SubtitleVisible ? subtitleText.text : null;
        public string HeaderText => titleText != null ? titleText.text + "  ·  " + hintText.text : null;

        public void Configure(Transform operative, float triggerX, string target)
        {
            player = operative;
            entryTriggerX = triggerX;
            targetScene = target;
        }

        void Awake()
        {
            Time.timeScale = 1f;
            BuildHud();
        }

        void Start()
        {
            if (player != null) spawn = player.position;
            subtitleStart = Time.unscaledTime;
            ShowSubtitle(0);
        }

        void UpdateSubtitle()
        {
            if (SubtitleIndex < 0) return;
            int index = Mathf.FloorToInt((Time.unscaledTime - subtitleStart) / SubtitleSeconds);
            if (index != SubtitleIndex) ShowSubtitle(index);
        }

        void ShowSubtitle(int index)
        {
            if (index >= OpeningLines.Length)
            {
                SubtitleIndex = -1;
                subtitleStrip.SetActive(false);
                return;
            }
            SubtitleIndex = index;
            NarrativeLine line = OpeningLines[index];
            bool partner = line.Speaker == NarrativeSpeaker.DigitalPartner;
            subtitleSpeaker.text = partner ? "PARTNER" : "OPERATIVE";
            subtitleSpeaker.color = partner ? new Color(0.35f, 0.93f, 1f) : new Color(1f, 0.72f, 0.36f);
            subtitleText.text = line.Text;
            subtitleStrip.SetActive(true);
        }

        void Update()
        {
            UpdateSubtitle();
            if (transitionAt >= 0f)
            {
                float t = (Time.unscaledTime - transitionAt) / FadeSeconds;
                fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t));
                if (t >= 1f && !loading)
                {
                    loading = true;
                    SceneManager.LoadScene(targetScene);
                }
                return;
            }
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SceneManager.LoadScene(menuScene);
                return;
            }
            if (player == null) return;
            if (player.position.y < FallLimit) SnapToSafeGround();
            if (player.position.x >= entryTriggerX) BeginTransition();
        }

        /// <summary>Banks the run's buffs as the sector checkpoint and fades into Sector 01 (once).</summary>
        public void BeginTransition()
        {
            if (TransitionTriggered) return;
            TransitionTriggered = true;
            NarrativeRun.SaveSectorBuffCheckpoint();
            transitionAt = Time.unscaledTime;
            fade.gameObject.SetActive(true);
        }

        /// <summary>Puts the Operative on the nearest NavMesh floor (else her spawn). True when she was moved.</summary>
        public bool SnapToSafeGround()
        {
            if (player == null) return false;
            Vector3 p = player.position;
            Vector3 target = NavMesh.SamplePosition(new Vector3(p.x, 0f, p.z), out NavMeshHit hit, 8f, NavMesh.AllAreas) ? hit.position : spawn;
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.position = target + Vector3.up * 0.05f;
            if (controller != null) controller.enabled = true;
            SafetySnaps++;
            return true;
        }

        void BuildHud()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasObject = new GameObject("Corridor HUD", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)canvasObject.transform;

            // Top-centre: a slim obsidian header with a thin cyan underline. Nothing here takes raycasts.
            RectTransform panel = Rect("Header", root, new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(760f, 96f));
            Image back = panel.gameObject.AddComponent<Image>();
            back.color = new Color(0.016f, 0.018f, 0.024f, 0.72f);
            RectTransform line = Rect("Underline", panel, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(760f, 2f));
            line.pivot = new Vector2(0.5f, 0f);
            line.gameObject.AddComponent<Image>().color = new Color(0.35f, 0.93f, 1f, 0.9f);
            titleText = MakeText("Title", panel, font, HeaderTitle, 26, new Color(0.35f, 0.93f, 1f), new Vector2(0f, -8f), FontStyle.Bold);
            hintText = MakeText("Hint", panel, font, HeaderHint, 22, new Color(0.93f, 0.91f, 0.86f), new Vector2(0f, -38f), FontStyle.Normal);
            MakeText("Menu", panel, font, MenuHint, 22, new Color(0.93f, 0.91f, 0.86f, 0.55f), new Vector2(0f, -64f), FontStyle.Normal);

            // Bottom-centre: a slim subtitle strip for the awakening exchange (non-blocking, hides after line 2).
            RectTransform strip = Rect("Opening Subtitle", root, new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(1100f, 84f));
            strip.gameObject.AddComponent<Image>().color = new Color(0.016f, 0.018f, 0.024f, 0.66f);
            subtitleSpeaker = MakeText("Speaker", strip, font, "", 22, Color.white, new Vector2(0f, -8f), FontStyle.Bold);
            subtitleText = MakeText("Line", strip, font, "", 24, new Color(0.95f, 0.93f, 0.88f), new Vector2(0f, -42f), FontStyle.Italic);
            ((RectTransform)subtitleText.transform).sizeDelta = new Vector2(1080f, 32f);
            subtitleStrip = strip.gameObject;
            subtitleStrip.SetActive(false);

            RectTransform fadeRect = Rect("Fade", root, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            fadeRect.anchorMin = Vector2.zero;
            fadeRect.anchorMax = Vector2.one;
            fade = fadeRect.gameObject.AddComponent<Image>();
            fade.color = new Color(0f, 0f, 0f, 0f);
            fade.gameObject.SetActive(false);

            foreach (Graphic g in canvasObject.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }

        static RectTransform Rect(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        static Text MakeText(string name, RectTransform parent, Font font, string value, int size, Color color, Vector2 position, FontStyle style)
        {
            RectTransform rect = Rect(name, parent, new Vector2(0.5f, 1f), position, new Vector2(740f, 28f));
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.75f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
