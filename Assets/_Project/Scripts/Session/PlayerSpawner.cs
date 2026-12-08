using FishNet.Connection;
using FishNet.Managing;
using FishNet.Object;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WTA.Session
{
    /// <summary>
    /// TEMPORARY until the SessionManager (M8): on the server, spawns one player for each client
    /// as soon as that client has loaded the raid scene, owned by that client and placed in the
    /// raid scene. FishNet despawns it again when the client leaves. Where on the ship the player
    /// appears is the player's own business (PlayerSim picks a spawn point).
    /// Sits next to the NetworkManager and SessionBootstrap in the menu scene.
    /// Replaces FishNet's PlayerSpawner component that the PoC used.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class PlayerSpawner : MonoBehaviour
    {
        /// <summary>
        /// The player prefab.
        /// </summary>
        [SerializeField]
        private NetworkObject _playerPrefab;

        /// <summary>
        /// Session settings, for the raid scene's name.
        /// </summary>
        [SerializeField]
        private SessionConfig _config;

        /// <summary>
        /// The NetworkManager on this object.
        /// </summary>
        private NetworkManager _networkManager;

        /// <summary>
        /// Listens for clients finishing their scene load.
        /// </summary>
        private void Awake()
        {
            _networkManager = GetComponent<NetworkManager>();
            _networkManager.SceneManager.OnClientLoadedStartScenes += SceneManager_OnClientLoadedStartScenes;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            if (_networkManager != null)
                _networkManager.SceneManager.OnClientLoadedStartScenes -= SceneManager_OnClientLoadedStartScenes;
        }

        /// <summary>
        /// Spawns the client's player in the raid scene, on the server side of the event only.
        /// </summary>
        private void SceneManager_OnClientLoadedStartScenes(NetworkConnection connection, bool asServer)
        {
            if (!asServer)
                return;
            Scene raid = SceneManager.GetSceneByName(_config.RaidScene);
            NetworkObject player = Instantiate(_playerPrefab);
            if (raid.IsValid())
                SceneManager.MoveGameObjectToScene(player.gameObject, raid);
            _networkManager.ServerManager.Spawn(player, connection, raid);
        }
    }
}
