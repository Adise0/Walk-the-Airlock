using UnityEngine;
using UnityEngine.UIElements;
using WTA.Session;

namespace WTA.UI
{
    /// <summary>
    /// The main menu: name, server address, Join, Settings, Controls and Quit, and why the last
    /// session ended. Shown whenever this client is offline.
    /// Lives under the NetworkManager object, so it is there in every scene.
    /// Replaces the temporary join panel.
    /// </summary>
    public class MainMenuScreen : MenuScreen
    {
        /// <summary>
        /// Joins, and knows what went wrong.
        /// </summary>
        [SerializeField]
        private ClientSession _session;

        /// <summary>
        /// Opened by the Controls button.
        /// </summary>
        [SerializeField]
        private ControlsScreen _controls;

        /// <summary>
        /// Opened by the Settings button.
        /// </summary>
        [SerializeField]
        private SettingsScreen _settings;

        /// <summary>
        /// The player's name.
        /// </summary>
        private TextField _name;

        /// <summary>
        /// The server's address.
        /// </summary>
        private TextField _address;

        /// <summary>
        /// Why the last session failed or ended.
        /// </summary>
        private Label _problem;

        /// <inheritdoc/>
        protected override void Build()
        {
            _name = Screen.Q<TextField>("name");
            _name.maxLength = PlayerIdentity.MaxLength;
            _address = Screen.Q<TextField>("address");
            _problem = Screen.Q<Label>("problem");
            _problem.enableRichText = false;
            Screen.Q<Label>("version").text = $"v{Application.version}";
            Screen.Q<Button>("join").clicked += Join_Clicked;
            Screen.Q<Button>("settings").clicked += _settings.Open;
            Screen.Q<Button>("controls").clicked += _controls.Open;
            Screen.Q<Button>("quit").clicked += Application.Quit;
        }

        /// <summary>
        /// Follows the session.
        /// </summary>
        private void Update()
        {
            bool offline = _session.Phase == SessionPhase.Offline && !_session.IsServer;
            if (offline != IsShown)
            {
                _name.value = PlayerIdentity.Name;
                _address.value = _session.LastAddress;
                SetShown(offline);
            }
            _problem.text = _session.Problem ?? "";
        }

        /// <summary>
        /// Saves the name and joins. With an empty name, the saved one is put back instead.
        /// </summary>
        private void Join_Clicked()
        {
            string clean = PlayerIdentity.Clean(_name.value);
            if (clean.Length == 0)
            {
                _name.value = PlayerIdentity.Name;
                return;
            }
            PlayerIdentity.Name = clean;
            _session.Join(_address.value);
        }
    }
}
