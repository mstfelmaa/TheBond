using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Readability cues for Soul Energy:
    /// a subtle cyan halo ring at the Operative's feet while the Partner's fast regen is active
    /// (PlayerEnergyAmmo.IsNearPartner) or while Soul Overcharge is on (brighter, cyan-gold), and a quick nozzle spark
    /// flicker at the muzzle on PlayerEnergyAmmo.DryFired. Purely visual; it never changes ammo or damage.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerEnergyCue : MonoBehaviour
    {
        [SerializeField] private PlayerEnergyAmmo energy;
        [SerializeField] private PlayerSoulLink soulLink;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private Health health;
        [Tooltip("Optional base material (HDR unlit) for the halo and sparks.")]
        [SerializeField] private Material cueMaterial;

        [Header("Halo")]
        [SerializeField, Min(0.1f)] private float haloRadius = 0.85f;
        [SerializeField, Min(0.005f)] private float haloWidth = 0.05f;
        [SerializeField, Min(0f)] private float haloHeight = 0.06f;
        [SerializeField] private Color regenColor = new Color(0.3f, 2.2f, 2.8f, 0.85f);
        [SerializeField] private Color overchargeColor = new Color(2.6f, 4.6f, 4.2f, 1f);
        [SerializeField, Min(0f)] private float pulseSpeed = 3.2f;
        [SerializeField, Min(0.1f)] private float fadeSpeed = 6f;

        [Header("Dry fire")]
        [SerializeField] private Color drySparkColor = new Color(2.2f, 3.4f, 4f, 1f);
        [Tooltip("Minimum real seconds between nozzle flickers while the trigger is held on an empty pool.")]
        [SerializeField, Min(0f)] private float dryRepeat = 0.16f;

        private const int Segments = 48;
        private LineRenderer halo;
        private Material haloMaterial;
        private float haloAlpha;
        private float nextDryTime = float.NegativeInfinity;

        /// <summary>True while the halo cue should show (fast regen near the Partner, or Soul Overcharge).</summary>
        public bool IsHaloActive =>
            (health == null || !health.IsDead) &&
            ((energy != null && energy.IsNearPartner) || (soulLink != null && soulLink.IsSoulOvercharged));
        /// <summary>True while the halo is drawn (it fades in and out).</summary>
        public bool IsHaloVisible => halo != null && halo.enabled;
        public bool IsOverchargeLook => soulLink != null && soulLink.IsSoulOvercharged;
        public LineRenderer Halo => halo;
        public int DryFireCueCount { get; private set; }

        private void Awake()
        {
            if (energy == null) energy = GetComponent<PlayerEnergyAmmo>();
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (shooter == null) shooter = GetComponent<PlayerShooter>();
            if (health == null) health = GetComponent<Health>();
            BuildHalo();
        }

        private void OnEnable()
        {
            if (energy != null) energy.DryFired += HandleDryFire;
        }

        private void OnDisable()
        {
            if (energy != null) energy.DryFired -= HandleDryFire;
            haloAlpha = 0f;
            if (halo != null) halo.enabled = false;
        }

        private void OnDestroy()
        {
            if (haloMaterial != null) Destroy(haloMaterial);
        }

        private void LateUpdate()
        {
            if (halo == null) return;
            bool active = IsHaloActive;
            haloAlpha = Mathf.MoveTowards(haloAlpha, active ? 1f : 0f, fadeSpeed * Time.deltaTime);
            if (active && haloAlpha <= 0f) haloAlpha = 0.01f; // show from the first frame it is active
            halo.enabled = haloAlpha > 0f;
            if (!halo.enabled) return;

            bool over = IsOverchargeLook;
            Color c = over ? overchargeColor : regenColor;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * pulseSpeed * (over ? 2f : 1f) * Mathf.PI * 2f);
            c *= pulse;
            c.a = (over ? overchargeColor.a : regenColor.a) * haloAlpha;
            if (haloMaterial != null)
            {
                if (haloMaterial.HasProperty("_BaseColor")) haloMaterial.SetColor("_BaseColor", c);
                if (haloMaterial.HasProperty("_Color")) haloMaterial.SetColor("_Color", c);
            }
            halo.startColor = halo.endColor = c;
            float w = haloWidth * (over ? 1.6f : 1f) * (0.6f + 0.4f * haloAlpha);
            halo.startWidth = halo.endWidth = w;
            float r = haloRadius * (over ? 1.12f : 1f) * (0.92f + 0.08f * pulse);
            halo.transform.localScale = new Vector3(r, r, 1f);
        }

        private void HandleDryFire(WeaponId _)
        {
            if (Time.unscaledTime < nextDryTime) return;
            nextDryTime = Time.unscaledTime + dryRepeat;
            DryFireCueCount++;
            Transform muzzle = shooter != null ? shooter.Muzzle : null;
            Vector3 p = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.1f;
            Vector3 dir = muzzle != null ? muzzle.forward : transform.forward;
            PlayerVfx.Sparks(cueMaterial, drySparkColor, p, dir, 4, 0.16f, 0.06f, "VFX_DryFireSparks");
        }

        private void BuildHalo()
        {
            var go = new GameObject("VFX_EnergyHalo");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, haloHeight, 0f);
            halo = go.AddComponent<LineRenderer>();
            halo.useWorldSpace = false;
            halo.loop = true;
            halo.positionCount = Segments;
            halo.alignment = LineAlignment.TransformZ;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            // TransformZ alignment: the ring is drawn on the local XY plane, rotated to lie flat on the floor (XZ).
            for (int i = 0; i < Segments; i++)
            {
                float a = i / (float)Segments * Mathf.PI * 2f;
                halo.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
            }
            halo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            halo.receiveShadows = false;
            haloMaterial = PlayerVfx.MakeMaterial(cueMaterial, regenColor);
            haloMaterial.name = "VFX_EnergyHalo (runtime)";
            halo.sharedMaterial = haloMaterial;
            halo.startWidth = halo.endWidth = haloWidth;
            halo.enabled = false;
        }
    }
}
