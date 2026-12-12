using UnityEngine;

namespace TheBond.Managers
{
    /// <summary>
    /// Read-only record of the sector's floor plan, written by the scene builder: the layout style, the walkable rooms
    /// (metre rectangles on the 2 m grid, x and z) and the number of side treasure rooms. Used by tests and tooling.
    /// </summary>
    [DisallowMultipleComponent]
    public class SectorLayout : MonoBehaviour
    {
        [SerializeField] string style = "";
        [SerializeField] RectInt[] rooms = new RectInt[0];
        [SerializeField] int treasureRooms;

        public string Style => style;
        public RectInt[] Rooms => rooms;
        public int TreasureRooms => treasureRooms;

        public void Configure(string layoutStyle, RectInt[] walkableRooms, int treasureRoomCount)
        {
            style = layoutStyle;
            rooms = walkableRooms;
            treasureRooms = treasureRoomCount;
        }

        /// <summary>True when (x, z) lies inside any walkable room.</summary>
        public bool Contains(float x, float z)
        {
            foreach (RectInt r in rooms)
                if (x >= r.xMin && x <= r.xMax && z >= r.yMin && z <= r.yMax) return true;
            return false;
        }

        /// <summary>The plan's bounding rectangle (x, z).</summary>
        public Rect Bounds
        {
            get
            {
                if (rooms.Length == 0) return new Rect();
                float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                foreach (RectInt r in rooms)
                {
                    x0 = Mathf.Min(x0, r.xMin); z0 = Mathf.Min(z0, r.yMin);
                    x1 = Mathf.Max(x1, r.xMax); z1 = Mathf.Max(z1, r.yMax);
                }
                return Rect.MinMaxRect(x0, z0, x1, z1);
            }
        }
    }
}
