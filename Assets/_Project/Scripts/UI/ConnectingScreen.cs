using UnityEngine;
using UnityEngine.UIElements;
using WTA.Session;

namespace WTA.UI
{
    /// <summary>
    /// Covers the time between pressing Join and being aboard: what is happening, and Cancel.
    /// Lives under the NetworkManager object, because the scene changes while it is up.
    /// New in the slice.
    /// </summary>
    public class ConnectingScreen : MenuScreen
    {
        /// <summary>
        /// The connection being made.
        /// </summary>
        [SerializeField]
        private ClientSession _session;

        /// <summary>
        /// What is happening.
        /// </summary>
        private Label _status;

        /// <inheritdoc/>
        protected override void Build()
        {
            _status = Screen.Q<Label>("status");
            _status.enableRichText = false;
            Screen.Q<Button>("cancel").clicked += _session.Leave;
        }

        /// <summary>
        /// Follows the session.
        /// </summary>
        private void Update()
        {
            bool connecting = _session.Phase == SessionPhase.Connecting;
            bool busy = connecting || _session.Phase == SessionPhase.Loading;
            if (busy != IsShown)
                SetShown(busy);
            if (busy)
                _status.text = connecting ? $"CONNECTING TO {_session.Address}..." : "LOADING THE RAID...";
        }
    }
}
