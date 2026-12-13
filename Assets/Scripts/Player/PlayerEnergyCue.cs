using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Readability cues for Soul Energy:
    /// a subtle cyan halo ring at the Operative's feet while the Partner's fast regen is active
    /// (PlayerEnergyAmmo.IsNearPartner) or while Soul Overcharge is on (brighter, cyan-gold), and a quick nozzle spark
    /// flicker at the muzzle on PlayerEnergyAmmo.DryFired, and a small world-space reload bar above the Operative
    /// (VFX_WorldReloadBar) that only shows while PlayerEnergyAmmo.IsReloading, filling amber -> cyan with
    /// ReloadProgress01 and popping bright cyan for 0.18 s on ReloadFinished. A thin bright gold marker on the bar shows the
    /// Perfect Reload window (PerfectWindowMin..Max); on PerfectReloadTriggered the bar flashes gold for 0.28 s with a
    /// golden ring and spark pop above the Operative. Purely visual; it never changes ammo or damage.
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

        [Header("World reload bar")]
        [Tooltip("Height of the bar above the Operative's feet (m).")]
        [SerializeField, Min(0f)] private float reloadBarHeight = 2.25f;
        [SerializeField, Min(0.05f)] private float reloadBarWidth = 0.95f;
        [SerializeField, Min(0.01f)] private float reloadBarThickness = 0.085f;
        [SerializeField] private Color reloadBarBacking = new Color(0.018f, 0.022f, 0.03f, 0.92f);
        [SerializeField] private Color reloadFillStart = new Color(4.2f, 2.1f, 0.35f, 1f);
        [SerializeField] private Color reloadFillEnd = new Color(0.35f, 3.4f, 4.4f, 1f);
        [SerializeField] private Color reloadFlashColor = new Color(1.6f, 6.5f, 8f, 1f);
        [SerializeField, Min(0.01f)] private float reloadFlashDuration = 0.18f;
        [Tooltip("How fast the bar fades/scales in (1/s).")]
        [SerializeField, Min(0.1f)] private float reloadBarAppearSpeed = 12f;

        [Header("Perfect Reload")]
        [SerializeField] private Color perfectZoneColor = new Color(5.2f, 3.6f, 0.7f, 1f);
        [Tooltip("Marker brightness while the window is spent (missed attempt).")]
        [SerializeField, Range(0f, 1f)] private float perfectZoneSpentDim = 0.3f;
        [SerializeField] private Color perfectFlashColor = new Color(8f, 6f, 1.4f, 1f);
        [SerializeField, Min(0.01f)] private float perfectFlashDuration = 0.28f;
        [SerializeField, Min(0.1f)] private float perfectRingRadius = 0.75f;

        private const int Segments = 48;
        private GameObject reloadBar;
        private LineRenderer reloadBack;
        private LineRenderer reloadFill;
        private Material reloadBackMaterial;
        private Material reloadFillMaterial;
        private float reloadBarAppear;
        private float reloadFlashRemaining;
        private float reloadFlashLength = 0.18f;
        private bool perfectFlash;
        // A thin quad (not a third LineRenderer) so the bar keeps exactly its backing + fill lines.
        private MeshRenderer perfectZone;
        private Mesh perfectZoneMesh;
        private Material perfectZoneMaterial;
        private bool reloadSubscribed;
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
        /// <summary>True while the world reload bar is shown (reloading, or its completion flash).</summary>
        public bool IsReloadBarVisible => reloadBar != null && reloadBar.activeSelf;
        /// <summary>Progress the bar shows: ReloadProgress01 while reloading, 1 during the flash, 0 when hidden.</summary>
        public float ReloadBarProgress01 =>
            !IsReloadBarVisible || energy == null ? 0f : energy.IsReloading ? Mathf.Clamp01(energy.ReloadProgress01) : 1f;
        /// <summary>Completion flashes shown (one per ReloadFinished while alive).</summary>
        public int ReloadFlashCount { get; private set; }
        public GameObject ReloadBar => reloadBar;
        public bool IsReloadFlashing => reloadFlashRemaining > 0f;
        /// <summary>The thin gold marker quad over the Perfect Reload window (child of the reload bar).</summary>
        public MeshRenderer PerfectZoneMarker => perfectZone;
        /// <summary>True while the gold window marker is drawn (visible bar while reloading).</summary>
        public bool IsPerfectZoneVisible => IsReloadBarVisible && perfectZone != null && perfectZone.enabled;
        /// <summary>Gold flashes shown (one per PerfectReloadTriggered while alive).</summary>
        public int PerfectFlashCount { get; private set; }
        /// <summary>True during the 0.28 s gold Perfect Reload flash.</summary>
        public bool IsPerfectFlashing => perfectFlash && reloadFlashRemaining > 0f;
        private bool IsDead => health != null && health.IsDead;

        private void Awake()
        {
            if (energy == null) energy = GetComponent<PlayerEnergyAmmo>();
            if (soulLink == null) soulLink = GetComponent<PlayerSoulLink>();
            if (shooter == null) shooter = GetComponent<PlayerShooter>();
            if (health == null) health = GetComponent<Health>();
            BuildHalo();
            BuildReloadBar();
        }

        private void OnEnable()
        {
            if (energy != null)
            {
                energy.DryFired += HandleDryFire;
                energy.ReloadFinished += HandleReloadFinished;
                energy.PerfectReloadTriggered += HandlePerfectReload;
                reloadSubscribed = true;
            }
        }

        private void OnDisable()
        {
            if (energy != null)
            {
                energy.DryFired -= HandleDryFire;
                if (reloadSubscribed)
                {
                    energy.ReloadFinished -= HandleReloadFinished;
                    energy.PerfectReloadTriggered -= HandlePerfectReload;
                }
                reloadSubscribed = false;
            }
            haloAlpha = 0f;
            if (halo != null) halo.enabled = false;
            HideReloadBar();
        }

        private void OnDestroy()
        {
            if (haloMaterial != null) Destroy(haloMaterial);
            if (reloadBackMaterial != null) Destroy(reloadBackMaterial);
            if (reloadFillMaterial != null) Destroy(reloadFillMaterial);
            if (perfectZoneMaterial != null) Destroy(perfectZoneMaterial);
            if (perfectZoneMesh != null) Destroy(perfectZoneMesh);
        }

        private void LateUpdate()
        {
            UpdateReloadBar();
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

        // ---------- World reload bar ----------

        private void HandleReloadFinished()
        {
            if (IsDead || !isActiveAndEnabled) return;
            reloadFlashRemaining = reloadFlashLength = reloadFlashDuration;
            perfectFlash = false;
            ReloadFlashCount++;
        }

        // Raised right after ReloadFinished: upgrades that cyan pop to a longer gold flash, plus a ring/spark burst.
        private void HandlePerfectReload()
        {
            if (IsDead || !isActiveAndEnabled) return;
            reloadFlashRemaining = reloadFlashLength = perfectFlashDuration;
            perfectFlash = true;
            PerfectFlashCount++;
            Vector3 p = transform.position + Vector3.up * reloadBarHeight;
            PlayerVfx.Ring("VFX_PerfectReloadRing", cueMaterial, perfectFlashColor, p, perfectRingRadius, 0.06f, perfectFlashDuration + 0.1f);
            PlayerVfx.Sparks(cueMaterial, perfectFlashColor, p, Vector3.forward, 10, 0.32f, 0.24f, "VFX_PerfectReloadSparks", 0.035f, 2f);
        }

        private void HideReloadBar()
        {
            reloadFlashRemaining = 0f;
            perfectFlash = false;
            reloadBarAppear = 0f;
            if (reloadBar != null && reloadBar.activeSelf) reloadBar.SetActive(false);
        }

        private void UpdateReloadBar()
        {
            if (reloadBar == null) return;
            bool reloading = energy != null && energy.IsReloading;
            if (IsDead || energy == null) { HideReloadBar(); return; }
            if (reloading) { reloadFlashRemaining = 0f; perfectFlash = false; }
            else if (reloadFlashRemaining > 0f) reloadFlashRemaining = Mathf.Max(0f, reloadFlashRemaining - Time.deltaTime);
            bool flashing = !reloading && reloadFlashRemaining > 0f;
            if (!reloading && !flashing) { HideReloadBar(); return; }

            if (!reloadBar.activeSelf) reloadBar.SetActive(true);
            reloadBarAppear = Mathf.MoveTowards(reloadBarAppear, 1f, reloadBarAppearSpeed * Time.deltaTime);
            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Max(0.05f, reloadBarAppear));

            // Billboard: face the (orthographic) camera so the bar always reads flat on screen.
            Camera cam = Camera.main;
            Transform bar = reloadBar.transform;
            bar.position = transform.position + Vector3.up * reloadBarHeight;
            if (cam != null) bar.rotation = cam.transform.rotation;
            bar.localScale = new Vector3(Mathf.Lerp(0.85f, 1f, appear), 1f, 1f);

            float half = reloadBarWidth * 0.5f;
            float inset = reloadBarThickness * 0.22f;
            Color back = reloadBarBacking;
            back.a *= appear;
            SetLineColor(reloadBack, reloadBackMaterial, back);
            reloadBack.startWidth = reloadBack.endWidth = reloadBarThickness;

            float p = flashing ? 1f : Mathf.Clamp01(energy.ReloadProgress01);
            reloadFill.enabled = p > 0.001f;
            float left = -half + inset;
            float right = left + (reloadBarWidth - inset * 2f) * p;
            // Slightly in front of the backing (towards the camera = local -Z).
            reloadFill.SetPosition(0, new Vector3(left, 0f, -0.01f));
            reloadFill.SetPosition(1, new Vector3(right, 0f, -0.01f));

            // Perfect Reload window: a thin gold strip along the top edge, bright while the attempt is unused.
            perfectZone.enabled = reloading;
            if (reloading)
            {
                float inner = reloadBarWidth - inset * 2f;
                float zw = reloadBarThickness * 0.22f;
                float zy = reloadBarThickness * 0.5f - zw * 0.5f;
                float z0 = left + inner * PlayerEnergyAmmo.PerfectWindowMin;
                float z1 = left + inner * PlayerEnergyAmmo.PerfectWindowMax;
                Transform zt = perfectZone.transform;
                zt.localPosition = new Vector3((z0 + z1) * 0.5f, zy, -0.02f);
                zt.localScale = new Vector3(z1 - z0, zw, 1f);
                Color z = perfectZoneColor;
                if (energy.IsPerfectAttemptUsed) z *= perfectZoneSpentDim;
                else if (energy.IsInPerfectReloadWindow) z *= 1.6f;
                z.a = perfectZoneColor.a * appear;
                if (perfectZoneMaterial.HasProperty("_BaseColor")) perfectZoneMaterial.SetColor("_BaseColor", z);
                if (perfectZoneMaterial.HasProperty("_Color")) perfectZoneMaterial.SetColor("_Color", z);
            }

            Color fill;
            float fillWidth = reloadBarThickness * 0.5f;
            if (flashing)
            {
                float k = reloadFlashRemaining / Mathf.Max(0.0001f, reloadFlashLength); // 1 -> 0
                fill = perfectFlash ? Color.Lerp(perfectZoneColor, perfectFlashColor, k) : Color.Lerp(reloadFillEnd, reloadFlashColor, k);
                fillWidth = reloadBarThickness * Mathf.Lerp(0.5f, perfectFlash ? 1.15f : 0.95f, k);
            }
            else fill = Color.Lerp(reloadFillStart, reloadFillEnd, p);
            fill.a = appear;
            SetLineColor(reloadFill, reloadFillMaterial, fill);
            reloadFill.startColor = flashing ? fill : reloadFillStart * new Color(1f, 1f, 1f, appear);
            reloadFill.startWidth = reloadFill.endWidth = fillWidth;
        }

        private static void SetLineColor(LineRenderer line, Material mat, Color c)
        {
            if (mat != null)
            {
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            }
            line.startColor = line.endColor = c;
        }

        private LineRenderer MakeBarLine(string name, Transform parent, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.alignment = LineAlignment.TransformZ; // the parent is billboarded
            line.numCapVertices = 0;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = mat;
            return line;
        }

        private void BuildReloadBar()
        {
            reloadBar = new GameObject("VFX_WorldReloadBar");
            reloadBar.transform.SetParent(transform, false);
            reloadBar.transform.localPosition = new Vector3(0f, reloadBarHeight, 0f);

            reloadBackMaterial = PlayerVfx.MakeMaterial(cueMaterial, reloadBarBacking);
            reloadBackMaterial.name = "VFX_WorldReloadBarBack (runtime)";
            reloadFillMaterial = PlayerVfx.MakeMaterial(cueMaterial, reloadFillStart);
            reloadFillMaterial.name = "VFX_WorldReloadBarFill (runtime)";

            float half = reloadBarWidth * 0.5f;
            reloadBack = MakeBarLine("Backing", reloadBar.transform, reloadBackMaterial);
            reloadBack.SetPosition(0, new Vector3(-half, 0f, 0f));
            reloadBack.SetPosition(1, new Vector3(half, 0f, 0f));
            reloadBack.startWidth = reloadBack.endWidth = reloadBarThickness;
            reloadFill = MakeBarLine("Fill", reloadBar.transform, reloadFillMaterial);
            reloadFill.sortingOrder = 1;
            reloadFill.startWidth = reloadFill.endWidth = reloadBarThickness * 0.5f;

            perfectZoneMaterial = PlayerVfx.MakeMaterial(cueMaterial, perfectZoneColor);
            perfectZoneMaterial.name = "VFX_WorldReloadBarPerfectZone (runtime)";
            if (perfectZoneMaterial.HasProperty("_Cull")) perfectZoneMaterial.SetFloat("_Cull", 0f); // visible from both sides
            perfectZoneMesh = new Mesh { name = "VFX_PerfectZoneQuad (runtime)" };
            perfectZoneMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            perfectZoneMesh.triangles = new[] { 0, 1, 2, 1, 0, 3 };
            perfectZoneMesh.RecalculateNormals();
            perfectZoneMesh.RecalculateBounds();
            var zoneGo = new GameObject("PerfectZone");
            zoneGo.transform.SetParent(reloadBar.transform, false);
            zoneGo.AddComponent<MeshFilter>().sharedMesh = perfectZoneMesh;
            perfectZone = zoneGo.AddComponent<MeshRenderer>();
            perfectZone.sharedMaterial = perfectZoneMaterial;
            perfectZone.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            perfectZone.receiveShadows = false;
            perfectZone.sortingOrder = 2;
            perfectZone.enabled = false;
            reloadBar.SetActive(false);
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
