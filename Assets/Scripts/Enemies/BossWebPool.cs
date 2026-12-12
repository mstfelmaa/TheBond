using TheBond.Player;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Sticky web hazard left by ARACHNE-02. While the player stands inside it a short "WEBBED" move-speed
    /// debuff is refreshed through PlayerStats (CORE's public status API), so it wears off soon after leaving.
    /// Fades out at the end of its lifetime. No collider: it never blocks shots or movement.
    /// </summary>
    public class BossWebPool : MonoBehaviour
    {
        public const string StatusId = "boss_web_slow";

        float _radius, _lifetime, _slow, _start, _nextTick;
        Renderer _disc;
        Color _color;
        static PlayerMotor s_player;

        public float Radius => _radius;
        public float Slow => _slow;
        public bool PlayerInside { get; private set; }
        public int SlowTicks { get; private set; }

        public static BossWebPool Spawn(Vector3 at, float radius, float lifetime, float slow, Material material, Color color)
        {
            var go = new GameObject("FX_WebPool");
            go.transform.position = new Vector3(at.x, at.y + 0.03f, at.z);
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Web";
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(go.transform, false);
            disc.transform.localScale = new Vector3(radius * 2f, 0.01f, radius * 2f);
            var r = disc.GetComponent<MeshRenderer>();
            if (material != null) r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var pool = go.AddComponent<BossWebPool>();
            pool._radius = radius;
            pool._lifetime = lifetime;
            pool._slow = slow;
            pool._start = Time.time;
            pool._disc = r;
            pool._color = color;
            return pool;
        }

        void Update()
        {
            float age = Time.time - _start;
            if (age >= _lifetime) { Destroy(gameObject); return; }
            float fade = Mathf.Clamp01((_lifetime - age) / 0.6f) * Mathf.Clamp01(age / 0.15f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(age / 0.15f));
            if (_disc != null)
            {
                var block = new MaterialPropertyBlock();
                _disc.GetPropertyBlock(block);
                Color c = _color; c.a *= fade;
                block.SetColor("_BaseColor", c);
                _disc.SetPropertyBlock(block);
            }

            if (s_player == null) s_player = FindAnyObjectByType<PlayerMotor>();
            if (s_player == null) { PlayerInside = false; return; }
            Vector3 d = s_player.transform.position - transform.position; d.y = 0f;
            PlayerInside = d.magnitude <= _radius && !IsDead(s_player);
            if (!PlayerInside || Time.time < _nextTick) return;
            _nextTick = Time.time + 0.2f; // refresh a short debuff instead of spamming status changes every frame
            var stats = s_player.GetComponent<PlayerStats>();
            if (stats == null) return;
            stats.AddStatus(new StatusEffect(StatusId, "WEBBED", true, new Color(0.8f, 0.95f, 1f), moveSpeed: _slow, duration: 0.4f));
            SlowTicks++;
        }

        static bool IsDead(PlayerMotor m)
        {
            var h = m.GetComponent<Health>();
            return h != null && h.IsDead;
        }
    }
}
