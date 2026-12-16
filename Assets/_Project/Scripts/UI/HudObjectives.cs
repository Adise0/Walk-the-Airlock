using UnityEngine.UIElements;
using WTA.Interaction;
using WTA.Loot;
using WTA.Player;
using WTA.Session;
using WTA.Ships;

namespace WTA.UI
{
    /// <summary>
    /// What the player should do next, in the objectives block at the top left: start the raid, get
    /// the tools, hack a way into the hauler, then grab a crate, bring it over and secure it, again and again. Once a crate is secured, selling
    /// and ending the raid shows as a second objective.
    /// The first line is this player's own: it follows what they carry and where they are. It is
    /// worked out from the raid, the crates and the player each frame, so there is nothing to send
    /// and late joiners see the right one.
    /// Part of the <see cref="Hud"/>; plain C#. To reword an objective, change it here.
    /// New in the slice.
    /// </summary>
    public sealed class HudObjectives
    {
        /// <summary>
        /// Before the raid.
        /// </summary>
        private const string Start = "START THE RAID AT THE HELM CONSOLE";

        /// <summary>
        /// While the hauler is shut and the crew is missing a tool.
        /// </summary>
        private const string Tools = "TAKE A WRENCH AND A HACK KIT FROM YOUR LOCKER ROOM";

        /// <summary>
        /// The same, when only the wrench is missing.
        /// </summary>
        private const string Wrench = "TAKE A WRENCH FROM YOUR LOCKER ROOM";

        /// <summary>
        /// The same, when only the hack kit is missing.
        /// </summary>
        private const string HackKit = "TAKE A HACK KIT FROM YOUR LOCKER ROOM";

        /// <summary>
        /// While the hauler is shut and the crew has both tools.
        /// </summary>
        private const string Hack = "HACK A DOOR ON THE HAULER";

        /// <summary>
        /// With empty hands, while there are crates to take.
        /// </summary>
        private const string Grab = "GRAB A CRATE FROM THE HAULER";

        /// <summary>
        /// With a crate in hand, away from the crew ship.
        /// </summary>
        private const string Bring = "BRING THE CRATE TO YOUR SHIP";

        /// <summary>
        /// With a crate in hand, on the crew ship.
        /// </summary>
        private const string Secure = "SECURE THE CRATE TO YOUR SHIP";

        /// <summary>
        /// With empty hands, while a crate lies loose on the crew ship.
        /// </summary>
        private const string SecureLoose = "SECURE THE LOOSE CRATE ON YOUR SHIP";

        /// <summary>
        /// With empty hands, when the only crates left are in someone else's.
        /// </summary>
        private const string Cover = "COVER YOUR CREW";

        /// <summary>
        /// Once there is something to sell, or nothing left to take.
        /// </summary>
        private const string End = "END THE RAID AT THE HELM CONSOLE";

        /// <summary>
        /// The raid.
        /// </summary>
        private readonly RaidState _raid;

        /// <summary>
        /// The first line: what to do now.
        /// </summary>
        private readonly Label _current;

        /// <summary>
        /// The second line: ending the raid.
        /// </summary>
        private readonly Label _end;

        /// <summary>
        /// The tools the crew has to take now, or none if the objective is something else.
        /// </summary>
        public ToolKind MissingTools { get; private set; }

        /// <summary>
        /// True while the crew has to hack a door, until the first one is open.
        /// </summary>
        public bool IsHacking { get; private set; }

        /// <summary>
        /// True while the crew has to grab its first crate.
        /// </summary>
        public bool IsGrabbingFirst { get; private set; }

        /// <summary>
        /// Finds the lines in the layout.
        /// </summary>
        public HudObjectives(VisualElement root, RaidState raid)
        {
            _raid = raid;
            _current = root.Q<Label>("objective");
            _end = root.Q<Label>("objective-end");
            _end.text = End;
        }

        /// <summary>
        /// Shows this player's objectives now.
        /// </summary>
        public void Show(PlayerSim player)
        {
            MissingTools = ToolKind.None;
            IsHacking = false;
            IsGrabbingFirst = false;
            string current = _raid.IsRaidStarted ? GetCurrent(player) : Start;
            Crate.GetSecured(out int secured, out _);
            Hud.SetVisible(_current, current != null);
            Hud.SetVisible(_end, _raid.IsRaidStarted && (secured > 0 || current == null));
            if (current != null)
                _current.text = current;
        }

        /// <summary>
        /// What to do with the crates, or null if none are left to bring in.
        /// </summary>
        private string GetCurrent(PlayerSim player)
        {
            if (player.IsCarrying)
                return IsCrewShip(player.Body.Ship) ? Secure : Bring;
            bool anyToGrab = false;
            bool anyCarried = false;
            foreach (Crate crate in Crate.All)
            {
                if (crate.IsSecured)
                    continue;
                if (crate.IsCarried)
                    anyCarried = true;
                else if (IsCrewShip(crate.Body.Ship))
                    return SecureLoose;
                else
                    anyToGrab = true;
            }
            if (anyToGrab && !_raid.IsAnyDoorHacked)
            {
                MissingTools = FindMissingTools();
                IsHacking = MissingTools == ToolKind.None;
                return MissingTools switch
                {
                    ToolKind.None => Hack,
                    ToolKind.Wrench => Wrench,
                    ToolKind.HackKit => HackKit,
                    _ => Tools,
                };
            }
            IsGrabbingFirst = anyToGrab && !_raid.IsAnyCrateTaken;
            return anyToGrab ? Grab : anyCarried ? Cover : null;
        }

        /// <summary>
        /// The tools nobody in the crew has on them.
        /// </summary>
        private static ToolKind FindMissingTools()
        {
            ToolKind kinds = ToolKind.None;
            foreach (PlayerSim player in PlayerSim.All)
                kinds |= player.Tools.GetKinds();
            return (ToolKind.Wrench | ToolKind.HackKit) & ~kinds;
        }

        /// <summary>
        /// True for the ship the crew came with; false for the hauler and in open space.
        /// </summary>
        private static bool IsCrewShip(ShipRoot ship)
        {
            return ship != null && ship.Role == ShipRole.Raider;
        }
    }
}
