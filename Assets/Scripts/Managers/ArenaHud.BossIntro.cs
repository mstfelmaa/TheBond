using UnityEngine;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Boss entry banner: the first time the sector's boss bar comes up, a 1.2 s (unscaled) title strip plays in the
    /// upper centre: 0.18 s fade + scale in, 0.78 s hold, 0.24 s fade out. Once per sector: a replica rebirth or a
    /// Twin Vanguard target swap never replays it. Never takes raycasts.
    /// </summary>
    public partial class ArenaHud
    {
        public const float BossIntroInSeconds = 0.18f, BossIntroHoldSeconds = 0.78f, BossIntroOutSeconds = 0.24f;
        public const float BossIntroSeconds = BossIntroInSeconds + BossIntroHoldSeconds + BossIntroOutSeconds;

        GameObject bossIntro;
        CanvasGroup bossIntroGroup;
        RectTransform bossIntroRect;
        Text bossIntroLabel;
        float bossIntroStart = -1f;

        public bool BossIntroVisible => bossIntro != null && bossIntro.activeSelf;
        public string BossIntroText => bossIntroLabel != null ? bossIntroLabel.text : null;
        public int BossIntroTriggerCount { get; private set; }

        /// <summary>Banner title per sector (1-5); any other boss falls back to its display name.</summary>
        public static string BossIntroTitle(int sector, string bossDisplayName) => sector switch
        {
            1 => "APEX THREAT // SAND WORM",
            2 => "APEX THREAT // CYBER SPIDER",
            3 => "APEX THREAT // TWIN VANGUARD",
            4 => "APEX THREAT // IRON WARDEN MECHA",
            5 => "FINAL MIRROR // REPLICA",
            _ => "APEX THREAT // " + (bossDisplayName ?? "UNKNOWN").ToUpperInvariant(),
        };

        void BuildBossIntro(RectTransform root)
        {
            // Under the boss bar and the comms banner (-156..-236), so the boss's comms line stays readable.
            RectTransform strip = Box("Boss Intro", root, new Vector2(0.5f, 1f), new Vector2(0f, -248f), new Vector2(820f, 70f));
            AddImage(strip.gameObject, new Color(0.012f, 0.014f, 0.02f, 0.82f));
            RectTransform top = Box("Top Line", strip, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(820f, 2f));
            AddImage(top.gameObject, Cyan);
            RectTransform bottom = Box("Bottom Line", strip, new Vector2(0.5f, 1f), new Vector2(0f, -68f), new Vector2(820f, 2f));
            AddImage(bottom.gameObject, OverchargeGold);
            bossIntroLabel = Crisp(Label("Title", strip, "", 34, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(bossIntroLabel.rectTransform, strip);
            bossIntroLabel.fontStyle = FontStyle.Bold;
            bossIntroGroup = strip.gameObject.AddComponent<CanvasGroup>();
            bossIntroGroup.blocksRaycasts = false;
            bossIntroGroup.interactable = false;
            foreach (Graphic g in strip.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            bossIntroRect = strip;
            bossIntro = strip.gameObject;
            bossIntro.SetActive(false);
        }

        /// <summary>Called from UpdateBoss with the boss bar's state; plays once the climax encounter is on.</summary>
        void UpdateBossIntro(bool bossActive)
        {
            if (bossIntro == null) return;
            // The encounter proper: the boss is awake and the player has reached the climax zone (as the boss comms).
            bool encounter = bossActive && zones != null && zones.CurrentZone >= zones.ZoneCount;
            if (encounter && BossIntroTriggerCount == 0)
            {
                BossIntroTriggerCount = 1;
                bossIntroStart = Time.unscaledTime;
                bossIntroLabel.text = BossIntroTitle(flow != null ? flow.SectorNumber : 0, zones != null ? zones.BossDisplayName : null);
                bossIntro.SetActive(true);
            }
            if (!bossIntro.activeSelf) return;
            float t = Time.unscaledTime - bossIntroStart;
            if (t >= BossIntroSeconds)
            {
                bossIntro.SetActive(false);
                return;
            }
            float alpha, scale = 1f;
            if (t < BossIntroInSeconds)
            {
                float k = t / BossIntroInSeconds;
                alpha = k;
                scale = Mathf.Lerp(0.92f, 1f, 1f - (1f - k) * (1f - k));
            }
            else if (t < BossIntroInSeconds + BossIntroHoldSeconds) alpha = 1f;
            else alpha = 1f - (t - BossIntroInSeconds - BossIntroHoldSeconds) / BossIntroOutSeconds;
            bossIntroGroup.alpha = Mathf.Clamp01(alpha);
            bossIntroRect.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
