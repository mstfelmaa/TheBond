using System.Collections;
using System.Reflection;
using TheBond.Combat;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Enemies
{
    /// <summary>
    /// Boss death feedback, started by <see cref="EnemyDeathHandler"/> when an enemy with <see cref="EnemyBoss"/> dies.
    /// <list type="bullet">
    /// <item>Final boss (no other living EnemyBoss in the scene): grand energy burst (white-hot flash core, three
    /// staggered HDR rings to ~7.5 m, 16 radial shards) plus <see cref="CombatSfx.BossDeathBurst"/>, and a dramatic
    /// slow-motion: Time.timeScale 0.22 for 0.35 s of real time, then an ease back to 1 over 0.12 s.</item>
    /// <item>A boss whose partner boss is still alive (S3 twins): a medium burst and a 0.12 s mini hitstop only.</item>
    /// </list>
    /// Runs on a detached, persistent runner object, so the boss being destroyed 0.2 s later never interrupts it.
    /// Pause safety: it never writes Time.timeScale while it is 0 (ESC / buff picker), never starts slow-mo while
    /// paused, and gives Time.timeScale back to 1 on OnDisable / OnDestroy / domain start if it still owned it.
    /// The S5 replica's rebirth cancels its first death inside Health, so Died (and this) only fires on its final death.
    /// </summary>
    [DisallowMultipleComponent]
    public class BossDeathShowcase : MonoBehaviour
    {
        public const float SlowMoScale = 0.22f;
        public const float SlowMoHold = 0.35f;
        public const float SlowMoEase = 0.12f;
        public const float TwinHitstopScale = 0.45f;
        public const float TwinHitstop = 0.12f;
        public const float ChestHeight = 1.2f;

        static BossDeathShowcase s_runner;
        static bool s_owned;
        static Shader s_fallbackShader;
        static Material s_fallbackMaterial;

        static readonly Color Cyan = new Color(0.6f, 3.6f, 4.4f, 1f);
        static readonly Color Gold = new Color(4.6f, 3.1f, 0.8f, 1f);
        static readonly Color Ivory = new Color(4.2f, 3.6f, 3.2f, 1f);
        static readonly Color Crimson = new Color(4.4f, 0.5f, 0.7f, 1f);
        static readonly Color WhiteHot = new Color(6f, 6f, 6f, 1f);

        Coroutine _slowMo;

        /// <summary>Grand (final-boss) bursts spawned.</summary>
        public static int BossDeathBurstCount { get; private set; }
        /// <summary>Medium bursts for a boss that died while another boss was still alive.</summary>
        public static int TwinBurstCount { get; private set; }
        /// <summary>True while this script owns a slow-motion or hitstop window.</summary>
        public static bool IsSlowMoActive => s_owned;
        /// <summary>True while the full 0.35 s final-boss slow-motion is running.</summary>
        public static bool IsFullSlowMoActive { get; private set; }
        public static Vector3 LastBurstPosition { get; private set; }
        /// <summary>Slow-motion windows skipped because the game was paused when the boss died.</summary>
        public static int SkippedWhilePaused { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void DomainReset()
        {
            if (s_owned && Time.timeScale != 0f) Time.timeScale = 1f;
            s_owned = false;
            IsFullSlowMoActive = false;
            s_runner = null;
            BossDeathBurstCount = TwinBurstCount = SkippedWhilePaused = 0;
            LastBurstPosition = Vector3.zero;
        }

        /// <summary>Clears the counters and stops any slow-motion (restoring Time.timeScale to 1 unless paused).</summary>
        public static void ResetForTests()
        {
            if (s_runner != null) s_runner.StopSlowMo();
            BossDeathBurstCount = TwinBurstCount = SkippedWhilePaused = 0;
            LastBurstPosition = Vector3.zero;
        }

        static BossDeathShowcase Runner
        {
            get
            {
                if (s_runner != null) return s_runner;
                var go = new GameObject("BossDeathShowcase");
                DontDestroyOnLoad(go);
                s_runner = go.AddComponent<BossDeathShowcase>();
                return s_runner;
            }
        }

        /// <summary>
        /// Called when a boss dies. Plays the grand burst + slow-motion if it was the last living boss, otherwise the
        /// medium burst + mini hitstop.
        /// </summary>
        public static void HandleBossDeath(GameObject boss)
        {
            if (boss == null) return;
            Vector3 at = boss.transform.position + Vector3.up * ChestHeight;
            Material mat = FindMaterial(boss);
            bool final = !OtherBossAlive(boss);
            LastBurstPosition = at;
            if (final)
            {
                BossDeathBurstCount++;
                SpawnBurst(at, mat, 1f);
                CombatAudio.PlayDetached(CombatSfx.BossDeathBurst, at, 0.85f);
                Runner.StartSlowMo(SlowMoScale, SlowMoHold, SlowMoEase, true);
            }
            else
            {
                TwinBurstCount++;
                SpawnBurst(at, mat, 0.55f);
                CombatAudio.PlayDetached(CombatSfx.Explosion, at, 0.6f);
                Runner.StartSlowMo(TwinHitstopScale, TwinHitstop, 0.05f, false);
            }
        }

        /// <summary>True when another EnemyBoss in the loaded scenes is still alive (its Health not dead).</summary>
        public static bool OtherBossAlive(GameObject dying)
        {
            foreach (var b in FindObjectsByType<EnemyBoss>(FindObjectsSortMode.None))
            {
                if (b == null || b.gameObject == dying || !b.gameObject.activeInHierarchy) continue;
                var h = b.GetComponent<Health>();
                if (h != null && !h.IsDead) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- slow-motion

        void StartSlowMo(float scale, float hold, float ease, bool full)
        {
            if (Time.timeScale == 0f)
            {
                SkippedWhilePaused++; // paused (ESC / buff picker): never touch the time scale
                return;
            }
            if (!full && IsFullSlowMoActive) return; // never cut a running final slow-mo short
            if (_slowMo != null) StopCoroutine(_slowMo);
            _slowMo = StartCoroutine(SlowMo(scale, hold, ease, full));
        }

        IEnumerator SlowMo(float scale, float hold, float ease, bool full)
        {
            s_owned = true;
            IsFullSlowMoActive = full;
            SetScale(scale);
            float t = 0f;
            while (t < hold)
            {
                yield return null;
                t += Time.unscaledDeltaTime;
                SetScale(scale);
            }
            t = 0f;
            while (t < ease)
            {
                yield return null;
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / ease);
                SetScale(Mathf.Lerp(scale, 1f, k * k * (3f - 2f * k)));
            }
            SetScale(1f);
            s_owned = false;
            IsFullSlowMoActive = false;
            _slowMo = null;
        }

        /// <summary>Writes Time.timeScale unless the game is paused (0), which is never overwritten.</summary>
        static void SetScale(float value)
        {
            if (Time.timeScale == 0f) return;
            Time.timeScale = value;
        }

        void StopSlowMo()
        {
            if (_slowMo != null) StopCoroutine(_slowMo);
            _slowMo = null;
            Release();
        }

        static void Release()
        {
            if (s_owned && Time.timeScale != 0f) Time.timeScale = 1f;
            s_owned = false;
            IsFullSlowMoActive = false;
        }

        void OnDisable()
        {
            _slowMo = null;
            Release();
        }

        void OnDestroy()
        {
            Release();
            if (s_runner == this) s_runner = null;
        }

        // ---------------------------------------------------------------- burst VFX

        static void SpawnBurst(Vector3 at, Material mat, float size)
        {
            BurstFlash.Spawn(at, mat, WhiteHot, 2.8f * size, 0.22f);
            // Staggered rings at chest height: cyan, gold, then crimson/ivory, sweeping out to ~7.5 m.
            Vector3 ringAt = at + Vector3.down * 0.08f;
            ExpandingRing.Spawn(ringAt, 7.5f * size, 0.5f, Cyan, 0.42f * size, mat);
            Runner.StartCoroutine(Delayed(0.06f, () => ExpandingRing.Spawn(ringAt, 6.4f * size, 0.48f, Gold, 0.32f * size, mat)));
            Runner.StartCoroutine(Delayed(0.12f, () => ExpandingRing.Spawn(ringAt, 7.5f * size, 0.55f, size >= 1f ? Crimson : Ivory, 0.24f * size, mat)));
            int shards = size >= 1f ? 16 : 10;
            for (int i = 0; i < shards; i++)
            {
                float yaw = i * 360f / shards + Random.Range(-8f, 8f);
                Vector3 dir = Quaternion.Euler(Random.Range(-28f, 12f), yaw, 0f) * Vector3.forward;
                Color c = (i % 3) == 0 ? Gold : (i % 3) == 1 ? Cyan : Ivory;
                BurstShard.Spawn(at, dir, Random.Range(9f, 14f) * size, 0.55f, c, mat);
            }
        }

        static IEnumerator Delayed(float seconds, System.Action action)
        {
            float t = 0f;
            while (t < seconds) { yield return null; t += Time.unscaledDeltaTime; }
            action();
        }

        /// <summary>
        /// A material that renders vertex-coloured lines and meshes: the boss's own telegraph material if it has one,
        /// else any line/trail material on it, else a runtime URP particles-unlit material.
        /// </summary>
        static Material FindMaterial(GameObject boss)
        {
            var brain = boss.GetComponent<BossBehaviour>();
            if (brain != null)
            {
                var f = typeof(BossBehaviour).GetField("telegraphMaterial", BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null && f.GetValue(brain) is Material m && m != null) return m;
            }
            foreach (var r in boss.GetComponentsInChildren<Renderer>(true))
                if ((r is LineRenderer || r is TrailRenderer) && r.sharedMaterial != null) return r.sharedMaterial;
            if (s_fallbackMaterial == null)
            {
                if (s_fallbackShader == null) s_fallbackShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (s_fallbackShader == null) s_fallbackShader = Shader.Find("Sprites/Default");
                if (s_fallbackShader != null) s_fallbackMaterial = new Material(s_fallbackShader) { name = "M_BossDeathBurst_Runtime" };
            }
            return s_fallbackMaterial;
        }

        // ---------------------------------------------------------------- burst pieces (unscaled time)

        /// <summary>White-hot core sphere that expands and fades quickly.</summary>
        sealed class BurstFlash : MonoBehaviour
        {
            static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
            static readonly int ColorId = Shader.PropertyToID("_Color");
            Renderer _r;
            MaterialPropertyBlock _mpb;
            Color _color;
            float _size, _duration, _age;

            public static void Spawn(Vector3 at, Material mat, Color color, float size, float duration)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "FX_BossDeathFlash";
                Destroy(go.GetComponent<Collider>());
                go.transform.position = at;
                go.transform.localScale = Vector3.one * 0.3f;
                var r = go.GetComponent<MeshRenderer>();
                if (mat != null) r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var f = go.AddComponent<BurstFlash>();
                f._r = r; f._color = color; f._size = size; f._duration = duration;
                f.Apply(0f);
            }

            void Update()
            {
                _age += Time.unscaledDeltaTime;
                float t = _age / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                Apply(t);
            }

            void Apply(float t)
            {
                float eased = 1f - (1f - t) * (1f - t);
                transform.localScale = Vector3.one * Mathf.Lerp(0.3f, _size, eased);
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                Color c = _color; c.a = 1f - t * t;
                _r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(ColorId, c);
                _r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>A bright streak flying outward with ease-out drag, fading as it slows.</summary>
        sealed class BurstShard : MonoBehaviour
        {
            LineRenderer _line;
            Vector3 _dir;
            float _speed, _duration, _age;
            Color _color;

            public static void Spawn(Vector3 at, Vector3 dir, float speed, float duration, Color color, Material mat)
            {
                var go = new GameObject("FX_BossDeathShard");
                go.transform.position = at;
                var l = go.AddComponent<LineRenderer>();
                l.sharedMaterial = mat;
                l.useWorldSpace = true;
                l.positionCount = 2;
                l.numCapVertices = 2;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.receiveShadows = false;
                var s = go.AddComponent<BurstShard>();
                s._line = l; s._dir = dir.normalized; s._speed = speed; s._duration = duration; s._color = color;
                s.Apply(0f);
            }

            void Update()
            {
                float dt = Time.unscaledDeltaTime;
                _age += dt;
                float t = _age / _duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                float v = _speed * (1f - t) * (1f - t); // ease-out drag
                transform.position += _dir * v * dt;
                Apply(t);
            }

            void Apply(float t)
            {
                float v = _speed * (1f - t) * (1f - t);
                Vector3 head = transform.position;
                _line.SetPosition(0, head);
                _line.SetPosition(1, head - _dir * Mathf.Max(0.08f, v * 0.06f));
                _line.widthMultiplier = Mathf.Lerp(0.16f, 0.03f, t);
                Color c = _color; c.a = 1f - t;
                Color tail = c; tail.a = 0f;
                _line.startColor = c;
                _line.endColor = tail;
            }
        }
    }
}
