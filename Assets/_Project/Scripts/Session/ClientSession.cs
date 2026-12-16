using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using WTA.Core;

namespace WTA.Session
{
    /// <summary>
    /// This client's connection, from typing an address to being back in the menu. It connects,
    /// gives up after a while, notices when the player is aboard, and says in words why a session
    /// failed or ended. Once offline it goes back to the menu scene.
    /// The menus call <see cref="Join"/> and <see cref="Leave"/> and read <see cref="Phase"/> and
    /// <see cref="Problem"/>; <see cref="SessionBootstrap"/> uses it to join automatically.
    /// Sits on the NetworkManager object, which survives scene changes. Does nothing on a server.
    /// Replaces the temporary join panel.
    /// </summary>
    [RequireComponent(typeof(NetworkManager), typeof(CrewAuthenticator))]
    public class ClientSession : MonoBehaviour
    {
        /// <summary>
        /// Where the last address is saved.
        /// </summary>
        private const string AddressKey = "WTA.Address";

        /// <summary>
        /// Seconds between two tries.
        /// </summary>
        private const float RetryDelay = 1f;

        /// <summary>
        /// Default port and address, time limit and scene names.
        /// </summary>
        [SerializeField]
        private SessionConfig _config;

        /// <summary>
        /// The NetworkManager on this object.
        /// </summary>
        private NetworkManager _networkManager;

        /// <summary>
        /// Knows why the server turned the player down.
        /// </summary>
        private CrewAuthenticator _authenticator;

        /// <summary>
        /// Address being joined, without the port.
        /// </summary>
        private string _host;

        /// <summary>
        /// Port being joined.
        /// </summary>
        private ushort _port;

        /// <summary>
        /// Tries left after this one.
        /// </summary>
        private int _triesLeft;

        /// <summary>
        /// Seconds until the next try.
        /// </summary>
        private float _retryIn;

        /// <summary>
        /// A try is under way, so the connection stopping means that it failed.
        /// </summary>
        private bool _trying;

        /// <summary>
        /// Seconds left for the current try.
        /// </summary>
        private float _timeLeft;

        /// <summary>
        /// The menu scene is being loaded.
        /// </summary>
        private bool _returning;

        /// <summary>
        /// Where this client is now.
        /// </summary>
        public SessionPhase Phase { get; private set; }

        /// <summary>
        /// Why the last session failed or ended, for the player, or null if they left themselves.
        /// </summary>
        public string Problem { get; private set; }

        /// <summary>
        /// The address being joined, as shown to the player.
        /// </summary>
        public string Address => _port == _config.Port ? _host : $"{_host}:{_port}";

        /// <summary>
        /// The address joined last time, to fill in the menu.
        /// </summary>
        public string LastAddress => PlayerPrefs.GetString(AddressKey, _config.DefaultAddress);

        /// <summary>
        /// True if this process is the server, which has no menus.
        /// </summary>
        public bool IsServer => _networkManager.IsServerStarted;

        /// <summary>
        /// Finds the parts and listens to the connection.
        /// </summary>
        private void Awake()
        {
            _networkManager = GetComponent<NetworkManager>();
            _authenticator = GetComponent<CrewAuthenticator>();
            _networkManager.ClientManager.OnClientConnectionState += ClientManager_OnClientConnectionState;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            if (_networkManager != null)
                _networkManager.ClientManager.OnClientConnectionState -= ClientManager_OnClientConnectionState;
        }

        /// <summary>
        /// Joins the server at an address, with or without ":port" behind it, and remembers it.
        /// </summary>
        public void Join(string address)
        {
            if (!TryParse(address, out string host, out ushort port))
            {
                Problem = $"\"{address}\" is not an address";
                return;
            }
            PlayerPrefs.SetString(AddressKey, address.Trim());
            Join(host, port, 1);
        }

        /// <summary>
        /// Joins a server, trying up to the given number of times if it can't be reached.
        /// </summary>
        public void Join(string host, ushort port, int tries)
        {
            if (Phase != SessionPhase.Offline)
                return;
            _host = host;
            _port = port;
            _triesLeft = tries;
            _retryIn = 0f;
            _trying = false;
            Problem = null;
            Phase = SessionPhase.Connecting;
        }

        /// <summary>
        /// Leaves the raid, or stops trying to get in.
        /// </summary>
        public void Leave()
        {
            End(null);
        }

        /// <summary>
        /// Follows the connection and returns to the menu scene once offline.
        /// </summary>
        private void Update()
        {
            if (Phase == SessionPhase.Connecting)
                StepConnecting();
            else if (Phase == SessionPhase.Loading && _networkManager.ClientManager.Connection.FirstObject != null && SimClock.IsReady)
                Phase = SessionPhase.Playing;
            else if (Phase == SessionPhase.Offline)
                ReturnToMenu();
        }

        /// <summary>
        /// Starts a try when it is due and watches the time limit of the one under way. A try can't
        /// start while the previous connection is still closing; then it is simply due again next
        /// frame.
        /// </summary>
        private void StepConnecting()
        {
            if (_networkManager.IsClientStarted)
            {
                Phase = SessionPhase.Loading;
                return;
            }
            if (!_trying)
            {
                _retryIn -= Time.unscaledDeltaTime;
                if (_retryIn > 0f || _networkManager.TransportManager.Transport.GetConnectionState(false) != LocalConnectionState.Stopped)
                    return;
                _triesLeft--;
                _timeLeft = _config.ConnectTimeout;
                _trying = true;
                _networkManager.ClientManager.StartConnection(_host, _port);
                return;
            }
            _timeLeft -= Time.unscaledDeltaTime;
            if (_timeLeft <= 0f)
                End($"No answer from {Address}");
        }

        /// <summary>
        /// The connection stopped without the player asking for it: try again, or say why.
        /// </summary>
        private void ClientManager_OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Stopped || Phase == SessionPhase.Offline || !_trying)
                return;
            _trying = false;
            if (_authenticator.Refusal != null)
                End(_authenticator.Refusal);
            else if (Phase != SessionPhase.Connecting)
                End("Lost connection to the server");
            else if (_triesLeft > 0)
                _retryIn = RetryDelay;
            else
                End($"Couldn't reach {Address}");
        }

        /// <summary>
        /// Goes offline, with the reason to show. The phase changes first, so the connection
        /// stopping isn't taken for a failure.
        /// </summary>
        private void End(string problem)
        {
            Problem = problem;
            Phase = SessionPhase.Offline;
            _trying = false;
            _networkManager.ClientManager.StopConnection();
        }

        /// <summary>
        /// Loads the menu scene in place of the raid if the raid is still there. Checked every
        /// frame while offline, because a raid that was loading when the player left still finishes
        /// loading.
        /// </summary>
        private void ReturnToMenu()
        {
            bool inRaid = !IsServer && SceneManager.GetSceneByName(_config.RaidScene).isLoaded;
            if (inRaid && !_returning)
                SceneManager.LoadScene(_config.MenuScene);
            _returning = inRaid;
        }

        /// <summary>
        /// Splits "host" or "host:port". An empty address is the default one.
        /// </summary>
        private bool TryParse(string address, out string host, out ushort port)
        {
            string[] parts = (string.IsNullOrWhiteSpace(address) ? _config.DefaultAddress : address.Trim()).Split(':');
            host = parts[0];
            port = _config.Port;
            return host.Length > 0 && parts.Length <= 2 && (parts.Length == 1 || ushort.TryParse(parts[1], out port));
        }
    }
}
