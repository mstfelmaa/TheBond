using UnityEngine;

namespace TheBond.Player
{
    /// <summary>
    /// Short-lived procedural line VFX for player combat (rail beam, ricochet sparks, kinetic rings). Each effect
    /// clones a base (HDR unlit) material with its own colour and fades by shrinking width; it destroys itself.
    /// </summary>
    public static class PlayerVfx
    {
        private static Shader fallbackShader;

        public static Material MakeMaterial(Material baseMaterial, Color hdrColor)
        {
            Material m;
            if (baseMaterial != null) m = new Material(baseMaterial);
            else
            {
                if (fallbackShader == null) fallbackShader = Shader.Find("Universal Render Pipeline/Unlit");
                m = new Material(fallbackShader != null ? fallbackShader : Shader.Find("Sprites/Default"));
            }
            m.name = "VFX_PlayerLine (runtime)";
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", hdrColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", hdrColor);
            return m;
        }

        /// <summary>A world-space polyline that fades out over life seconds.</summary>
        public static PlayerFadeLine Line(string name, Material baseMaterial, Color hdrColor, Vector3[] points, float width, float life)
        {
            var go = new GameObject(name);
            var fx = go.AddComponent<PlayerFadeLine>();
            fx.Init(MakeMaterial(baseMaterial, hdrColor), points, true, width, life, 1f, 1f);
            return fx;
        }

        /// <summary>A flat ring on XZ that expands from 30% to full radius while fading.</summary>
        public static PlayerFadeLine Ring(string name, Material baseMaterial, Color hdrColor, Vector3 center, float radius, float width, float life)
        {
            const int segments = 40;
            var pts = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                pts[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            var go = new GameObject(name);
            go.transform.position = center + Vector3.up * 0.08f;
            var fx = go.AddComponent<PlayerFadeLine>();
            fx.Init(MakeMaterial(baseMaterial, hdrColor), pts, false, width, life, radius * 0.3f, radius);
            return fx;
        }

        /// <summary>A flat arc on XZ around center, facing forward, spanning arcDegrees at the given radius (blade slash).</summary>
        public static PlayerFadeLine Arc(string name, Material baseMaterial, Color hdrColor, Vector3 center, Vector3 forward,
            float radius, float arcDegrees, float width, float life)
        {
            const int segments = 18;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            var pts = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(-arcDegrees * 0.5f, arcDegrees * 0.5f, i / (float)segments);
                pts[i] = center + Quaternion.AngleAxis(a, Vector3.up) * forward * radius;
            }
            return Line(name, baseMaterial, hdrColor, pts, width, life);
        }

        /// <summary>
        /// A crisp flat shock cone on XZ: apex at <paramref name="apex"/>, opening along forward over degrees, drawn as a
        /// closed wedge (edge, arc, edge) that expands from 15% to full radius while it fades (Concussion Blast).
        /// </summary>
        public static PlayerFadeLine ShockCone(string name, Material baseMaterial, Color hdrColor, Vector3 apex, Vector3 forward,
            float radius, float degrees, float width, float life)
        {
            const int segments = 20;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            var pts = new Vector3[segments + 3];
            pts[0] = Vector3.zero;
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(-degrees * 0.5f, degrees * 0.5f, i / (float)segments);
                pts[i + 1] = Quaternion.AngleAxis(a, Vector3.up) * Vector3.forward;
            }
            pts[segments + 2] = Vector3.zero;
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(apex, Quaternion.LookRotation(forward.normalized, Vector3.up));
            var fx = go.AddComponent<PlayerFadeLine>();
            fx.Init(MakeMaterial(baseMaterial, hdrColor), pts, false, width, life, radius * 0.15f, radius);
            return fx;
        }

        /// <summary>
        /// A glowing arc trail of sweepDegrees at radius around center (XZ) that spins at spinDegreesPerSecond while it
        /// fades (Whirlwind). Negative spin turns the other way.
        /// </summary>
        public static PlayerFadeLine SpinTrail(string name, Material baseMaterial, Color hdrColor, Vector3 center, Vector3 forward,
            float radius, float sweepDegrees, float width, float life, float spinDegreesPerSecond)
        {
            const int segments = 40;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            var pts = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(0f, sweepDegrees, i / (float)segments);
                pts[i] = Quaternion.AngleAxis(a, Vector3.up) * Vector3.forward;
            }
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(forward.normalized, Vector3.up));
            var fx = go.AddComponent<PlayerFadeLine>();
            fx.Init(MakeMaterial(baseMaterial, hdrColor), pts, false, width, life, radius * 0.85f, radius);
            fx.SetSpin(spinDegreesPerSecond);
            return fx;
        }

        /// <summary>Spark streaks bursting from a point, biased along the surface normal.</summary>
        public static GameObject Sparks(Material baseMaterial, Color hdrColor, Vector3 point, Vector3 normal, int count, float length, float life,
            string name = "VFX_PlayerSparks", float width = 0.03f, float spread = 0.9f)
        {
            normal.y = 0f;
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
            normal.Normalize();
            Material mat = MakeMaterial(baseMaterial, hdrColor);
            var root = new GameObject(name);
            root.transform.position = point;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (normal + Random.insideUnitSphere * spread);
                dir.y = Mathf.Abs(dir.y) * 0.5f;
                dir.Normalize();
                float len = length * Random.Range(0.5f, 1f);
                var child = new GameObject("Spark");
                child.transform.SetParent(root.transform, false);
                var fx = child.AddComponent<PlayerFadeLine>();
                fx.Init(mat, new[] { point, point + dir * len }, true, width, life * Random.Range(0.6f, 1f), 1f, 1f, shareMaterial: true);
            }
            var owner = root.AddComponent<PlayerFadeLine>();
            owner.InitOwner(mat, life);
            return root;
        }
    }
}
