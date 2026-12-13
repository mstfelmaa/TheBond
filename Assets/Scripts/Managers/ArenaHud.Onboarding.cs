using TheBond.Player;
using UnityEngine;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Sector 1 micro-onboarding: a small COMBAT BASICS checklist on the right, under the run economy and Last Stand
    /// status. Three steps tick off live from CORE's events (fire / weapon skill, Soul Dash through the partner, Bond
    /// Sync). It fades out 1.2 s after the last tick, or as soon as the boss encounter starts. Never takes raycasts.
    /// </summary>
    public partial class ArenaHud
    {
        public const int OnboardingStepCount = 3;
        public const float OnboardingHoldSeconds = 1.2f, OnboardingFadeSeconds = 0.6f, OnboardingPulseSeconds = 0.45f;
        static readonly Color OnboardingDone = new Color(0.25f, 1f, 0.72f);
        static readonly (string key, string action)[] OnboardingSteps =
        {
            ("LMB / RMB", "Fire & Weapon Skill"),
            ("SHIFT through Partner", "Soul Dash (hits Digital!)"),
            ("Q", "Bond Sync"),
        };

        GameObject onboardingPanel;
        CanvasGroup onboardingPanelGroup;
        readonly bool[] onboardingDone = new bool[OnboardingStepCount];
        readonly float[] onboardingDoneAt = new float[OnboardingStepCount];
        Image[] onboardingBoxes, onboardingTicks, onboardingRows;
        Text[] onboardingKeys;
        float onboardingAllDoneAt = -1f, onboardingFadeStart = -1f;
        PlayerShooter onboardingShooter;
        PlayerAltFire onboardingAltFire;
        PlayerSoulLink onboardingSoulLink;
        PlayerBondSync onboardingBondSync;
        static Sprite tickSprite;

        /// <summary>The COMBAT BASICS checklist is up. (OnboardingVisible is the older Sector 1 controls strip.)</summary>
        public bool MicroOnboardingVisible => onboardingPanel != null && onboardingPanel.activeSelf;
        public int OnboardingCompletedCount
        {
            get
            {
                int done = 0;
                foreach (bool step in onboardingDone) if (step) done++;
                return done;
            }
        }
        public bool IsOnboardingStepDone(int index) => index >= 0 && index < OnboardingStepCount && onboardingDone[index];
        /// <summary>The panel's current alpha (1 shown, fading to 0).</summary>
        public float MicroOnboardingAlpha => onboardingPanelGroup != null ? onboardingPanelGroup.alpha : 0f;

        void BuildOnboarding(RectTransform root)
        {
            // Right column, under Run Economy (-140), Last Stand (-252) and the Soul Overcharge badge (-312..-372).
            RectTransform panel = Box("Combat Basics", root, new Vector2(1f, 1f), new Vector2(-28f, -384f), new Vector2(360f, 232f));
            Frame(panel, Obsidian, new Color(Hairline.r, Hairline.g, Hairline.b, 0.45f), 1f);
            AddImage(Box("Accent", panel, new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 232f)).gameObject, Cyan);
            onboardingPanelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            onboardingPanelGroup.blocksRaycasts = false;
            onboardingPanelGroup.interactable = false;
            Crisp(Label("Header", panel, "COMBAT BASICS", MinFontSize, Cyan, TextAnchor.MiddleLeft, new Vector2(18f, -8f), new Vector2(320f, 28f)))
                .fontStyle = FontStyle.Bold;

            onboardingBoxes = new Image[OnboardingStepCount];
            onboardingTicks = new Image[OnboardingStepCount];
            onboardingRows = new Image[OnboardingStepCount];
            onboardingKeys = new Text[OnboardingStepCount];
            for (int i = 0; i < OnboardingStepCount; i++)
            {
                float y = -44f - i * 62f;
                RectTransform row = Box("Step " + (i + 1), panel, new Vector2(0f, 1f), new Vector2(10f, y), new Vector2(340f, 58f));
                onboardingRows[i] = AddImage(row.gameObject, new Color(1f, 1f, 1f, 0f));
                // Checkbox: a hairline square; done fills it emerald with a tick.
                RectTransform box = Box("Box", row, new Vector2(0f, 1f), new Vector2(8f, -16f), new Vector2(24f, 24f));
                Frame(box, new Color(0f, 0f, 0f, 0.35f), Ivory, 2f);
                onboardingBoxes[i] = box.GetComponent<Image>();
                RectTransform tick = Box("Tick", box, new Vector2(0f, 1f), Vector2.zero, new Vector2(24f, 24f));
                onboardingTicks[i] = AddImage(tick.gameObject, Color.black);
                onboardingTicks[i].sprite = TickSprite();
                onboardingTicks[i].gameObject.SetActive(false);
                onboardingKeys[i] = Crisp(Label("Key", row, OnboardingSteps[i].key, MinFontSize, CpuGold, TextAnchor.MiddleLeft, new Vector2(44f, -2f), new Vector2(290f, 28f)));
                onboardingKeys[i].fontStyle = FontStyle.Bold;
                Crisp(Label("Action", row, OnboardingSteps[i].action, MinFontSize, Ivory, TextAnchor.MiddleLeft, new Vector2(44f, -28f), new Vector2(290f, 28f)));
            }
            foreach (Graphic g in panel.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            onboardingPanel = panel.gameObject;
            onboardingPanel.SetActive(false);
        }

        void StartOnboarding()
        {
            if (onboardingPanel == null || flow == null || flow.SectorNumber != 1 || flow.Player == null) return;
            GameObject player = flow.Player.gameObject;
            onboardingShooter = player.GetComponent<PlayerShooter>();
            onboardingAltFire = player.GetComponent<PlayerAltFire>();
            onboardingSoulLink = player.GetComponent<PlayerSoulLink>();
            onboardingBondSync = player.GetComponent<PlayerBondSync>();
            if (onboardingShooter != null) { onboardingShooter.Fired += OnOnboardingFired; onboardingShooter.Slashed += OnOnboardingSlashed; }
            if (onboardingAltFire != null) onboardingAltFire.SkillUsed += OnOnboardingSkill;
            if (onboardingSoulLink != null) onboardingSoulLink.SoulDashTriggered += OnOnboardingSoulDash;
            if (onboardingBondSync != null) onboardingBondSync.SyncTriggered += OnOnboardingSync;
            onboardingPanelGroup.alpha = 1f;
            onboardingPanel.SetActive(true);
        }

        void StopOnboarding()
        {
            if (onboardingShooter != null) { onboardingShooter.Fired -= OnOnboardingFired; onboardingShooter.Slashed -= OnOnboardingSlashed; }
            if (onboardingAltFire != null) onboardingAltFire.SkillUsed -= OnOnboardingSkill;
            if (onboardingSoulLink != null) onboardingSoulLink.SoulDashTriggered -= OnOnboardingSoulDash;
            if (onboardingBondSync != null) onboardingBondSync.SyncTriggered -= OnOnboardingSync;
            onboardingShooter = null;
            onboardingAltFire = null;
            onboardingSoulLink = null;
            onboardingBondSync = null;
        }

        void OnOnboardingFired(PlayerProjectile _) => CompleteOnboardingStep(0);
        void OnOnboardingSlashed(MeleeSlash _) => CompleteOnboardingStep(0);
        void OnOnboardingSkill(AltSkill _) => CompleteOnboardingStep(0);
        void OnOnboardingSoulDash() => CompleteOnboardingStep(1);
        void OnOnboardingSync(BondSyncTier _) => CompleteOnboardingStep(2);

        void CompleteOnboardingStep(int index)
        {
            if (!MicroOnboardingVisible || onboardingDone[index]) return;
            onboardingDone[index] = true;
            onboardingDoneAt[index] = Time.unscaledTime;
            onboardingTicks[index].gameObject.SetActive(true);
            onboardingBoxes[index].color = OnboardingDone;
            onboardingKeys[index].color = OnboardingDone;
            if (OnboardingCompletedCount == OnboardingStepCount && onboardingAllDoneAt < 0f) onboardingAllDoneAt = Time.unscaledTime;
        }

        void UpdateOnboarding()
        {
            if (!MicroOnboardingVisible) return;
            float now = Time.unscaledTime;
            // Highlight pulse on a fresh tick: the row flashes emerald and settles.
            for (int i = 0; i < OnboardingStepCount; i++)
            {
                float since = onboardingDone[i] ? now - onboardingDoneAt[i] : float.MaxValue;
                float pulse = since < OnboardingPulseSeconds ? 1f - since / OnboardingPulseSeconds : 0f;
                onboardingRows[i].color = new Color(OnboardingDone.r, OnboardingDone.g, OnboardingDone.b, 0.28f * pulse);
            }
            bool bossStarted = zones != null && zones.ZoneCount > 1 && zones.CurrentZone >= zones.ZoneCount;   // boss zone reached
            if (onboardingFadeStart < 0f && (bossStarted || (onboardingAllDoneAt >= 0f && now - onboardingAllDoneAt >= OnboardingHoldSeconds)))
                onboardingFadeStart = now;
            if (onboardingFadeStart < 0f) return;
            float t = (now - onboardingFadeStart) / OnboardingFadeSeconds;
            onboardingPanelGroup.alpha = Mathf.Clamp01(1f - t);
            if (t >= 1f)
            {
                onboardingPanel.SetActive(false);
                StopOnboarding();
            }
        }

        /// <summary>A white tick mark on transparent, drawn once (32x32).</summary>
        static Sprite TickSprite()
        {
            if (tickSprite != null) return tickSprite;
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            Vector2 a = new Vector2(7f, 16f), b = new Vector2(13f, 9f), c = new Vector2(25f, 24f);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Min(SegmentDistance(p, a, b), SegmentDistance(p, b, c));
                    byte alpha = (byte)(Mathf.Clamp01(3.2f - d) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            tickSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            tickSprite.name = "Onboarding Tick";
            return tickSprite;
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
