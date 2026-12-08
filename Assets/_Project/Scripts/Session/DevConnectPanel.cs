using FishNet.Managing;
using UnityEngine;

namespace WTA.Session
{
    /// <summary>
    /// TEMPORARY (M0 to M8): a bare Join panel drawn with OnGUI, shown while offline, so a client
    /// build can join a server before the real menus exist. Calls <see cref="SessionBootstrap"/>
    /// and nothing else. Delete it when the main menu lands in M8.
    /// Replaces the PoC's FishNet NetworkManager HUD.
    /// </summary>
    [RequireComponent(typeof(SessionBootstrap))]
    public class DevConnectPanel : MonoBehaviour
    {
        /// <summary>
        /// Screen area the panel is drawn in, in pixels from the top-left corner.
        /// </summary>
        private static readonly Rect Area = new(10f, 10f, 220f, 80f);

        /// <summary>
        /// The bootstrap the buttons call.
        /// </summary>
        private SessionBootstrap _bootstrap;

        /// <summary>
        /// Used to hide the panel once a session is running.
        /// </summary>
        private NetworkManager _networkManager;

        /// <summary>
        /// Address typed in the Join field.
        /// </summary>
        private string _address;

        /// <summary>
        /// Finds the bootstrap and fills the Join field with the default address.
        /// </summary>
        private void Awake()
        {
            _bootstrap = GetComponent<SessionBootstrap>();
            _networkManager = GetComponent<NetworkManager>();
            _address = _bootstrap.Config.DefaultAddress;
        }

        /// <summary>
        /// Draws the address field and the Join button while offline.
        /// </summary>
        private void OnGUI()
        {
            if (!_networkManager.IsOffline)
                return;

            GUILayout.BeginArea(Area, GUI.skin.box);
            _address = GUILayout.TextField(_address);
            if (GUILayout.Button("Join"))
                _bootstrap.Join(_address, _bootstrap.Config.Port);
            GUILayout.EndArea();
        }
    }
}
