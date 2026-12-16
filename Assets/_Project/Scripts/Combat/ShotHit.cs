using UnityEngine;

namespace WTA.Combat
{
    /// <summary>
    /// Where a shot ended, as found by <see cref="ShotQuery"/>. If it hit nothing, that is the
    /// point at full range. The point is kept in a frame, so the place stays right on a moving
    /// ship.
    /// </summary>
    public struct ShotHit
    {
        /// <summary>
        /// The frame <see cref="Point"/> and <see cref="Direction"/> are in: -1 for the world, else
        /// a ship id.
        /// </summary>
        public int Frame;

        /// <summary>
        /// Where the shot ended.
        /// </summary>
        public Vector3 Point;

        /// <summary>
        /// Which way it was going.
        /// </summary>
        public Vector3 Direction;

        /// <summary>
        /// The body it hit, or null. Ask <see cref="ShootableRegistry"/> whether it reacts; a hull
        /// never does.
        /// </summary>
        public Rigidbody Body;
    }
}
