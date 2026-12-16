using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// Mans a ship: when the server starts the raid scene, it spawns one guard on every
    /// <see cref="GuardSpawnPoint"/> under the ship. It also counts who killed how many.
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
        /// The guards' numbers.
        /// </summary>
        [SerializeField]
        private GuardConfig _config;

        /// <summary>
        /// Server: the ways around the ship, shared by all guards.
        /// </summary>
        private GuardRoutes _routes;

        /// <summary>
        /// Server: the guards of this raid. One that drifted away is gone from the scene.
        /// </summary>
        private readonly List<Guard> _guards = new();

        /// <summary>
        /// Server: guards killed, by the killer's id.
        /// </summary>
        private readonly Dictionary<int, int> _kills = new();

        /// <summary>
        /// Server: how many guards a player killed this raid.
        /// </summary>
        public int GetKills(int playerId)
        {
            return _kills.TryGetValue(playerId, out int kills) ? kills : 0;
        }

        /// <summary>
        /// Server: replaces every guard, dead or alive, for a new raid.
        /// </summary>
        public void RespawnAll()
        {
            foreach (Guard guard in _guards)
            {
                if (guard != null && guard.IsSpawned)
                    guard.Despawn();
            }
            SpawnAll();
        }

        /// <summary>
        /// Mans the ship.
        /// </summary>
        public override void OnStartServer()
        {
            _routes = new GuardRoutes(_ship, _config.Height * 0.5f);
            SpawnAll();
        }

        /// <summary>
        /// Spawns the guards. Each is told its ship and post before it goes onto the network.
        /// Markers are read relative to the ship, so it doesn't matter where the ship is by now.
        /// </summary>
        private void SpawnAll()
        {
            _guards.Clear();
            _kills.Clear();
            Transform ship = _ship.transform;
            foreach (GuardSpawnPoint marker in _ship.GetComponentsInChildren<GuardSpawnPoint>())
            {
                Vector3 position = ship.InverseTransformPoint(marker.transform.position);
                Quaternion rotation = Quaternion.Inverse(ship.rotation) * marker.transform.rotation;
                Guard guard = Instantiate(_guardPrefab);
                guard.SetPost(_ship, new Pose(position, rotation), _routes);
                guard.Killed += Guard_Killed;
                _guards.Add(guard);
                ServerManager.Spawn(guard.NetworkObject, null, gameObject.scene);
            }
        }

        /// <summary>
        /// Counts a kill.
        /// </summary>
        private void Guard_Killed(int killerId)
        {
            _kills[killerId] = GetKills(killerId) + 1;
        }
    }
}
