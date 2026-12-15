using UnityEngine;

namespace WTA.Bodies
{
    /// <summary>
    /// Where a loose body was at one server tick, as sent by <see cref="LooseBodySync"/>.
    /// The pose is always relative to a ship, even while the body is out in space (then it's the
    /// nearest one). Ships move fast and clients see loose bodies slightly late, so a late world
    /// position would trail behind the ship; a late position relative to the ship doesn't.
    /// </summary>
    public struct BodySnapshot
    {
        /// <summary>
        /// The server tick this pose is the result of.
        /// </summary>
        public long Tick;

        /// <summary>
        /// The ship the pose is relative to. <see cref="Ships.FrameMath.World"/> only if there is
        /// no ship at all.
        /// </summary>
        public int Ship;

        /// <summary>
        /// True if the body is in that ship's frame, false if it's in the world frame near it.
        /// </summary>
        public bool Aboard;

        /// <summary>
        /// Position relative to the ship at <see cref="Tick"/>.
        /// </summary>
        public Vector3 Position;

        /// <summary>
        /// Rotation relative to the ship at <see cref="Tick"/>.
        /// </summary>
        public Quaternion Rotation;
    }
}
