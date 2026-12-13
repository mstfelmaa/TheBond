using System;
using System.Collections.Generic;
using TheBond.Enemies;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheBond.Combat
{
    /// <summary>
    /// Katana deflect: whenever the operative swings the Melee Blade, enemy projectiles in the swing are sent back
    /// (<see cref="EnemyProjectile.TryDeflect"/>). LMB slash (<see cref="PlayerShooter.Slashed"/>): a 140 degree front
    /// cone out to 3.6 m along the slash, plus anything within 1.2 m of the body. RMB Whirlwind
    /// (<see cref="PlayerAltFire.Whirled"/>): everything within 4.2 m. Each swing that deflects at least one shot
    /// grants +0.10 Bond Sync charge, flashes a gold spark ring, plays a katana-parry clang and raises
    /// <see cref="Deflected"/>.
    /// Self-bootstrapping: a hidden runner is created after the first scene loads and subscribes to every
    /// PlayerShooter / PlayerAltFire it finds (rescanned on scene load and periodically), so no prefab or scene
    /// edits are needed.
    /// </summary>
    public sealed class KatanaDeflectListener : MonoBehaviour
    {
        public const float SlashRange = 3.6f;
        public const float SlashConeDegrees = 140f;
        public const float BodyRadius = 1.2f;
        public const float WhirlRange = 4.2f;
        public const float BondChargePerSwing = 0.10f;

        static readonly Color Gold = new Color(1f, 0.84f, 0.3f, 1f);
        static readonly Color GoldCore = new Color(1f, 0.97f, 0.8f, 1f);

        /// <summary>Raised once per swing that deflected projectiles: average deflect position and count.</summary>
        public static event Action<Vector3, int> Deflected;
        /// <summary>Total projectiles deflected since the last domain reload (tests, debugging).</summary>
        public static int DeflectCount { get; private set; }

        static KatanaDeflectListener s_instance;
        static Material s_ringMaterial;

        readonly List<Binding> _bindings = new List<Binding>();
        float _nextScan;
        bool _rescan = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Deflected = null;
            DeflectCount = 0;
            s_instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap() => EnsureRunner();

        static KatanaDeflectListener EnsureRunner()
        {
            if (s_instance != null) return s_instance;
            var go = new GameObject("KatanaDeflectListener") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<KatanaDeflectListener>();
            return s_instance;
        }

        /// <summary>Subscribes to any new operative right away (tests; otherwise found within half a second).</summary>
        public static void RefreshNow() => EnsureRunner().Scan();

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            for (int i = 0; i < _bindings.Count; i++) _bindings[i].Unbind();
            _bindings.Clear();
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => _rescan = true;

        void Update()
        {
            // Drop operatives that were destroyed.
            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                if (_bindings[i].Shooter != null) continue;
                _bindings[i].Unbind();
                _bindings.RemoveAt(i);
                _rescan = true;
            }
            if (_rescan || Time.unscaledTime >= _nextScan) Scan();
        }

        void Scan()
        {
            _rescan = false;
            _nextScan = Time.unscaledTime + (_bindings.Count == 0 ? 0.5f : 2f);
            PlayerShooter[] shooters = FindObjectsByType<PlayerShooter>(FindObjectsSortMode.None);
            for (int i = 0; i < shooters.Length; i++)
            {
                if (IsBound(shooters[i])) continue;
                var b = new Binding(shooters[i]);
                b.Bind();
                _bindings.Add(b);
            }
        }

        bool IsBound(PlayerShooter shooter)
        {
            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].Shooter == shooter) return true;
            return false;
        }

        /// <summary>
        /// Deflects every live, not yet deflected enemy projectile within <paramref name="range"/> (horizontal) of
        /// <paramref name="origin"/> and inside the <paramref name="coneDegrees"/> cone around
        /// <paramref name="forward"/> (360 = all around), plus any within <paramref name="bodyRadius"/>.
        /// Rewards and feedback fire once if anything was deflected. Returns the number deflected.
        /// </summary>
        public static int DeflectAround(Vector3 origin, Vector3 forward, float range, float coneDegrees, float bodyRadius,
            Health deflector, PlayerBondSync bond)
        {
            forward.y = 0f;
            bool hasForward = forward.sqrMagnitude > 0.0001f;
            if (hasForward) forward.Normalize();
            float cosHalf = Mathf.Cos(Mathf.Clamp(coneDegrees, 0f, 360f) * 0.5f * Mathf.Deg2Rad);
            float rangeSq = range * range;
            float bodySq = bodyRadius * bodyRadius;

            int count = 0;
            Vector3 sum = Vector3.zero;
            foreach (EnemyProjectile p in EnemyProjectile.Active) // HashSet struct enumerator: no allocation
            {
                if (p == null || p.IsDeflected) continue;
                Vector3 pos = p.transform.position;
                Vector3 to = pos - origin;
                to.y = 0f;
                float distSq = to.sqrMagnitude;
                if (distSq > rangeSq && distSq > bodySq) continue;
                bool inside = distSq <= bodySq || coneDegrees >= 360f || !hasForward;
                if (!inside)
                {
                    float dist = Mathf.Sqrt(distSq);
                    inside = dist < 0.0001f || Vector3.Dot(to / dist, forward) >= cosHalf;
                }
                if (!inside) continue;
                Vector3 fallback = hasForward ? forward : (distSq > 0.0001f ? to : Vector3.forward);
                if (!p.TryDeflect(fallback, deflector)) continue;
                count++;
                sum += pos;
            }

            if (count == 0) return 0;
            DeflectCount += count;
            Vector3 at = sum / count;
            if (bond != null) bond.AddCharge(BondChargePerSwing);
            SpawnFlash(at);
            CombatAudio.PlayDetached(CombatSfx.KatanaDeflect, at, 0.75f);
            Deflected?.Invoke(at, count);
            return count;
        }

        static void SpawnFlash(Vector3 at)
        {
            Material mat = RingMaterial();
            Vector3 ground = new Vector3(at.x, at.y - 1f, at.z);
            ExpandingRing.Spawn(ground, 1.6f, 0.22f, GoldCore, 0.18f, mat);
            ExpandingRing.Spawn(ground, 2.4f, 0.3f, Gold, 0.12f, mat);
        }

        static Material RingMaterial()
        {
            if (s_ringMaterial != null) return s_ringMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null) s_ringMaterial = new Material(shader) { name = "M_KatanaDeflectRing_Runtime" };
            return s_ringMaterial;
        }

        /// <summary>One operative's Melee Blade events.</summary>
        sealed class Binding
        {
            public readonly PlayerShooter Shooter;
            readonly PlayerAltFire _alt;
            readonly Health _health;
            readonly PlayerBondSync _bond;
            readonly Action<MeleeSlash> _onSlash;
            readonly Action<WhirlwindSlash> _onWhirl;

            public Binding(PlayerShooter shooter)
            {
                Shooter = shooter;
                _alt = shooter.GetComponent<PlayerAltFire>();
                _health = shooter.GetComponent<Health>();
                _bond = shooter.GetComponent<PlayerBondSync>();
                _onSlash = OnSlash;
                _onWhirl = OnWhirl;
            }

            public void Bind()
            {
                Shooter.Slashed += _onSlash;
                if (_alt != null) _alt.Whirled += _onWhirl;
            }

            public void Unbind()
            {
                if (Shooter != null) Shooter.Slashed -= _onSlash;
                if (_alt != null) _alt.Whirled -= _onWhirl;
            }

            Vector3 Body => Shooter != null ? Shooter.transform.position : Vector3.zero;

            void OnSlash(MeleeSlash slash)
            {
                if (Shooter == null) return;
                DeflectAround(Body, slash.Direction, SlashRange, SlashConeDegrees, BodyRadius, _health, _bond);
            }

            void OnWhirl(WhirlwindSlash whirl)
            {
                if (Shooter == null) return;
                DeflectAround(Body, Vector3.forward, WhirlRange, 360f, BodyRadius, _health, _bond);
            }
        }
    }
}
