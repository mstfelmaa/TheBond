using System.Collections.Generic;
using TheBond.Combat;
using UnityEngine;

namespace TheBond.Managers
{
    public enum WaypointKind { Objective, BuffTerminal, LootCache, Boss }

    [DisallowMultipleComponent]
    public sealed class WaypointMarker : MonoBehaviour
    {
        static readonly List<WaypointMarker> markers = new List<WaypointMarker>();
        public static IReadOnlyList<WaypointMarker> ActiveMarkers { get; } = markers.AsReadOnly();

        [SerializeField] WaypointKind kind;
        [SerializeField] string label;
        [SerializeField] bool isVisible = true;
        [SerializeField] Vector3 worldOffset = new Vector3(0f, 1.4f, 0f);

        BuffTerminal terminal;
        LootCache cache;

        public WaypointKind Kind { get => kind; set => kind = value; }
        public Vector3 WorldOffset { get => worldOffset; set => worldOffset = value; }
        public bool IsVisible
        {
            get => isVisible && (!terminal || !terminal.IsUsed) && (!cache || !cache.IsOpened);
            set => isVisible = value;
        }

        public string Label
        {
            get => !string.IsNullOrEmpty(label) ? label : kind switch
            {
                WaypointKind.BuffTerminal => "UPGRADE",
                WaypointKind.LootCache => "LOOT",
                WaypointKind.Boss => "BOSS",
                _ => "EXIT"
            };
            set => label = value;
        }

        internal static Color Tint(WaypointKind type) => type switch
        {
            WaypointKind.BuffTerminal => new Color32(46, 232, 255, 255),
            WaypointKind.LootCache => new Color32(255, 184, 48, 255),
            WaypointKind.Boss => new Color32(255, 59, 78, 255),
            _ => new Color32(245, 166, 35, 255)
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMarkers() => markers.Clear();

        void Reset()
        {
            if (TryGetComponent<LootCache>(out _)) kind = WaypointKind.LootCache;
            else if (TryGetComponent<BuffTerminal>(out _)) kind = WaypointKind.BuffTerminal;
        }

        void OnEnable()
        {
            TryGetComponent(out terminal);
            TryGetComponent(out cache);
            markers.Add(this);
        }

        void OnDisable() => markers.Remove(this);
    }
}
