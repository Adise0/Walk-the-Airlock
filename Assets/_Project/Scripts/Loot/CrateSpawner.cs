using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Ships;

namespace WTA.Loot
{
    /// <summary>
    /// Fills a ship's hold: when the server starts the raid scene, it spawns one crate on every
    /// <see cref="CrateSpawnPoint"/> under the ship.
    /// A scene NetworkObject in the raid scene, so it knows when the server is running.
    /// New in the slice: the PoC had no cargo.
    /// </summary>
    public class CrateSpawner : NetworkBehaviour
    {
        /// <summary>
        /// The ship whose hold is filled.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// The crate prefab.
        /// </summary>
        [SerializeField]
        private Crate _cratePrefab;

        /// <summary>
        /// Someone has picked up a crate since they were last put out.
        /// </summary>
        private readonly SyncVar<bool> _isAnyTaken = new();

        /// <inheritdoc cref="_isAnyTaken"/>
        public bool IsAnyTaken => _isAnyTaken.Value;

        /// <summary>
        /// Spawns the crates. Each is told its starting place before it goes onto the network.
        /// Markers are read relative to the ship, so it doesn't matter where the ship is by now.
        /// </summary>
        public override void OnStartServer()
        {
            SpawnAll();
            Crate.TakenServer += Crate_TakenServer;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        public override void OnStopServer()
        {
            Crate.TakenServer -= Crate_TakenServer;
        }

        /// <summary>
        /// Remembers that the first crate is taken.
        /// </summary>
        private void Crate_TakenServer()
        {
            _isAnyTaken.Value = true;
        }

        /// <summary>
        /// Server: removes every crate, wherever it is, and puts new ones on the markers, for a new
        /// raid.
        /// </summary>
        public void RespawnAll()
        {
            foreach (Crate crate in new List<Crate>(Crate.All))
                crate.Despawn();
            _isAnyTaken.Value = false;
            SpawnAll();
        }

        /// <summary>
        /// Server: puts a crate on every marker.
        /// </summary>
        private void SpawnAll()
        {
            Transform ship = _ship.transform;
            foreach (CrateSpawnPoint marker in _ship.GetComponentsInChildren<CrateSpawnPoint>())
            {
                Vector3 position = ship.InverseTransformPoint(marker.transform.position);
                Quaternion rotation = Quaternion.Inverse(ship.rotation) * marker.transform.rotation;
                Crate crate = Instantiate(_cratePrefab);
                crate.SetStart(_ship.ShipId, new Pose(position, rotation));
                ServerManager.Spawn(crate.NetworkObject, null, gameObject.scene);
            }
        }
    }
}
