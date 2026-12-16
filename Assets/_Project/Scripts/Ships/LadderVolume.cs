using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Where a ladder is climbed. The box holds the feet of whoever is on it, from the floor the
    /// ladder stands on to the floor it leads to; its middle is where they hang. Local forward
    /// points from the climber into the ladder, and local up along it.
    /// It only says where; the Player layer's LadderMode does the climbing, and only in gravity.
    /// Sits under the ship's Volumes. The hull's collision must leave room to step off at the top.
    /// Read by <see cref="ShipZones.TryGetLadder"/>.
    /// New in the slice.
    /// </summary>
    public class LadderVolume : ShipVolume
    {
        /// <summary>
        /// From the climber into the ladder, ship-local.
        /// </summary>
        public Vector3 Into => RotationInShip * Vector3.forward;

        /// <summary>
        /// Along the ladder, ship-local.
        /// </summary>
        public Vector3 Up => RotationInShip * Vector3.up;

        /// <summary>
        /// To the climber's right, ship-local.
        /// </summary>
        public Vector3 Right => RotationInShip * Vector3.right;

        /// <inheritdoc/>
        protected override Color GizmoColor => Color.green;

        /// <summary>
        /// Where feet are on the ladder: x to the right of its middle, y below the floor it leads to
        /// (negative on the way up), z further in than where one hangs.
        /// </summary>
        public Vector3 Locate(Vector3 feet)
        {
            Vector3 point = ToVolume(feet);
            point.y -= Size.y * 0.5f;
            return point;
        }
    }
}
