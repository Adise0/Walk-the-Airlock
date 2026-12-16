using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using WTA.Player;
using WTA.Session;

namespace WTA.UI
{
    /// <summary>
    /// Everything on screen while playing, for the player at this computer. It decides what is
    /// visible and runs the parts: <see cref="HudPrompt"/>, <see cref="HudStatus"/>,
    /// <see cref="HudMarkers"/>, <see cref="HudDots"/>, <see cref="HudObjectives"/> and
    /// <see cref="HudMessages"/>. All of it
    /// is hidden while a menu is open or the results are up. While the player is dead or lost, a
    /// dark screen with the time left replaces the rest, except for the objectives and messages.
    /// It only reads the simulation. Layout, style and icons are in Hud.uxml, Hud.uss and the Icons
    /// folder.
    /// Sits next to its UIDocument in the raid scene. Runs after the camera has been placed for the
    /// frame, so markers don't lag.
    /// Replaces the temporary OnGUI prompt, hotbar and health displays.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(1000)]
    public class Hud : MonoBehaviour
    {
        /// <summary>
        /// For the distance at which a player gets lost.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// Where the messages come from.
        /// </summary>
        [SerializeField]
        private RaidFeed _feed;

        /// <summary>
        /// Says how far the raid is, for the objectives.
        /// </summary>
        [SerializeField]
        private RaidState _raid;

        /// <summary>
        /// The whole display.
        /// </summary>
        private VisualElement _root;

        /// <summary>
        /// What shows while in play.
        /// </summary>
        private VisualElement _play;

        /// <summary>
        /// What shows while dead or lost.
        /// </summary>
        private VisualElement _out;

        /// <summary>
        /// Says whether the player died or got lost.
        /// </summary>
        private Label _outTitle;

        /// <summary>
        /// Time until the respawn.
        /// </summary>
        private Label _outTime;

        /// <summary>
        /// Crosshair and prompts.
        /// </summary>
        private HudPrompt _prompt;

        /// <summary>
        /// Health, hotbar, boots and cargo.
        /// </summary>
        private HudStatus _status;

        /// <summary>
        /// Markers on the ships, lockers, hack panels and crates.
        /// </summary>
        private HudMarkers _markers;

        /// <summary>
        /// Dots on consoles nearby.
        /// </summary>
        private HudDots _dots;

        /// <summary>
        /// What to do next.
        /// </summary>
        private HudObjectives _objectives;

        /// <summary>
        /// Messages to the crew.
        /// </summary>
        private HudMessages _messages;

        /// <summary>
        /// The player shown.
        /// </summary>
        private PlayerSim _player;

        /// <summary>
        /// What that player looks at.
        /// </summary>
        private PlayerTargeting _targeting;

        /// <summary>
        /// Finds the parts in the layout.
        /// </summary>
        private void OnEnable()
        {
            _root = GetComponent<UIDocument>().rootVisualElement.Q("hud");
            _play = _root.Q("play");
            _out = _root.Q("out");
            _outTitle = _root.Q<Label>("out-title");
            _outTime = _root.Q<Label>("out-time");
            _prompt = new HudPrompt(_root);
            _status = new HudStatus(_root);
            _markers = new HudMarkers(_root, _tuning.LostDistance);
            _dots = new HudDots(_root);
            _objectives = new HudObjectives(_root, _raid);
            _messages = new HudMessages(_root.Q("messages"));
            _feed.Received += _messages.Add;
            SetVisible(_root, false);
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDisable()
        {
            _feed.Received -= _messages.Add;
        }

        /// <summary>
        /// Shows what is true this frame.
        /// </summary>
        private void LateUpdate()
        {
            _messages.Step(Time.deltaTime);
            if (_player != PlayerSim.Local)
            {
                _player = PlayerSim.Local;
                _targeting = _player == null ? null : _player.GetComponent<PlayerTargeting>();
            }
            bool visible = _player != null && _player.Body != null && SimClock.IsReady && !MenuGate.IsOpen && !PlayStop.IsStopped;
            SetVisible(_root, visible);
            if (!visible)
                return;
            SetVisible(_play, !_player.IsOut);
            SetVisible(_out, _player.IsOut);
            _status.Show(_player, Time.deltaTime);
            _objectives.Show(_player);
            if (_player.IsOut)
            {
                ShowOut();
                return;
            }
            _prompt.Show(_player, _targeting.Target);
            _markers.Show(_player, _objectives);
            _dots.Show(_player, _targeting.Target);
        }

        /// <summary>
        /// Shows why the player is out and for how long.
        /// </summary>
        private void ShowOut()
        {
            double seconds = (_player.RespawnAtTick - SimClock.SimTick) * SimClock.TickDelta;
            _outTitle.text = _player.IsDead ? "YOU DIED" : "YOU DRIFTED INTO THE VOID";
            _outTime.text = $"BACK IN {Mathf.Max(0f, (float)seconds):F1} S";
        }

        /// <summary>
        /// Shows or hides an element.
        /// </summary>
        public static void SetVisible(VisualElement element, bool visible)
        {
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
