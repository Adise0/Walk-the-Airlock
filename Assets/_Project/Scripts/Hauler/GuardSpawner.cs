using FishNet.Object;
using UnityEngine;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// Mans a ship: when the server starts the raid scene, it spawns one guard on every
    /// <see cref="GuardSpawnPoint"/> under the ship.
    /// A scene NetworkObject in the raid scene, so it knows when the server is running.
    /// New in the slice.
    /// </summary>
    public class GuardSpawner : NetworkBehaviour
    {
        /// <summary>
        /// The ship to guard.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// The guard prefab.
        /// </summary>
        [SerializeField]
        private Guard _guardPrefab;

        /// <summary>
        /// Spawns the guards. Each is told its ship and post before it goes onto the network.
        /// Markers are read relative to the ship, so it doesn't matter where the ship is by now.
        /// </summary>
        public override void OnStartServer()
        {
            Transform ship = _ship.transform;
            foreach (GuardSpawnPoint marker in _ship.GetComponentsInChildren<GuardSpawnPoint>())
            {
                Vector3 position = ship.InverseTransformPoint(marker.transform.position);
                Quaternion rotation = Quaternion.Inverse(ship.rotation) * marker.transform.rotation;
                Guard guard = Instantiate(_guardPrefab);
                guard.SetPost(_ship, new Pose(position, rotation));
                ServerManager.Spawn(guard.NetworkObject, null, gameObject.scene);
            }
        }
    }
}
