using System;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Transporting;
using UnityEngine;
using WTA.Core;
#if UNITY_EDITOR
using Unity.Multiplayer.PlayMode;
#endif

namespace WTA.Session
{
    /// <summary>
    /// Starts a session: running the dedicated server, or joining one. There is never a host
    /// (a server with a player in the same process); players only ever join.
    /// Once the server is up it loads the raid scene as a FishNet global scene, so every client
    /// that connects, including late joiners, loads it too. The raid scene replaces the menu scene,
    /// which only exists outside a session. This object survives the switch because the
    /// NetworkManager on it is DontDestroyOnLoad; a menu scene loaded again later brings a
    /// duplicate NetworkManager, which FishNet destroys (Persistence: DestroyNewest).
    /// Lives next to the NetworkManager in the menu scene. The menus call <see cref="Join"/>; on
    /// its own it starts what the build, the command line or the editor asks for.
    /// Replaces the PoC's DemoAutoStart (same -server / -client flags) and its NetworkManager HUD.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class SessionBootstrap : MonoBehaviour
    {
        /// <summary>
        /// Command-line flag: run this build as the dedicated server.
        /// </summary>
        private const string ServerFlag = "-server";

        /// <summary>
        /// Command-line flag: join a server on start.
        /// </summary>
        private const string ClientFlag = "-client";

        /// <summary>
        /// Command-line flag followed by the address to join with -client.
        /// </summary>
        private const string AddressFlag = "-ip";

        /// <summary>
        /// Address of a server on this machine: the editor or the dev-server build.
        /// </summary>
        private const string LoopbackAddress = "127.0.0.1";

        /// <summary>
        /// Frame rate cap for the dedicated server, which draws nothing and only needs to keep up
        /// with ticks.
        /// </summary>
        private const int DedicatedServerFrameRate = 120;

        /// <summary>
        /// Seconds between join attempts when joining automatically (flag or editor), so a client
        /// that starts before the server keeps trying instead of giving up.
        /// </summary>
        private const float AutoJoinRetryDelay = 1f;

        /// <summary>
        /// How many times an automatic join retries before giving up.
        /// </summary>
        private const int AutoJoinAttempts = 10;

        /// <summary>
        /// Session settings: port, default address and raid scene.
        /// </summary>
        [SerializeField]
        private SessionConfig _config;

        /// <summary>
        /// The NetworkManager on this GameObject.
        /// </summary>
        private NetworkManager _networkManager;

        /// <summary>
        /// Address of the current automatic join, reused by its retries.
        /// </summary>
        private string _autoJoinAddress;

        /// <summary>
        /// Automatic join attempts left. Zero when not joining automatically.
        /// </summary>
        private int _autoJoinAttemptsLeft;

        /// <inheritdoc cref="_config"/>
        public SessionConfig Config => _config;

        /// <summary>
        /// True in a dedicated server build. The editor can compile with UNITY_SERVER when its
        /// build target is Dedicated Server, and that must not turn Play mode into a server.
        /// </summary>
        private static bool IsDedicatedServerBuild
        {
            get
            {
#if UNITY_SERVER && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Finds the NetworkManager, binds the simulation clock to it and listens to its server and
        /// client connection states.
        /// </summary>
        private void Awake()
        {
            _networkManager = GetComponent<NetworkManager>();
            SimClock.Initialize(_networkManager);
            _networkManager.ServerManager.OnServerConnectionState += ServerManager_OnServerConnectionState;
            _networkManager.ClientManager.OnClientConnectionState += ClientManager_OnClientConnectionState;
        }

        /// <summary>
        /// Runs the automatic start after every Awake, so FishNet's managers are initialized.
        /// </summary>
        private void Start()
        {
            AutoStart();
        }

        /// <summary>
        /// Stops listening to the NetworkManager.
        /// </summary>
        private void OnDestroy()
        {
            if (_networkManager == null)
                return;
            _networkManager.ServerManager.OnServerConnectionState -= ServerManager_OnServerConnectionState;
            _networkManager.ClientManager.OnClientConnectionState -= ClientManager_OnClientConnectionState;
        }

        /// <summary>
        /// Connects to a server. The raid scene loads once connected, and the result arrives
        /// through FishNet's client connection state.
        /// </summary>
        public void Join(string address, ushort port)
        {
            _networkManager.ClientManager.StartConnection(address, port);
        }

        /// <summary>
        /// Starts the server on the configured port, with no player, skipping the menus. Does
        /// nothing if the server is already running: Tugboat answers a second start by restarting
        /// the socket, which drops every client and loads the raid scene again. FishNet's own
        /// Start On Headless is off on the ServerManager for the same reason; this class owns
        /// start-up.
        /// </summary>
        public void StartDedicatedServer()
        {
            if (_networkManager.ServerManager.Started)
                return;
            Application.targetFrameRate = DedicatedServerFrameRate;
            _networkManager.ServerManager.StartConnection(_config.Port);
        }

        /// <summary>
        /// Starts whatever the build, the command line or the editor asks for at launch;
        /// otherwise nothing, and the player uses the menu.
        /// </summary>
        private void AutoStart()
        {
            if (IsDedicatedServerBuild || HasFlag(ServerFlag))
                StartDedicatedServer();
            else if (HasFlag(ClientFlag))
                StartAutoJoin(GetFlagValue(AddressFlag) ?? _config.DefaultAddress);
            else
                AutoStartInEditor();
        }

        /// <summary>
        /// Picks this editor's role on Play. Multiplayer Play Mode clones always join this
        /// machine. The main editor is the server, unless Tools > Dev Server > Build Before Play
        /// is on: then the dev-server build already holds the port, and the main editor joins it
        /// as one more client.
        /// </summary>
        private void AutoStartInEditor()
        {
#if UNITY_EDITOR
            if (CurrentPlayer.IsMainEditor && !DevServerPrefs.BuildBeforePlay)
                StartDedicatedServer();
            else
                StartAutoJoin(LoopbackAddress);
#endif
        }

        /// <summary>
        /// Joins an address, retrying a few times if the server isn't up yet.
        /// </summary>
        private void StartAutoJoin(string address)
        {
            _autoJoinAddress = address;
            _autoJoinAttemptsLeft = AutoJoinAttempts;
            RetryAutoJoin();
        }

        /// <summary>
        /// One attempt of an automatic join. Called again by the client connection state when an
        /// attempt fails.
        /// </summary>
        private void RetryAutoJoin()
        {
            _autoJoinAttemptsLeft--;
            Join(_autoJoinAddress, _config.Port);
        }

        /// <summary>
        /// Loads the raid scene for everyone once the server is running, in place of every scene
        /// loaded before (the menu), and makes it the active scene so its lighting applies and
        /// runtime objects are created in it.
        /// </summary>
        private void ServerManager_OnServerConnectionState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Started)
                return;

            SceneLookupData raid = SceneLookupData.CreateData(_config.RaidScene);
            SceneLoadData load = new(raid)
            {
                PreferredActiveScene = new PreferredScene(raid),
                ReplaceScenes = ReplaceOption.All,
            };
            _networkManager.SceneManager.LoadGlobalScenes(load);
        }

        /// <summary>
        /// Ends an automatic join once connected, or schedules the next attempt when one failed.
        /// </summary>
        private void ClientManager_OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started)
                _autoJoinAttemptsLeft = 0;
            else if (args.ConnectionState == LocalConnectionState.Stopped && _autoJoinAttemptsLeft > 0)
                Invoke(nameof(RetryAutoJoin), AutoJoinRetryDelay);
        }

        /// <summary>
        /// True if the command line contains a flag.
        /// </summary>
        private static bool HasFlag(string flag)
        {
            return Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;
        }

        /// <summary>
        /// The argument after a flag, or null if the flag is missing or last.
        /// </summary>
        private static string GetFlagValue(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, flag);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
