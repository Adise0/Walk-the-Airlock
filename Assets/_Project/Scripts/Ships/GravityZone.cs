using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Artificial gravity in part of a ship. It pulls toward this object's local down, so a
    /// zone can pull any way by rotating it. Outside every zone there is no gravity. Zones
    /// should not overlap; where they do, the first one found wins.
    /// Read by <see cref="ShipZones.GetGravity"/>.
    /// Replaces the PoC's gravity Bounds, which could only pull along the ship's down.
    /// </summary>
    public class GravityZone : ShipVolume
    {
        /// <summary>
        /// Strength of the pull, in m/s². The spec's starting value is 15.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _strength = 15f;

        /// <inheritdoc cref="_strength"/>
        public float Strength => _strength;

        /// <summary>
        /// The gravity this zone applies, as a ship-local acceleration.
        /// </summary>
        public Vector3 Gravity => RotationInShip * Vector3.down * _strength;

        /// <inheritdoc/>
        protected override Color GizmoColor => Color.yellow;
    }
}
