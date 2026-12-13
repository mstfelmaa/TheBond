using System.Collections.Generic;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace TheBond.Managers
{
    /// <summary>
    /// Polish layer of the HUD: the 0.25 s open animation and 0.35 s missclick guard on the buff picker and the clear
    /// card's replies, tier pills (NEW · LV.1 / UPGRADE · LV.2 / MAX · LV.3) and card-art fallbacks on the picker, and the
    /// fillable icon cards of the ability bar (RMB skill icon swaps with the equipped weapon).
    /// </summary>
    public partial class ArenaHud
    {
        /// <summary>Open animation length (unscaled s): scale 0.90 → 1, alpha 0 → 1, an 18 px upward slide.</summary>
        public const float RevealSeconds = 0.25f, RevealStartScale = 0.9f, RevealSlide = 18f;
        /// <summary>Unscaled seconds after a picker or reply card opens during which clicks and 1/2/3/Enter/R are ignored.</summary>
        public const float InputLockSeconds = 0.35f;

        float pickerOpenedAt = -10f, overlayOpenedAt = -10f;
        CanvasGroup pickerGroup, overlayCardGroup;
        CanvasGroup[] pickGroups, replyGroups;
        Text[] pickTiers;
        Image[] pickTierBacks;
        Vector3[] cardBaseScale = new Vector3[MaxCards];
        Vector2[] cardBasePos = new Vector2[MaxCards];
        Vector2[] replyBasePos;
        readonly Dictionary<string, Sprite> resourceArt = new Dictionary<string, Sprite>();
        Volume pickerBlurVolume;
        VolumeProfile pickerBlurProfile;

        /// <summary>Current URP Gaussian blur volume weight (0 closed → 1 picker open).</summary>
        public float PickerBlurWeight => pickerBlurVolume != null && pickerBlurVolume.enabled ? pickerBlurVolume.weight : 0f;

        // Ability icon cards
        sealed class AbilityCard
        {
            public Image Icon, Charge, Tile;
            public Text Badge;
        }
        AbilityCard railCard, dashCard, syncCard;

        // ------------------------------------------------------------------ Test-facing state
        public bool PickerInputLocked => TerminalPickerVisible && Time.unscaledTime - pickerOpenedAt < InputLockSeconds;
        public bool OverlayInputLocked => OverlayVisible && Time.unscaledTime - overlayOpenedAt < InputLockSeconds;
        /// <summary>0 → 1 progress of the picker's open animation.</summary>
        public float PickerReveal01 => Reveal01(pickerOpenedAt);
        public float OverlayReveal01 => Reveal01(overlayOpenedAt);
        public bool PickerCardsInteractable => pickerGroup != null && pickerGroup.interactable;
        public bool ReplyButtonsInteractable => overlayCardGroup != null && overlayCardGroup.interactable;
        /// <summary>Tier pills on the open picker's cards, e.g. "NEW · LV.1".</summary>
        public string[] TerminalCardTiers
        {
            get
            {
                var tiers = new List<string>();
                if (TerminalPickerVisible)
                    for (int i = 0; i < pickButtons.Length; i++) if (pickButtons[i].gameObject.activeSelf) tiers.Add(pickTiers[i].text);
                return tiers.ToArray();
            }
        }
        public string[] TerminalCardEffects
        {
            get
            {
                var effects = new List<string>();
                if (TerminalPickerVisible)
                    for (int i = 0; i < pickButtons.Length; i++) if (pickButtons[i].gameObject.activeSelf) effects.Add(pickEffects[i].text);
                return effects.ToArray();
            }
        }
        public Sprite RmbIconSprite => railCard != null ? railCard.Icon.sprite : null;
        public float RailIconFill01 => railCard != null ? railCard.Charge.fillAmount : 0f;
        public float DashIconFill01 => dashCard != null ? dashCard.Charge.fillAmount : 0f;
        public float SyncIconFill01 => syncCard != null ? syncCard.Charge.fillAmount : 0f;
        public string[] AbilityBadges => railCard == null ? new string[0] : new[] { railCard.Badge.text, dashCard.Badge.text, syncCard.Badge.text };

        static float Reveal01(float openedAt) => Mathf.Clamp01((Time.unscaledTime - openedAt) / RevealSeconds);
        static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        // ------------------------------------------------------------------ Input path (clicks and keys), guarded
        /// <summary>A click or 1/2/3 on a picker card. Ignored during the open guard; otherwise installs it.</summary>
        public bool SubmitCardInput(int index)
        {
            if (!TerminalPickerVisible || PickerInputLocked) return false;
            bool before = TerminalPickerVisible;
            PickTerminalCard(index);
            return before && !TerminalPickerVisible;
        }

        /// <summary>A click or 1/2 on a reply. Ignored during the open guard; otherwise picks it.</summary>
        public bool SubmitReplyInput(int index)
        {
            if (!OverlayVisible || OverlayInputLocked || flow == null || flow.ChoiceResolved) return false;
            ChooseReply(index);
            return flow.ChoiceResolved;
        }

        void MarkPickerOpened()
        {
            pickerOpenedAt = Time.unscaledTime;
            ApplyReveal();
        }

        void MarkOverlayOpened()
        {
            overlayOpenedAt = Time.unscaledTime;
            ApplyReveal();
        }

        /// <summary>Drives the open animation and the guard's interactable flag (unscaled time, so it runs while paused).</summary>
        void ApplyReveal()
        {
            if (pickerGroup != null && TerminalPickerVisible)
            {
                float e = EaseOut(PickerReveal01);
                for (int i = 0; i < pickButtons.Length; i++)
                {
                    if (!pickButtons[i].gameObject.activeSelf) continue;
                    var rect = (RectTransform)pickButtons[i].transform;
                    rect.localScale = cardBaseScale[i] * Mathf.Lerp(RevealStartScale, 1f, e);
                    rect.anchoredPosition = cardBasePos[i] + new Vector2(0f, -RevealSlide * (1f - e));
                    pickGroups[i].alpha = e;
                }
                pickerGroup.interactable = !PickerInputLocked;
            }
            if (overlayCardGroup != null && OverlayVisible)
            {
                float e = EaseOut(OverlayReveal01);
                for (int i = 0; i < replyButtons.Length; i++)
                {
                    var rect = (RectTransform)replyButtons[i].transform;
                    rect.localScale = Vector3.one * Mathf.Lerp(RevealStartScale, 1f, e);
                    rect.anchoredPosition = replyBasePos[i] + new Vector2(0f, -RevealSlide * (1f - e));
                    replyGroups[i].alpha = e;
                }
                overlayCardGroup.interactable = !OverlayInputLocked;
            }
            UpdatePickerBlur(TerminalPickerVisible ? EaseOut(PickerReveal01) : 0f);
        }

        void UpdatePickerBlur(float targetWeight)
        {
            if (targetWeight <= 0.001f)
            {
                if (pickerBlurVolume != null)
                {
                    pickerBlurVolume.weight = 0f;
                    pickerBlurVolume.enabled = false;
                }
                return;
            }
            if (pickerBlurVolume == null)
            {
                var go = new GameObject("Picker Blur Volume") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                pickerBlurVolume = go.AddComponent<Volume>();
                pickerBlurVolume.isGlobal = true;
                pickerBlurVolume.priority = 100f;
                pickerBlurVolume.weight = 0f;
                pickerBlurProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                pickerBlurProfile.hideFlags = HideFlags.DontSave;
                DepthOfField dof = pickerBlurProfile.Add<DepthOfField>(true);
                dof.active = true;
                dof.mode.Override(DepthOfFieldMode.Gaussian);
                dof.gaussianStart.Override(0f);
                dof.gaussianEnd.Override(0.5f);
                dof.gaussianMaxRadius.Override(1.5f);
                dof.highQualitySampling.Override(true);
                pickerBlurVolume.sharedProfile = pickerBlurProfile;
            }
            pickerBlurVolume.enabled = true;
            pickerBlurVolume.weight = Mathf.Clamp01(targetWeight);
        }

        void CleanupPickerBlur()
        {
            UpdatePickerBlur(0f);
            if (pickerBlurVolume != null)
            {
                if (Application.isPlaying) Destroy(pickerBlurVolume.gameObject);
                else DestroyImmediate(pickerBlurVolume.gameObject);
                pickerBlurVolume = null;
            }
            if (pickerBlurProfile != null)
            {
                if (Application.isPlaying) Destroy(pickerBlurProfile);
                else DestroyImmediate(pickerBlurProfile);
                pickerBlurProfile = null;
            }
        }

        // ------------------------------------------------------------------ Card art and tiers
        /// <summary>Serialized card art first, then Resources/CardArt/Card_{id}; null when neither exists.</summary>
        Sprite ArtFor(string id)
        {
            foreach (CardArt art in cardArt) if (art.id == id && art.sprite != null) return art.sprite;
            if (string.IsNullOrEmpty(id)) return null;
            if (!resourceArt.TryGetValue(id, out Sprite sprite))
            {
                sprite = Resources.Load<Sprite>("CardArt/Card_" + id);
                resourceArt[id] = sprite;
            }
            return sprite;
        }

        /// <summary>Paints card <paramref name="i"/>'s art (or a category-tinted crest), tier pill and tier-scaled copy.</summary>
        void PaintCard(int i, StatusEffect card, Color rim)
        {
            Sprite art = ArtFor(card.Id);
            if (art != null)
            {
                pickArt[i].sprite = art;
                pickArt[i].color = Color.white;
            }
            else
            {
                pickArt[i].sprite = HudIconFactory.Get(HudIconFactory.Icon.Crest);
                pickArt[i].color = new Color(rim.r, rim.g, rim.b, 0.55f);
            }
            int level = UpgradeLevels.NextLevel(card.Id);
            pickTiers[i].text = UpgradeCardText.TierPill(level);
            Color pill = level <= 1 ? Cyan : level >= UpgradeLevels.MaxLevel ? CpuGold : Amber;
            pickTiers[i].color = pill;
            pickTierBacks[i].color = new Color(pill.r * 0.12f, pill.g * 0.12f, pill.b * 0.12f, 0.92f);
            pickEffects[i].text = UpgradeCardText.Effect(card.Id, level);
        }

        void BuildCardPolish(int i, RectTransform rim, RectTransform face)
        {
            pickGroups[i] = rim.gameObject.AddComponent<CanvasGroup>();
            // Sits on the plain lower part of the art, just above the band, clear of the art's corner marks.
            RectTransform pill = new GameObject("Tier Pill", typeof(RectTransform)).GetComponent<RectTransform>();
            pill.SetParent(face, false);
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0f, PickBand);
            pill.anchoredPosition = new Vector2(14f, 10f);
            pill.sizeDelta = new Vector2(230f, 36f);
            pickTierBacks[i] = AddImage(pill.gameObject, new Color(0f, 0f, 0f, 0.9f));
            pickTierBacks[i].raycastTarget = false;
            pickTiers[i] = Crisp(Label("Tier", pill, "", MinFontSize, Cyan, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true));
            Stretch(pickTiers[i].rectTransform, pill);
        }

        // ------------------------------------------------------------------ Ability icon cards
        /// <summary>One fillable icon card: dark tile with the icon, a bottom-up charge fill, a key badge, then the
        /// skill name and state beside it, and the thin charge bar along the bottom.</summary>
        RectTransform IconAbilitySlot(RectTransform parent, string badge, string name, HudIconFactory.Icon icon, int index, Color accent,
            out Text title, out Text state, out FrameLines frame, out AbilityCard card)
        {
            RectTransform slot = Box(badge + " Slot", parent, new Vector2(0f, 1f), new Vector2(index * (SlotWidth + SlotGap), 0f), new Vector2(SlotWidth, SlotHeight));
            frame = Frame(slot, Obsidian, Hairline, Border);
            RectTransform tile = Box("Icon Tile", slot, new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(74f, 74f));
            card = new AbilityCard { Tile = AddImage(tile.gameObject, new Color(0.05f, 0.06f, 0.08f, 1f)) };
            card.Tile.raycastTarget = false;
            RectTransform charge = Stretch(new GameObject("Charge Fill", typeof(RectTransform)).GetComponent<RectTransform>(), tile);
            card.Charge = AddImage(charge.gameObject, new Color(accent.r, accent.g, accent.b, 0.32f));
            card.Charge.type = Image.Type.Filled;
            card.Charge.fillMethod = Image.FillMethod.Vertical;
            card.Charge.fillOrigin = (int)Image.OriginVertical.Bottom;
            card.Charge.fillAmount = 1f;
            card.Charge.raycastTarget = false;
            RectTransform iconRect = Box("Icon", tile, new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(48f, 48f));
            card.Icon = AddImage(iconRect.gameObject, accent);
            card.Icon.sprite = HudIconFactory.Get(icon);
            card.Icon.preserveAspect = true;
            card.Icon.raycastTarget = false;
            RectTransform badgeRect = Box("Key Badge", tile, new Vector2(0.5f, 0f), new Vector2(0f, -10f), new Vector2(96f, 28f));
            badgeRect.pivot = new Vector2(0.5f, 0f);
            AddImage(badgeRect.gameObject, new Color(0.93f, 0.91f, 0.86f, 0.95f)).raycastTarget = false;
            card.Badge = Label("Key", badgeRect, badge, MinFontSize, new Color(0.02f, 0.02f, 0.03f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, centre: true);
            Stretch(card.Badge.rectTransform, badgeRect);
            card.Badge.fontStyle = FontStyle.Bold;
            card.Badge.gameObject.AddComponent<Outline>().effectColor = new Color(0.93f, 0.91f, 0.86f, 0.4f);
            card.Badge.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0f);
            title = Crisp(Label("Skill", slot, name, 24, Color.white, TextAnchor.MiddleLeft, new Vector2(98f, -8f), new Vector2(SlotWidth - 110f, 30f)));
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 18;
            title.resizeTextMaxSize = 24;
            state = Crisp(Label("State", slot, "", 22, Ivory, TextAnchor.MiddleLeft, new Vector2(98f, -40f), new Vector2(SlotWidth - 110f, 26f)));
            state.resizeTextForBestFit = true;
            state.resizeTextMinSize = 16;
            state.resizeTextMaxSize = 22;
            return Bar(slot, "Charge", new Vector2(98f, -74f), SlotWidth - 112f, 6f, accent, out _);
        }

        /// <summary>Charge fill (0 empty → 1 ready) and ready glow on an icon card.</summary>
        static void SetAbilityCard(AbilityCard card, float charge01, bool ready, Color accent)
        {
            card.Charge.fillAmount = Mathf.Clamp01(charge01);
            card.Icon.color = ready ? Color.white : new Color(accent.r, accent.g, accent.b, 0.55f);
            card.Charge.color = new Color(accent.r, accent.g, accent.b, ready ? 0.42f : 0.26f);
        }

        void UpdateAbilityIcons(float rail, float dash, float sync, bool syncReady)
        {
            if (railCard == null) return;
            WeaponId weapon = RunEconomy.EquippedWeapon;
            Sprite skill = HudIconFactory.Get(HudIconFactory.SkillIcon(weapon));
            if (railCard.Icon.sprite != skill) railCard.Icon.sprite = skill;
            SetAbilityCard(railCard, rail, rail >= 1f, Amber);
            SetAbilityCard(dashCard, dash, dash >= 1f, Ivory);
            SetAbilityCard(syncCard, sync, syncReady, Cyan);
        }

        /// <summary>True while the HUD's own pause hold (picker / Esc menu) has this control switched off.</summary>
        public bool HoldsControl(Behaviour control) => control != null && pausedControls.Contains(control);
    }
}
