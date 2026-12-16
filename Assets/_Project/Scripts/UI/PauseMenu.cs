using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using WTA.Player;
using WTA.Session;

namespace WTA.UI
{
    /// <summary>
    /// The menu on Esc while aboard: Resume, Settings, Controls and Leave. The game goes on
    /// behind it; the player just stands still. Esc also closes the settings or the controls list
    /// first, then this.
    /// Lives under the NetworkManager object with the other menus.
    /// New in the slice.
    /// </summary>
    public class PauseMenu : MenuScreen
    {
        /// <summary>
        /// The session to leave.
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
        /// For the Esc key only.
        /// </summary>
        private WTAInput _input;

        /// <inheritdoc/>
        protected override void Build()
        {
            _input = new WTAInput();
            _input.Gameplay.Pause.Enable();
            Screen.Q<Button>("resume").clicked += () => SetShown(false);
            Screen.Q<Button>("settings").clicked += _settings.Open;
            Screen.Q<Button>("controls").clicked += _controls.Open;
            Screen.Q<Button>("leave").clicked += _session.Leave;
        }

        /// <inheritdoc/>
        protected override void OnDisable()
        {
            base.OnDisable();
            _input.Gameplay.Pause.Disable();
            _input.Dispose();
        }

        /// <summary>
        /// Opens and closes on Esc, and closes when the session ends.
        /// </summary>
        private void Update()
        {
            if (_session.Phase != SessionPhase.Playing)
            {
                if (!IsShown)
                    return;
                _controls.Close();
                _settings.Close();
                SetShown(false);
                return;
            }
            if (!_input.Gameplay.Pause.WasPressedThisFrame() || (!IsShown && MenuGate.IsEscapeTaken))
                return;
            if (_controls.IsShown)
                _controls.Close();
            else if (_settings.IsShown)
                _settings.Close();
            else
                SetShown(!IsShown);
        }
    }
}
