using System;
using TheBond.Player;
using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// "Hold the Ring" Sync Breach in Zone 2. A glowing cyan floor circle surrounds a data node. The breach starts the
    /// first time the Operative steps into the ring; from then on the partner hacks the node over
    /// <see cref="BreachSeconds"/> (twice as fast while the Operative stands inside) and the reserved reinforcement
    /// pocket attacks. On completion: +5 Bond, a camera shake, and ZoneDirector drops Laser Gate 2.
    /// </summary>
    public class HackZone : MonoBehaviour
    {
        public const float BreachSeconds = 9f;
        public const int BondReward = 5;
        public const float ShakeAmplitude = 0.18f, ShakeDuration = 0.18f;

        [SerializeField] Transform player;
        [SerializeField] Transform partner;
        [SerializeField] Transform node;
        [SerializeField, Min(0.5f)] float radius = 3f;
        [SerializeField] EncounterDirector encounter;
        [Tooltip("EncounterDirector pocket woken when the breach starts (-1 = none).")]
        [SerializeField] int reinforcementPocket = -1;
        [Tooltip("Inner disc scaled from 0 to the full ring as the breach progresses.")]
        [SerializeField] Transform progressDisc;
        [SerializeField] LineRenderer partnerBeam;
        [SerializeField] Light ringLight;

        public bool IsActive { get; private set; }
        public bool IsComplete { get; private set; }
        public float Progress01 { get; private set; }
        public int Percent => Mathf.FloorToInt(Progress01 * 100f);
        public bool PlayerInside { get; private set; }
        public float Radius => radius;

        public event Action<HackZone> Started;
        public event Action<HackZone> Completed;

        public void Configure(Transform playerTransform, Transform partnerTransform, Transform dataNode, float ringRadius,
            EncounterDirector director, int pocketIndex, Transform disc, LineRenderer beam, Light light)
        {
            player = playerTransform;
            partner = partnerTransform;
            node = dataNode;
            radius = ringRadius;
            encounter = director;
            reinforcementPocket = pocketIndex;
            progressDisc = disc;
            partnerBeam = beam;
            ringLight = light;
        }

        void Start()
        {
            SetDisc(0f);
            if (partnerBeam != null) partnerBeam.enabled = false;
        }

        void Update()
        {
            if (IsComplete) return;
            PlayerInside = player != null && Flat(player.position - transform.position).magnitude <= radius;
            if (!IsActive)
            {
                if (PlayerInside) Begin();
                else return;
            }
            Advance(Time.deltaTime);
            if (partnerBeam != null && partner != null)
            {
                partnerBeam.SetPosition(0, partner.position + Vector3.up * 1.2f);
                partnerBeam.SetPosition(1, (node != null ? node.position : transform.position) + Vector3.up * 1.6f);
            }
            if (ringLight != null) ringLight.intensity = 2.5f + 2f * Mathf.Abs(Mathf.Sin(Time.time * (PlayerInside ? 8f : 4f)));
        }

        /// <summary>Starts the breach (also called when the Operative first enters the ring).</summary>
        public void Begin()
        {
            if (IsActive || IsComplete) return;
            IsActive = true;
            if (partnerBeam != null) partnerBeam.enabled = true;
            if (encounter != null && reinforcementPocket >= 0 && reinforcementPocket < encounter.Pockets.Count)
                encounter.Wake(encounter.Pockets[reinforcementPocket]);
            Started?.Invoke(this);
        }

        /// <summary>Advances the breach by <paramref name="seconds"/> (doubled while the Operative is inside).</summary>
        public void Advance(float seconds)
        {
            if (!IsActive || IsComplete) return;
            Progress01 = Mathf.Clamp01(Progress01 + seconds / BreachSeconds * (PlayerInside ? 2f : 1f));
            SetDisc(Progress01);
            if (Progress01 >= 1f) Complete();
        }

        void Complete()
        {
            IsComplete = true;
            IsActive = false;
            if (partnerBeam != null) partnerBeam.enabled = false;
            if (ringLight != null) ringLight.intensity = 4f;
            NarrativeRun.Bond.Modify(BondReward);
            PlayerCameraShake.TriggerGlobalShake(ShakeAmplitude, ShakeDuration);
            Completed?.Invoke(this);
        }

        void SetDisc(float t)
        {
            if (progressDisc == null) return;
            float d = Mathf.Max(0.001f, t) * radius * 2f;
            progressDisc.localScale = new Vector3(d, progressDisc.localScale.y, d);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
