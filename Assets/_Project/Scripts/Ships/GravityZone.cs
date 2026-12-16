using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Artificial gravity in part of a ship. It pulls toward this object's local down, so a
    /// zone can pull any way by rotating it. Outside every zone there is no gravity. Zones
    /// should not overlap; where they do, the first one found that is on wins.
    /// It can be switched off and on; the Session layer's ShipGravity does that on the crew ship.
    /// Read by <see cref="ShipZones.GetGravity(Vector3, long)"/>.
    /// Replaces the PoC's gravity Bounds, which could only pull along the ship's down.
    /// </summary>
    public class GravityZone : ShipVolume
    {
        /// <summary>
        /// Strength of the pull, in m/s². The spec's starting value is 15.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _strength = 15f;

        /// <summary>
        /// Its name on the ship map, and in messages after "in the".
        /// </summary>
        [SerializeField]
        private string _displayName = "ship";

        /// <summary>
        /// Whether it pulls at the start of a raid.
        /// </summary>
        [SerializeField]
        private bool _startsOn = true;

        /// <summary>
        /// The last switching.
        /// </summary>
        private GravityOrder _order;

        /// <summary>
        /// The one before, for ticks replayed from before the last.
        /// </summary>
        private GravityOrder _previous;

        /// <inheritdoc cref="_strength"/>
        public float Strength => _strength;

        /// <inheritdoc cref="_displayName"/>
        public string DisplayName => _displayName;

        /// <inheritdoc cref="_startsOn"/>
        public bool StartsOn => _startsOn;

        /// <summary>
        /// Whether it pulls now.
        /// </summary>
        public bool IsOn => _order.IsOn;

        /// <summary>
        /// The gravity this zone applies while it is on, as a ship-local acceleration.
        /// </summary>
        public Vector3 Gravity => RotationInShip * Vector3.down * _strength;

        /// <inheritdoc/>
        protected override Color GizmoColor => Color.yellow;

        /// <summary>
        /// Starts as set up.
        /// </summary>
        private void Awake()
        {
            _order.IsOn = _startsOn;
            _previous = _order;
        }

        /// <summary>
        /// Switches it, on every peer.
        /// </summary>
        public void SetOrder(GravityOrder order)
        {
            _previous = _order;
            _order = order;
        }

        /// <summary>
        /// Whether it pulls at a tick.
        /// </summary>
        public bool IsOnAt(long tick)
        {
            return tick < _order.StartTick ? _previous.IsOn : _order.IsOn;
        }
    }
}
