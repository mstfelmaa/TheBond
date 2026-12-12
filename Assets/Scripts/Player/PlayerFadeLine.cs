using UnityEngine;

namespace TheBond.Player
{
    /// <summary>Fades a LineRenderer's width to zero, optionally scaling it up, then destroys the object.</summary>
    public class PlayerFadeLine : MonoBehaviour
    {
        private LineRenderer line;
        private Material ownedMaterial;
        private float life = 0.2f;
        private float age;
        private float baseWidth;
        private float startScale = 1f;
        private float endScale = 1f;
        private float spinDegreesPerSecond;

        public float Life => life;
        public LineRenderer Line => line;

        internal void Init(Material mat, Vector3[] points, bool worldSpace, float width, float lifeSeconds,
            float scaleFrom, float scaleTo, bool shareMaterial = false)
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = worldSpace;
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.widthMultiplier = width;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = mat;
            if (!shareMaterial) ownedMaterial = mat;
            baseWidth = width;
            life = Mathf.Max(0.01f, lifeSeconds);
            startScale = scaleFrom; endScale = scaleTo;
            if (!worldSpace) transform.localScale = Vector3.one * startScale;
        }

        /// <summary>Spins the (local-space) line about world up while it fades, e.g. a whirlwind trail.</summary>
        internal void SetSpin(float degreesPerSecond) => spinDegreesPerSecond = degreesPerSecond;

        internal void InitOwner(Material mat, float lifeSeconds)
        {
            ownedMaterial = mat;
            life = Mathf.Max(0.01f, lifeSeconds);
        }

        private void Update()
        {
            age += Time.deltaTime;
            float u = Mathf.Clamp01(age / life);
            if (line != null)
            {
                line.widthMultiplier = baseWidth * (1f - u) * (1f - u);
                if (!line.useWorldSpace) transform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, 1f - (1f - u) * (1f - u));
                if (spinDegreesPerSecond != 0f) transform.Rotate(0f, spinDegreesPerSecond * Time.deltaTime, 0f, Space.World);
            }
            if (age >= life) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (ownedMaterial != null) Destroy(ownedMaterial);
        }
    }
}
