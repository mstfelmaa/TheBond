using System.Collections;
using System.Collections.Generic;
using TheBond.Enemies;
using TheBond.Partner;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Combat
{
    /// <summary>
    /// Explosive energy canister. It has a small Physical Health, so one player shot detonates it.
    /// The blast deals <see cref="EnemyDamage"/> to every enemy in range in the enemy's own domain
    /// (Physical and Digital), slows and pushes the survivors, gives the player a small capped
    /// splash only when very close, never touches the partner, and chain-detonates nearby canisters
    /// after a short stagger. <see cref="Detonated"/> lets camera shake etc. hook in.
    ///
    /// Two colliders: the root body collider matches the 1.3 m canister (it blocks like the mesh and
    /// carries the NavMeshObstacle), and a generous child <c>HitVolume</c> (about 0.78 m radius, 0 to
    /// 2.2 m) catches shots. Player bolts fly level at the animated hand height (1.3 to 1.6 m) and the
    /// mouse aim lands on a 1 m plane, so a canister-sized collider was missed from range. Projectiles
    /// ignore triggers, so the hit volume is a solid collider on the built-in Ignore Raycast layer:
    /// enemy, partner and enemy-projectile casts (DefaultRaycastLayers) skip it, NavMesh never sees it,
    /// and collisions with CharacterControllers (the player) are ignored, so it blocks nothing.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class ExplosiveNode : MonoBehaviour
    {
        /// <summary>Raised on every detonation: world position and blast radius.</summary>
        public static event System.Action<Vector3, float> Detonated;

        [SerializeField, Min(0f)] float radius = 5f;
        [SerializeField, Min(0f)] float enemyDamage = 90f;
        [Header("Player splash")]
        [Tooltip("Optional: the player's Health. Empty = any Physical Health that is not an enemy, partner or canister.")]
        [SerializeField] Health player;
        [SerializeField, Min(0f)] float playerSplashRadius = 2.5f;
        [SerializeField, Min(0f)] float playerSplashDamage = 15f;
        [Header("Survivors")]
        [SerializeField, Range(0f, 1f)] float slowMultiplier = 0.5f;
        [SerializeField, Min(0f)] float slowDuration = 1.2f;
        [SerializeField, Min(0f)] float pushDistance = 0.8f;
        [Header("Chain")]
        [SerializeField, Min(0f)] float chainDelay = 0.15f;
        [Header("Feedback")]
        [SerializeField] Material ringMaterial;
        [SerializeField] Color ringColor = new Color(1f, 0.85f, 0.55f, 1f);
        [SerializeField] ParticleSystem sparkBurst;
        [SerializeField] GameObject visualRoot;
        [SerializeField, Min(0f)] float removeDelay = 0.6f;
        [Header("Reach")]
        [Tooltip("Generous shot catcher (child on the Ignore Raycast layer). Does not block movement.")]
        [SerializeField] Collider hitVolume;
        [Header("Aim highlight")]
        [Tooltip("Body renderer that brightens while the player's aim laser rests on the canister.")]
        [SerializeField] Renderer highlightRenderer;
        [SerializeField] Light highlightLight;
        [SerializeField, Min(1f)] float highlightBoost = 2.2f;

        Health _health;
        bool _detonated;
        bool _chainQueued;
        readonly Collider[] _hits = new Collider[64];

        static TheBond.Player.PlayerAimLaser s_laser;
        static float s_nextLaserSearch;
        MaterialPropertyBlock _block;
        Color _baseEmission;
        float _baseLightIntensity;
        bool _highlighted;

        public bool HasDetonated => _detonated;
        public Collider HitVolume => hitVolume;
        /// <summary>True while the player's aim laser rests on this canister.</summary>
        public bool IsHighlighted => _highlighted;
        public float Radius => radius;
        public float EnemyDamage => enemyDamage;

        void Awake()
        {
            _health = GetComponent<Health>();
            if (visualRoot == null) { Transform v = transform.Find("Visual"); if (v != null) visualRoot = v.gameObject; }
            if (hitVolume == null) { Transform hv = transform.Find("HitVolume"); if (hv != null) hitVolume = hv.GetComponent<Collider>(); }
            if (highlightRenderer != null)
            {
                Material m = highlightRenderer.sharedMaterial;
                _baseEmission = m != null && m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
            }
            if (highlightLight != null) _baseLightIntensity = highlightLight.intensity;
        }

        void Start() => IgnoreMovers();

        /// <summary>Lets every CharacterController (the player) walk through the hit volume.</summary>
        public void IgnoreMovers()
        {
            if (hitVolume == null) return;
            foreach (var cc in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
                Physics.IgnoreCollision(hitVolume, cc, true);
        }

        void OnEnable() { if (_health != null) _health.Died += OnDied; }
        void OnDisable() { if (_health != null) _health.Died -= OnDied; }

        void OnDied(Health _) => Detonate();

        void Update()
        {
            // Safety net: if the Health died without our handler (e.g. it was re-enabled), still go off.
            if (!_detonated && _health != null && _health.IsDead) { Detonate(); return; }
            if (!_detonated) UpdateHighlight();
        }

        void UpdateHighlight()
        {
            if (s_laser == null && Time.unscaledTime >= s_nextLaserSearch)
            {
                s_laser = FindAnyObjectByType<TheBond.Player.PlayerAimLaser>();
                if (s_laser == null) s_nextLaserSearch = Time.unscaledTime + 0.5f; // throttle only failed searches
            }
            Collider hit = s_laser != null && s_laser.isActiveAndEnabled ? s_laser.HitCollider : null;
            SetHighlight(hit != null && hit.transform.IsChildOf(transform));
        }

        void SetHighlight(bool on)
        {
            float pulse = on ? 0.75f + 0.25f * Mathf.Sin(Time.time * 18f) : 0f;
            if (on == _highlighted && !on) return;
            _highlighted = on;
            if (highlightRenderer != null)
            {
                _block ??= new MaterialPropertyBlock();
                highlightRenderer.GetPropertyBlock(_block);
                _block.SetColor("_EmissionColor", on ? _baseEmission * (1f + (highlightBoost - 1f) * pulse) : _baseEmission);
                highlightRenderer.SetPropertyBlock(_block);
            }
            if (highlightLight != null)
                highlightLight.intensity = on ? _baseLightIntensity * (1f + (highlightBoost - 1f) * pulse) : _baseLightIntensity;
        }

        /// <summary>Queues a detonation (chain reactions use the stagger).</summary>
        public void DetonateAfter(float delay)
        {
            if (_detonated || _chainQueued) return;
            _chainQueued = true;
            if (delay <= 0f || !isActiveAndEnabled) Detonate();
            else StartCoroutine(DelayedDetonate(delay));
        }

        IEnumerator DelayedDetonate(float delay)
        {
            yield return new WaitForSeconds(delay);
            Detonate();
        }

        public void Detonate()
        {
            if (_detonated) return;
            _detonated = true;
            Vector3 center = transform.position;

            var seen = new HashSet<Health>();
            int n = Physics.OverlapSphereNonAlloc(center + Vector3.up * 0.6f, radius, _hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                if (_hits[i] == null) continue;
                Health h = _hits[i].GetComponentInParent<Health>();
                if (h == null || h == _health || !seen.Add(h) || h.IsDead) continue;

                var node = h.GetComponent<ExplosiveNode>();
                if (node != null) { node.DetonateAfter(chainDelay); continue; }
                if (h.GetComponent<PartnerAutoAttack>() != null) continue; // never the partner

                var pursuer = h.GetComponent<EnemyPursuer>();
                if (pursuer != null)
                {
                    h.TryDamage(enemyDamage, h.Domain); // enemy's own domain: hits physical AND digital
                    if (!h.IsDead) Shove(pursuer, center);
                    continue;
                }

                bool isPlayer = player != null ? h == player : h.Domain == DamageDomain.Physical;
                if (isPlayer && FlatDistance(center, h.transform.position) <= playerSplashRadius)
                    h.TryDamage(Mathf.Min(playerSplashDamage, 15f), h.Domain);
            }

            ExpandingRing.Spawn(center, radius, 0.5f, ringColor, 0.6f, ringMaterial);
            if (sparkBurst != null)
            {
                ParticleSystem b = Instantiate(sparkBurst, center + Vector3.up * 0.7f, Quaternion.identity);
                var main = b.main; main.stopAction = ParticleSystemStopAction.Destroy;
                b.Play(true);
            }
            CombatAudio.PlayDetached(CombatSfx.Explosion, center, 0.9f);
            SetHighlight(false);
            if (visualRoot != null) visualRoot.SetActive(false);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Detonated?.Invoke(center, radius);
            Destroy(gameObject, removeDelay);
        }

        void Shove(EnemyPursuer pursuer, Vector3 center)
        {
            pursuer.ApplySlow(slowMultiplier, slowDuration);
            if (pushDistance <= 0f) return;
            Vector3 dir = pursuer.transform.position - center; dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            dir.Normalize();
            float dist = pushDistance;
            if (Physics.SphereCast(pursuer.transform.position + Vector3.up * 0.9f, 0.3f, dir, out RaycastHit hit, pushDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<Health>() == null)
                dist = Mathf.Max(0f, hit.distance - 0.1f);
            if (dist > 0.01f) pursuer.Teleport(pursuer.transform.position + dir * dist);
        }

        static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
