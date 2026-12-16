using System;
using UnityEngine;
using UnityEngine.UIElements;
using WTA.Session;

namespace WTA.UI
{
    /// <summary>
    /// The results screen: shown to everyone from the moment someone sells until the next raid is
    /// ready. It shows what was sold and each player's part in it, and anyone can ask for a new
    /// raid or leave to the main menu.
    /// It only reads <see cref="RaidState"/> and calls its request; layout and style are in
    /// Results.uxml and the .uss files next to it.
    /// Sits next to its UIDocument in the raid scene. On a dedicated server it stays hidden.
    /// New in the slice.
    /// </summary>
    public class ResultsScreen : MenuScreen
    {
        /// <summary>
        /// The raid whose result is shown.
        /// </summary>
        [SerializeField]
        private RaidState _raid;

        /// <summary>
        /// Holds one row for each player.
        /// </summary>
        private VisualElement _crew;

        /// <summary>
        /// Asks for a new raid.
        /// </summary>
        private Button _newRaid;

        /// <inheritdoc/>
        protected override void Build()
        {
            _crew = Screen.Q("crew");
            _newRaid = Screen.Q<Button>("new-raid");
            _newRaid.clicked += NewRaid_Clicked;
            Screen.Q<Button>("leave").clicked += Leave_Clicked;
        }

        /// <summary>
        /// Follows the raid.
        /// </summary>
        private void Update()
        {
            bool over = _raid.IsClientStarted && _raid.IsOver;
            if (over == IsShown)
                return;
            if (over)
                Fill(_raid.Result);
            _newRaid.SetEnabled(true);
            SetShown(over);
        }

        /// <summary>
        /// Writes a result into the screen.
        /// </summary>
        private void Fill(in RaidResult result)
        {
            TimeSpan time = TimeSpan.FromSeconds(result.Seconds);
            Label seller = Screen.Q<Label>("seller");
            seller.enableRichText = false;
            seller.text = result.Crates > 0 ? $"SOLD BY {result.SoldBy.ToUpperInvariant()}" : $"{result.SoldBy.ToUpperInvariant()} CALLED IT OFF WITH NOTHING TO SELL";
            Screen.Q<Label>("crates").text = result.Crates.ToString();
            Screen.Q<Label>("value").text = result.Value.ToString();
            Screen.Q<Label>("time").text = $"{(int)time.TotalMinutes}:{time.Seconds:00}";
            _crew.Clear();
            foreach (CrewResult player in result.Crew ?? Array.Empty<CrewResult>())
                _crew.Add(BuildRow(player));
        }

        /// <summary>
        /// One player's row.
        /// </summary>
        private static VisualElement BuildRow(in CrewResult player)
        {
            VisualElement row = new();
            row.AddToClassList("row");
            row.Add(BuildCell(player.Name, "row__name"));
            row.Add(BuildCell(player.Crates.ToString(), "row__cell"));
            row.Add(BuildCell(player.Kills.ToString(), "row__cell"));
            row.Add(BuildCell(player.Deaths.ToString(), "row__cell"));
            row.Add(BuildCell(player.TimesLost.ToString(), "row__cell"));
            return row;
        }

        /// <summary>
        /// One cell of a row. Names are shown as typed, not read as formatting.
        /// </summary>
        private static Label BuildCell(string text, string style)
        {
            Label cell = new(text) { enableRichText = false };
            cell.AddToClassList(style);
            return cell;
        }

        /// <summary>
        /// Asks the server for a new raid. The button waits for the answer.
        /// </summary>
        private void NewRaid_Clicked()
        {
            _newRaid.SetEnabled(false);
            _raid.RequestNewRaid();
        }

        /// <summary>
        /// Leaves to the main menu. The rest of the crew stays. The session isn't in this scene, so
        /// it is found through the network manager it sits on.
        /// </summary>
        private void Leave_Clicked()
        {
            _raid.NetworkManager.GetComponent<ClientSession>().Leave();
        }
    }
}
