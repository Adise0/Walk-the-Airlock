using System.Collections.Generic;
using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Every ship in the raid, by id. Ships add themselves on Awake and leave on destroy, so
    /// anything holding a ship id (a body standing on a deck, a network message) can find the
    /// ship without scene searches.
    /// Filled by <see cref="ShipRoot"/>; read by bodies, zones and the debug overlay.
    /// Replaces the PoC's lookups of ships by scene search.
    /// </summary>
    public static class ShipRegistry
    {
        /// <summary>
        /// Registered ships by id.
        /// </summary>
        private static readonly Dictionary<int, ShipRoot> _ships = new();

        /// <summary>
        /// Every registered ship.
        /// </summary>
        public static IReadOnlyCollection<ShipRoot> All => _ships.Values;

        /// <summary>
        /// Adds a ship. Two ships with the same id are a setup mistake: the second is refused and
        /// an error is logged.
        /// </summary>
        public static void Register(ShipRoot ship)
        {
            if (_ships.TryGetValue(ship.ShipId, out ShipRoot existing) && existing != ship)
            {
                Debug.LogError($"Ship id {ship.ShipId} is used by both {existing.name} and {ship.name}.", ship);
                return;
            }
            _ships[ship.ShipId] = ship;
        }

        /// <summary>
        /// Removes a ship, if it is the one registered under its id.
        /// </summary>
        public static void Unregister(ShipRoot ship)
        {
            if (_ships.TryGetValue(ship.ShipId, out ShipRoot existing) && existing == ship)
                _ships.Remove(ship.ShipId);
        }

        /// <summary>
        /// Finds a ship by id.
        /// </summary>
        public static bool TryGet(int shipId, out ShipRoot ship)
        {
            return _ships.TryGetValue(shipId, out ship);
        }

        /// <summary>
        /// Finds the ship whose hull is closest to a world point at a tick, and how far away it is
        /// in metres, measured to the box around the hull. False if no ship is ready.
        /// </summary>
        public static bool TryGetNearest(Vector3 worldPoint, double tick, out ShipRoot nearest, out float distance)
        {
            nearest = null;
            distance = float.MaxValue;
            foreach (ShipRoot ship in _ships.Values)
            {
                if (!ship.Pose.IsReady)
                    continue;
                ship.Pose.GetPose(tick, out Vector3 shipPosition, out Quaternion shipRotation);
                Vector3 local = Quaternion.Inverse(shipRotation) * (worldPoint - shipPosition);
                float shipDistance = Mathf.Sqrt(ship.HullBounds.SqrDistance(local));
                if (shipDistance >= distance)
                    continue;
                nearest = ship;
                distance = shipDistance;
            }
            return nearest != null;
        }
    }
}
