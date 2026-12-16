using System;
using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// The floor plan of a ship, for the map on screen: its outline from above and its rooms, on a
    /// lower and an upper deck. Doors and gravity zones aren't in it; the map takes those from the
    /// ship itself. One asset per ship that has a map.
    /// New in the slice.
    /// </summary>
    [CreateAssetMenu(menuName = "WTA/Ship Map")]
    public class ShipMap : ScriptableObject
    {
        /// <summary>
        /// How high above a deck's floor to look when telling what is on it, in metres.
        /// </summary>
        private const float LookHeight = 1.5f;

        /// <summary>
        /// A room.
        /// </summary>
        [Serializable]
        public struct Room
        {
            /// <summary>
            /// Its name, or empty for one too small to name.
            /// </summary>
            public string Name;

            /// <summary>
            /// 0 for the lower deck, 1 for the upper one.
            /// </summary>
            public int Deck;

            /// <summary>
            /// Where it is, in ship-local metres: x is the ship's z (forward), y the ship's x (to
            /// starboard).
            /// </summary>
            public Rect Area;
        }

        /// <summary>
        /// Height of the upper deck's floor, in ship-local metres. The lower one is at 0.
        /// </summary>
        [SerializeField]
        private float _upperFloor = 3.4f;

        /// <summary>
        /// The starboard half of the hull's edge, from stern to nose: x is the ship's z, y how far
        /// out the hull goes there. The port half mirrors it.
        /// </summary>
        [SerializeField]
        private Vector2[] _outline = Array.Empty<Vector2>();

        /// <summary>
        /// Every room on both decks.
        /// </summary>
        [SerializeField]
        private Room[] _rooms = Array.Empty<Room>();

        /// <inheritdoc cref="_outline"/>
        public Vector2[] Outline => _outline;

        /// <inheritdoc cref="_rooms"/>
        public Room[] Rooms => _rooms;

        /// <summary>
        /// The deck a ship-local height belongs to.
        /// </summary>
        public int DeckAt(float height)
        {
            return height < _upperFloor - 0.5f ? 0 : 1;
        }

        /// <summary>
        /// True if something this high and low is on a deck.
        /// </summary>
        public bool IsOnDeck(Bounds bounds, int deck)
        {
            float height = (deck == 0 ? 0f : _upperFloor) + LookHeight;
            return bounds.min.y <= height && bounds.max.y >= height;
        }
    }
}
