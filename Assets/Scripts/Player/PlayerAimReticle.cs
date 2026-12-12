using TheBond.Shared;
using UnityEngine;

namespace TheBond.Player
{
    /// <summary>What the aim is hovering over, for the reticle tint.</summary>
    public enum ReticleHover { None, PhysicalEnemy, ExplosiveNode, LootCache }

    /// <summary>
    /// World-space ground aim reticle (player feet height + <see cref="GroundOffset"/>) that adapts to the equipped
    /// weapon: Handgun = tight precision diamond + ring at the aim point; Shotgun = the pellet cone (spread degrees) with
    /// an arc at the pellet range; Melee Blade = the slash arc at blade reach. Shapes read PlayerShooter's live values.
    /// It turns amber-crimson while the aim hovers a Physical enemy or a target named in <see cref="hoverComponentNames"/>
    /// (ExplosiveNode, LootCache; found by type name so Player does not depend on Combat). Line renderers only; it never
    /// affects aiming or damage. Hidden while the player is dead, and (by default) while the Handgun is equipped: the
    /// slim aim laser is the pistol's guide, so only the Shotgun cone and the Blade arc draw a ground hint. Hover
    /// detection keeps running while hidden.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAimReticle : MonoBehaviour
    {
        public const float GroundOffset = 0.05f;

        [SerializeField] private PlayerAim aim;
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private Health health;
        [Tooltip("Base (HDR unlit) material for the reticle lines.")]
        [SerializeField] private Material reticleMaterial;

        [Header("Colours")]
        [SerializeField] private Color handgunColor = new Color(0.9f, 2.6f, 3.2f, 0.9f);
        [SerializeField] private Color shotgunColor = new Color(2.6f, 1.9f, 0.9f, 0.75f);
        [SerializeField] private Color bladeColor = new Color(0.8f, 2.8f, 3.4f, 0.75f);
        [Tooltip("Tint while hovering a Physical enemy, an ExplosiveNode or a LootCache.")]
        [SerializeField] private Color hoverColor = new Color(5.5f, 1.15f, 0.35f, 1f);
        [SerializeField, Min(0f)] private float tintSpeed = 22f;

        [Header("Shapes")]
        [SerializeField, Min(0.05f)] private float precisionRadius = 0.32f;
        [SerializeField, Min(0.005f)] private float lineWidth = 0.045f;
        [Tooltip("Shotgun cone lines start this far from the player.")]
        [SerializeField, Min(0f)] private float coneStart = 0.9f;
        [Tooltip("No ground reticle with the Handgun (the aim laser is its guide).")]
        [SerializeField] private bool hideForHandgun = true;

        [Header("Hover detection")]
        [SerializeField, Min(0.05f)] private float cursorRadius = 0.45f;
        [SerializeField, Min(0.01f)] private float rayRadius = 0.2f;
        [Tooltip("Hover targets by component type name; a name containing \"Loot\" counts as a loot cache, others as explosives.")]
        [SerializeField] private string[] hoverComponentNames = { "ExplosiveNode", "LootCache" };

        private readonly Collider[] overlap = new Collider[16];
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private Transform root;
        private Transform precision;
        private LineRenderer precisionRing, precisionDiamond;
        private LineRenderer coneLeft, coneRight, coneArc, coneInnerArc;
        private LineRenderer bladeArc, bladeInnerArc, bladeEdgeLeft, bladeEdgeRight;
        private readonly System.Collections.Generic.List<LineRenderer> lines = new System.Collections.Generic.List<LineRenderer>();
        private Material material;
        private Color currentColor;
        private float builtSpread = -1f, builtRange = -1f, builtReach = -1f, builtArc = -1f;

        /// <summary>The weapon the reticle is drawn for.</summary>
        public WeaponId Mode { get; private set; } = WeaponId.Handgun;
        public ReticleHover Hover { get; private set; }
        public GameObject HoveredObject { get; private set; }
        public bool IsHighlighting => Hover != ReticleHover.None;
        public bool IsVisible => root != null && root.gameObject.activeSelf;
        /// <summary>Current (smoothed) reticle colour.</summary>
        public Color CurrentColor => currentColor;
        public Color HoverColor => hoverColor;
        public Color BaseColorFor(WeaponId w) => w == WeaponId.Shotgun ? shotgunColor : w == WeaponId.MeleeBlade ? bladeColor : handgunColor;
        public Transform Root => root;
        public Transform PrecisionRing => precisionRing != null ? precisionRing.transform : null;
        public Transform ShotgunCone => coneArc != null ? coneArc.transform.parent : null;
        public Transform BladeArc => bladeArc != null ? bladeArc.transform.parent : null;
        /// <summary>Shotgun range hint arc radius (m) and cone (degrees) as currently drawn.</summary>
        public float DrawnShotgunRange => builtRange;
        public float DrawnShotgunSpread => builtSpread;
        public float DrawnBladeReach => builtReach;
        public float DrawnBladeArc => builtArc;

        private void Awake()
        {
            if (aim == null) aim = GetComponent<PlayerAim>();
            if (shooter == null) shooter = GetComponent<PlayerShooter>();
            if (health == null) health = GetComponent<Health>();
            Build();
            currentColor = BaseColorFor(CurrentWeapon());
            ApplyColor(currentColor);
        }

        private void OnEnable() { if (root != null) root.gameObject.SetActive(true); }
        private void OnDisable() { if (root != null) root.gameObject.SetActive(false); }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
            if (material != null) Destroy(material);
        }

        private WeaponId CurrentWeapon() => shooter != null ? shooter.CurrentWeapon : RunEconomy.EquippedWeapon;

        private void LateUpdate()
        {
            if (root == null) return;
            bool dead = health != null && health.IsDead;
            if (dead)
            {
                if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }

            Mode = CurrentWeapon();
            bool show = !(hideForHandgun && Mode == WeaponId.Handgun);
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            Vector3 dir = aim != null ? aim.AimDirection : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 feet = transform.position;
            root.SetPositionAndRotation(new Vector3(feet.x, feet.y + GroundOffset, feet.z), Quaternion.LookRotation(dir, Vector3.up));

            Vector3 aimPoint = aim != null ? aim.AimPoint : feet + dir * 4f;
            Vector3 flat = aimPoint - feet; flat.y = 0f;
            float aimDistance = flat.magnitude;

            RefreshShapes();
            precision.gameObject.SetActive(Mode == WeaponId.Handgun);
            ShotgunCone.gameObject.SetActive(Mode == WeaponId.Shotgun);
            BladeArc.gameObject.SetActive(Mode == WeaponId.MeleeBlade);
            precision.localPosition = new Vector3(0f, 0f, aimDistance);
            precision.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f);

            UpdateHover(feet, dir, aimPoint, aimDistance);
            Color target = IsHighlighting ? hoverColor : BaseColorFor(Mode);
            currentColor = tintSpeed > 0f ? Color.Lerp(currentColor, target, 1f - Mathf.Exp(-tintSpeed * Time.deltaTime)) : target;
            ApplyColor(currentColor);
            float pulse = IsHighlighting ? 1.25f + 0.1f * Mathf.Sin(Time.time * 18f) : 1f;
            precision.localScale = Vector3.one * pulse;
        }

        // ---------- hover ----------

        private void UpdateHover(Vector3 feet, Vector3 dir, Vector3 aimPoint, float aimDistance)
        {
            Hover = ReticleHover.None;
            HoveredObject = null;
            Transform own = transform.root;

            // 1) The cursor itself rests on a target.
            int count = Physics.OverlapSphereNonAlloc(aimPoint, cursorRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Classify(overlap[i], own, out ReticleHover kind, out GameObject obj)) { Hover = kind; HoveredObject = obj; return; }

            // 2) The aim ray (gun height, toward the aim point) meets one first; walls block it.
            Vector3 origin = new Vector3(feet.x, aimPoint.y, feet.z);
            count = Physics.SphereCastNonAlloc(origin, rayRadius, dir, hits, aimDistance, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, 0, count, HitDistance.Instance);
            for (int i = 0; i < count; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.root == own) continue;
                if (Classify(col, own, out ReticleHover kind, out GameObject obj)) { Hover = kind; HoveredObject = obj; return; }
                // Other actors (Digital enemies, the Partner) do not block the aim; walls and cover do.
                if (col.GetComponentInParent<Health>() == null) return;
            }
        }

        private sealed class HitDistance : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitDistance Instance = new HitDistance();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private bool Classify(Collider col, Transform own, out ReticleHover kind, out GameObject obj)
        {
            kind = ReticleHover.None; obj = null;
            if (col == null || col.transform.root == own) return false;
            for (Transform t = col.transform; t != null; t = t.parent)
            {
                if (hoverComponentNames != null)
                    for (int n = 0; n < hoverComponentNames.Length; n++)
                    {
                        string name = hoverComponentNames[n];
                        if (string.IsNullOrEmpty(name) || t.GetComponent(name) == null) continue;
                        if (t.TryGetComponent(out Health h) && h.IsDead) return false;
                        kind = name.IndexOf("Loot", System.StringComparison.OrdinalIgnoreCase) >= 0 ? ReticleHover.LootCache : ReticleHover.ExplosiveNode;
                        obj = t.gameObject;
                        return true;
                    }
            }
            Health actor = col.GetComponentInParent<Health>();
            if (actor == null || actor.IsDead || actor.Domain != DamageDomain.Physical) return false;
            kind = ReticleHover.PhysicalEnemy;
            obj = actor.gameObject;
            return true;
        }

        // ---------- shapes ----------

        private void Build()
        {
            root = new GameObject("PlayerAimReticle").transform;
            material = PlayerVfx.MakeMaterial(reticleMaterial, handgunColor);
            material.name = "VFX_PlayerAimReticle (runtime)";

            precision = new GameObject("Reticle_Precision").transform;
            precision.SetParent(root, false);
            precisionRing = MakeLine(precision, "Ring", Circle(precisionRadius, 32), true);
            precisionDiamond = MakeLine(precision, "Diamond", new[]
            {
                new Vector3(0f, 0f, precisionRadius * 0.55f), new Vector3(precisionRadius * 0.55f, 0f, 0f),
                new Vector3(0f, 0f, -precisionRadius * 0.55f), new Vector3(-precisionRadius * 0.55f, 0f, 0f)
            }, true);
            float a = precisionRadius * 1.15f, b = precisionRadius * 1.6f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = Quaternion.AngleAxis(i * 90f, Vector3.up) * Vector3.forward;
                MakeLine(precision, "Tick", new[] { d * a, d * b }, false).widthMultiplier = lineWidth * 0.7f;
            }

            Transform cone = new GameObject("Reticle_ShotgunCone").transform;
            cone.SetParent(root, false);
            coneLeft = MakeLine(cone, "EdgeLeft", new Vector3[2], false);
            coneRight = MakeLine(cone, "EdgeRight", new Vector3[2], false);
            coneArc = MakeLine(cone, "RangeArc", new Vector3[2], false);
            coneInnerArc = MakeLine(cone, "InnerArc", new Vector3[2], false);

            Transform blade = new GameObject("Reticle_BladeArc").transform;
            blade.SetParent(root, false);
            bladeArc = MakeLine(blade, "ReachArc", new Vector3[2], false);
            bladeInnerArc = MakeLine(blade, "InnerArc", new Vector3[2], false);
            bladeEdgeLeft = MakeLine(blade, "EdgeLeft", new Vector3[2], false);
            bladeEdgeRight = MakeLine(blade, "EdgeRight", new Vector3[2], false);
            RefreshShapes();
        }

        private void RefreshShapes()
        {
            float spread = shooter != null ? shooter.SpreadDegrees : 40f;
            float range = shooter != null ? shooter.ShotgunRange : 8f;
            float reach = shooter != null ? shooter.BladeReach : 2.9f;
            float arc = shooter != null ? shooter.BladeArcDegrees : 110f;

            if (!Mathf.Approximately(spread, builtSpread) || !Mathf.Approximately(range, builtRange))
            {
                builtSpread = spread; builtRange = range;
                float half = spread * 0.5f;
                Vector3 l = Quaternion.AngleAxis(-half, Vector3.up) * Vector3.forward;
                Vector3 r = Quaternion.AngleAxis(half, Vector3.up) * Vector3.forward;
                SetPoints(coneLeft, new[] { l * coneStart, l * range });
                SetPoints(coneRight, new[] { r * coneStart, r * range });
                SetPoints(coneArc, ArcPoints(range, spread, 24));
                SetPoints(coneInnerArc, ArcPoints(range * 0.5f, spread * 0.8f, 14));
                coneInnerArc.widthMultiplier = lineWidth * 0.6f;
            }
            if (!Mathf.Approximately(reach, builtReach) || !Mathf.Approximately(arc, builtArc))
            {
                builtReach = reach; builtArc = arc;
                float half = arc * 0.5f;
                SetPoints(bladeArc, ArcPoints(reach, arc, 28));
                bladeArc.widthMultiplier = lineWidth * 1.3f;
                SetPoints(bladeInnerArc, ArcPoints(reach * 0.72f, arc * 0.9f, 20));
                bladeInnerArc.widthMultiplier = lineWidth * 0.6f;
                Vector3 l = Quaternion.AngleAxis(-half, Vector3.up) * Vector3.forward;
                Vector3 r = Quaternion.AngleAxis(half, Vector3.up) * Vector3.forward;
                SetPoints(bladeEdgeLeft, new[] { l * reach * 0.62f, l * reach });
                SetPoints(bladeEdgeRight, new[] { r * reach * 0.62f, r * reach });
            }
        }

        private LineRenderer MakeLine(Transform parent, string name, Vector3[] points, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = loop;
            line.alignment = LineAlignment.TransformZ;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            line.widthMultiplier = lineWidth;
            line.numCapVertices = 2;
            line.numCornerVertices = 1;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = material;
            SetPoints(line, points);
            lines.Add(line);
            return line;
        }

        // Shapes are authored on XZ; each line object is rotated 90 deg about X (so its Z faces up for TransformZ
        // alignment), so map (x, 0, z) to local (x, z, 0).
        private static void SetPoints(LineRenderer line, Vector3[] xz)
        {
            var pts = new Vector3[xz.Length];
            for (int i = 0; i < xz.Length; i++) pts[i] = new Vector3(xz[i].x, xz[i].z, 0f);
            line.positionCount = pts.Length;
            line.SetPositions(pts);
        }

        private static Vector3[] Circle(float radius, int segments)
        {
            var pts = new Vector3[segments];
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                pts[i] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }
            return pts;
        }

        private static Vector3[] ArcPoints(float radius, float degrees, int segments)
        {
            var pts = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(-degrees * 0.5f, degrees * 0.5f, i / (float)segments);
                pts[i] = Quaternion.AngleAxis(a, Vector3.up) * Vector3.forward * radius;
            }
            return pts;
        }

        private void ApplyColor(Color c)
        {
            if (material == null) return;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", c);
            if (material.HasProperty("_Color")) material.SetColor("_Color", c);
            foreach (LineRenderer line in lines)
                if (line != null) { line.startColor = c; line.endColor = c; }
        }
    }
}
