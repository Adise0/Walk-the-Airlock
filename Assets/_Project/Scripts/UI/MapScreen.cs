using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using WTA.Interaction;
using WTA.Player;
using WTA.Session;
using WTA.Ships;

namespace WTA.UI
{
    /// <summary>
    /// The ship map: both decks of the crew ship as a blueprint (<see cref="DeckPlan"/>) and a switch
    /// for the gravity of every zone. Opens when this player uses a <see cref="MapConsole"/>; F, Esc
    /// or its button closes it, and so does dying or drifting away from the console. The player
    /// stands still meanwhile, as in every menu.
    /// It asks <see cref="ShipGravity"/> to switch a zone and shows what comes back, so the switches
    /// always show the truth, whoever used them.
    /// Sits next to its UIDocument in the raid scene. It reads the keys in LateUpdate, after the
    /// pause menu, so the Esc that closes the map doesn't open that one.
    /// New in the slice.
    /// </summary>
    public class MapScreen : MenuScreen
    {
        /// <summary>
        /// USS class of the switch of a zone that is on.
        /// </summary>
        private const string OnClass = "zone--on";

        /// <summary>
        /// Switches the zones.
        /// </summary>
        [SerializeField]
        private ShipGravity _gravity;

        /// <summary>
        /// The switches, in the order of the ship's zones.
        /// </summary>
        private readonly List<Button> _switches = new();

        /// <summary>
        /// The drawn decks.
        /// </summary>
        private readonly List<DeckPlan> _decks = new();

        /// <summary>
        /// For the keys that close it.
        /// </summary>
        private WTAInput _input;

        /// <summary>
        /// The console it was opened at.
        /// </summary>
        private MapConsole _console;

        /// <summary>
        /// The F that opened it was let go, so the next one closes it.
        /// </summary>
        private bool _wasReleased;

        /// <summary>
        /// Finds the parts and listens for the console.
        /// </summary>
        protected override void Build()
        {
            _input = new WTAInput();
            _input.Gameplay.Interact.Enable();
            _input.Gameplay.Pause.Enable();
            _switches.Clear();
            _decks.Clear();
            Screen.Q<Button>("close").clicked += Close;
            PlayerSim.UsedLocally += PlayerSim_UsedLocally;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        protected override void OnDisable()
        {
            base.OnDisable();
            PlayerSim.UsedLocally -= PlayerSim_UsedLocally;
            MenuGate.IsEscapeTaken = false;
            _input.Gameplay.Disable();
            _input.Dispose();
        }

        /// <summary>
        /// Opens at the console that was used.
        /// </summary>
        private void PlayerSim_UsedLocally(IInteractable used)
        {
            if (used is not MapConsole console || IsShown)
                return;
            _console = console;
            if (_decks.Count == 0)
                Fill();
            _wasReleased = false;
            MenuGate.IsEscapeTaken = true;
            SetShown(true);
        }

        /// <summary>
        /// Closes it.
        /// </summary>
        private void Close()
        {
            MenuGate.IsEscapeTaken = false;
            SetShown(false);
        }

        /// <summary>
        /// Draws the decks and makes the switches, front of the ship first. Done once: the ship stays
        /// the same.
        /// </summary>
        private void Fill()
        {
            GravityZone[] zones = _gravity.Zones;
            AddDeck("deck-upper", 1, zones);
            AddDeck("deck-lower", 0, zones);
            VisualElement list = Screen.Q("zones");
            for (int i = 0; i < zones.Length; i++)
                _switches.Add(BuildSwitch(i, zones[i]));
            List<Button> sorted = new(_switches);
            sorted.Sort((a, b) => zones[_switches.IndexOf(b)].ShipBounds.center.z.CompareTo(zones[_switches.IndexOf(a)].ShipBounds.center.z));
            foreach (Button button in sorted)
                list.Add(button);
        }

        /// <summary>
        /// Draws one deck in its place.
        /// </summary>
        private void AddDeck(string place, int deck, GravityZone[] zones)
        {
            DeckPlan plan = new(_console.Ship, _console.Map, deck, zones);
            _decks.Add(plan);
            Screen.Q(place).Add(plan);
        }

        /// <summary>
        /// A switch for one zone: its name and whether it is on. Pointing at it shows the zone on the
        /// map.
        /// </summary>
        private Button BuildSwitch(int index, GravityZone zone)
        {
            Button button = new(() => _gravity.RequestSwitch(index, !zone.IsOn)) { text = "" };
            button.AddToClassList("button");
            button.AddToClassList("button--quiet");
            button.AddToClassList("zone");
            Label name = new(zone.DisplayName.ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
            Label state = new() { name = "state", pickingMode = PickingMode.Ignore };
            state.AddToClassList("zone__state");
            button.Add(name);
            button.Add(state);
            button.RegisterCallback<PointerEnterEvent>(_ => Highlight(zone));
            button.RegisterCallback<PointerLeaveEvent>(_ => Highlight(null));
            return button;
        }

        /// <summary>
        /// Points out a zone on the map, or none.
        /// </summary>
        private void Highlight(GravityZone zone)
        {
            foreach (DeckPlan deck in _decks)
                deck.Highlighted = zone;
        }

        /// <summary>
        /// Closes it if asked to or if the player can't stay, and else shows the ship as it is now.
        /// </summary>
        private void LateUpdate()
        {
            if (!IsShown)
                return;
            bool closes = _input.Gameplay.Pause.WasPressedThisFrame() || (_wasReleased && _input.Gameplay.Interact.WasPressedThisFrame());
            _wasReleased |= !_input.Gameplay.Interact.IsPressed();
            PlayerSim player = PlayerSim.Local;
            if (closes || player == null || PlayStop.IsStopped || !_console.IsAtConsole(player))
            {
                Close();
                return;
            }
            GravityZone[] zones = _gravity.Zones;
            for (int i = 0; i < zones.Length; i++)
            {
                _switches[i].EnableInClassList(OnClass, zones[i].IsOn);
                _switches[i].Q<Label>("state").text = zones[i].IsOn ? "ON" : "OFF";
            }
            foreach (DeckPlan deck in _decks)
                deck.MarkDirtyRepaint();
        }
    }
}
