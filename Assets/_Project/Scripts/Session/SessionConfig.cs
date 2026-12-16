using UnityEngine;

namespace WTA.Session
{
    /// <summary>
    /// Settings for starting and joining a raid session: how many players fit, where to connect
    /// and which scene to load. One asset, read by <see cref="SessionBootstrap"/> (and later by the
    /// menus and SessionManager), so no network number is typed into a component anywhere else.
    /// Replaces the PoC's reliance on FishNet's defaults (Tugboat added at runtime on port 7770).
    /// </summary>
    [CreateAssetMenu(fileName = "SessionConfig", menuName = "WTA/Session Config")]
    public class SessionConfig : ScriptableObject
    {
        /// <summary>
        /// Most players in one raid, host included. Joiners past this are turned away (M8).
        /// </summary>
        [SerializeField, Min(1)]
        private int _maxPlayers = 4;

        /// <summary>
        /// Port the host listens on and joiners connect to. ASSUMPTION: 7770, FishNet Tugboat's
        /// default, which is what the PoC ran on (its scene had no transport set).
        /// </summary>
        [SerializeField]
        private ushort _port = 7770;

        /// <summary>
        /// Address used to join when none is given: the Join field's first value, the -client
        /// flag without -ip, and Multiplayer Play Mode clients.
        /// </summary>
        [SerializeField]
        private string _defaultAddress = "127.0.0.1";

        /// <summary>
        /// Seconds a join may take before the menu gives up with "timed out" (M8).
        /// </summary>
        [SerializeField, Min(1f)]
        private float _connectTimeout = 10f;

        /// <summary>
        /// Name of the scene holding the ships, loaded by FishNet as a global scene. Must be in
        /// Build Settings.
        /// </summary>
        [SerializeField]
        private string _raidScene = "Raid";

        /// <summary>
        /// Name of the scene with the main menu, the first in the build.
        /// </summary>
        [SerializeField]
        private string _menuScene = "MainMenu";

        /// <inheritdoc cref="_maxPlayers"/>
        public int MaxPlayers => _maxPlayers;

        /// <inheritdoc cref="_port"/>
        public ushort Port => _port;

        /// <inheritdoc cref="_defaultAddress"/>
        public string DefaultAddress => _defaultAddress;

        /// <inheritdoc cref="_connectTimeout"/>
        public float ConnectTimeout => _connectTimeout;

        /// <inheritdoc cref="_raidScene"/>
        public string RaidScene => _raidScene;

        /// <inheritdoc cref="_menuScene"/>
        public string MenuScene => _menuScene;
    }
}
