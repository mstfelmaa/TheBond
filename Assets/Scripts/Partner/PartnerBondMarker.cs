using System;
using System.Collections.Generic;
using TheBond.Combat;
using TheBond.Enemies;
using TheBond.Shared;
using UnityEngine;

namespace TheBond.Partner
{
    /// <summary>
    /// Bond Mark: every <see cref="Interval"/> seconds the partner tags a nearby living Physical enemy with a
    /// glowing cyan ring for <see cref="MarkDuration"/> seconds. The Operative's hit code (CORE) asks
    /// <see cref="IsMarked"/> and calls <see cref="ConsumeMark"/> to trigger a Bond Combo.
    /// <see cref="PartnerHitTarget"/> is raised whenever the partner lands a hit or places a mark, so other
    /// systems can react without referencing partner types. Paused while the partner is offline.
    /// </summary>
    [DisallowMultipleComponent]
    public class PartnerBondMarker : MonoBehaviour
    {
        /// <summary>The partner hit or marked this target (Health, world position).</summary>
        public static event Action<Health, Vector3> PartnerHitTarget;

        [SerializeField, Min(0.1f)] float interval = 4f;
        [SerializeField, Min(0.1f)] float markDuration = 3.5f;
        [Tooltip("Search radius around the operative (or the partner when no operative is known).")]
        [SerializeField, Min(0f)] float searchRadius = 10f;
        [SerializeField] PartnerAutoAttack autoAttack;
        [SerializeField] PartnerFollower follower;
        [Header("Visual")]
        [SerializeField] Material ringMaterial;
        [SerializeField] Color ringColor = new Color(0.25f, 1f, 1f, 0.95f);
        [SerializeField, Min(0.1f)] float ringRadius = 0.95f;
        [SerializeField, Min(0.01f)] float ringWidth = 0.09f;

        sealed class Mark { public float Until; public LineRenderer Ring; }

        readonly Dictionary<Health, Mark> _marks = new Dictionary<Health, Mark>();
        readonly List<Health> _expired = new List<Health>();
        readonly Collider[] _buffer = new Collider[48];
        float _nextMark;
        const int Segments = 40;

        public float Interval => interval;
        public float MarkDuration => markDuration;
        public int MarksPlaced { get; private set; }
        public int MarksConsumed { get; private set; }
        public int ActiveMarks => _marks.Count;

        void Awake()
        {
            if (autoAttack == null) autoAttack = GetComponent<PartnerAutoAttack>();
            if (follower == null) follower = GetComponent<PartnerFollower>();
            _nextMark = Time.time + interval;
        }

        void OnEnable() { if (autoAttack != null) autoAttack.Attacked += OnPartnerAttacked; }

        void OnDisable()
        {
            if (autoAttack != null) autoAttack.Attacked -= OnPartnerAttacked;
            foreach (var m in _marks.Values) if (m.Ring != null) Destroy(m.Ring.gameObject);
            _marks.Clear();
        }

        void OnPartnerAttacked(Health target)
        {
            if (target != null) PartnerHitTarget?.Invoke(target, target.transform.position);
        }

        /// <summary>True while <paramref name="target"/> carries a live Bond Mark.</summary>
        public bool IsMarked(Health target) =>
            target != null && _marks.TryGetValue(target, out Mark m) && Time.time < m.Until && !target.IsDead;

        /// <summary>Removes the mark from <paramref name="target"/>. Returns true if it was marked (combo triggers).</summary>
        public bool ConsumeMark(Health target)
        {
            if (!IsMarked(target)) return false;
            Remove(target);
            MarksConsumed++;
            return true;
        }

        /// <summary>Marks the best target now (also used by tests). Returns the marked Health or null.</summary>
        public Health MarkNow()
        {
            _nextMark = Time.time + interval;
            Vector3 center = follower != null && follower.FollowTarget != null ? follower.FollowTarget.position : transform.position;
            Health best = CombatTargeting.FindNearest<Health>(center, searchRadius, _buffer, IsCandidate);
            if (best == null) return null;
            Place(best);
            return best;
        }

        bool IsCandidate(Health h) =>
            !h.IsDead && h.Domain == DamageDomain.Physical && h.GetComponent<EnemyPursuer>() != null && !IsMarked(h);

        void Update()
        {
            ExpireMarks();
            bool offline = autoAttack != null && autoAttack.IsOffline;
            if (!offline && Time.time >= _nextMark) MarkNow();
            AnimateRings();
        }

        void Place(Health target)
        {
            if (_marks.TryGetValue(target, out Mark old) && old.Ring != null) Destroy(old.Ring.gameObject);
            _marks[target] = new Mark { Until = Time.time + markDuration, Ring = MakeRing(target.transform) };
            MarksPlaced++;
            PartnerHitTarget?.Invoke(target, target.transform.position);
        }

        void Remove(Health target)
        {
            if (_marks.TryGetValue(target, out Mark m) && m.Ring != null) Destroy(m.Ring.gameObject);
            _marks.Remove(target);
        }

        void ExpireMarks()
        {
            _expired.Clear();
            foreach (var kv in _marks)
                if (kv.Key == null || kv.Key.IsDead || Time.time >= kv.Value.Until) _expired.Add(kv.Key);
            foreach (var h in _expired)
            {
                if (_marks.TryGetValue(h, out Mark m) && m.Ring != null) Destroy(m.Ring.gameObject);
                _marks.Remove(h);
            }
        }

        LineRenderer MakeRing(Transform parent)
        {
            var go = new GameObject("FX_BondMark");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = ringMaterial;
            l.loop = true;
            l.useWorldSpace = false;
            l.alignment = LineAlignment.TransformZ;
            l.positionCount = Segments;
            l.numCapVertices = 0;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            return l;
        }

        void AnimateRings()
        {
            float t = Time.time;
            foreach (var kv in _marks)
            {
                LineRenderer l = kv.Value.Ring;
                if (l == null) continue;
                float left = kv.Value.Until - t;
                float blink = left < 0.8f ? (Mathf.Sin(t * 30f) > 0f ? 1f : 0.3f) : 1f;
                float r = ringRadius * (1f + 0.08f * Mathf.Sin(t * 6f));
                for (int i = 0; i < Segments; i++)
                {
                    float a = i / (float)Segments * Mathf.PI * 2f + t * 1.5f;
                    float wobble = 1f + 0.06f * Mathf.Sin(a * 3f + t * 4f);
                    l.SetPosition(i, new Vector3(Mathf.Cos(a) * r * wobble, Mathf.Sin(a) * r * wobble, 0f));
                }
                Color c = ringColor; c.a *= blink;
                l.startColor = l.endColor = c;
                l.widthMultiplier = ringWidth;
            }
        }
    }
}
