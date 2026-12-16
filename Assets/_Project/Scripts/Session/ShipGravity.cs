using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Core;
using WTA.Interaction;
using WTA.Player;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// Switches the gravity zones of the crew ship. Players ask for it from the ship map; the server
    /// checks that they are at a <see cref="MapConsole"/>, switches the zone and tells the crew.
    /// The switchings are synced with their tick, late joiners included, so movement predicts and
    /// replays with the right gravity. Crates and tools feel it by themselves.
    /// Sits next to <see cref="RaidState"/>, which sets everything back for a new raid. One list for
    /// the whole ship, because ships exist before networking.
    /// New in the slice.
    /// </summary>
    [RequireComponent(typeof(RaidFeed))]
    public class ShipGravity : NetworkBehaviour
    {
        /// <summary>
        /// First id given to map consoles, far above any network object's id and apart from the
        /// doors' and lockers'.
        /// </summary>
        private const int FirstConsoleId = 300000;

        /// <summary>
        /// The ship.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// The last switching of each zone, in the order of <see cref="_zones"/>.
        /// </summary>
        private readonly SyncList<GravityOrder> _orders = new();

        /// <summary>
        /// The ship's zones.
        /// </summary>
        private GravityZone[] _zones;

        /// <summary>
        /// The ship's map consoles.
        /// </summary>
        private MapConsole[] _consoles;

        /// <summary>
        /// Tells the crew who switched what.
        /// </summary>
        private RaidFeed _feed;

        /// <inheritdoc cref="_zones"/>
        public GravityZone[] Zones => _zones;

        /// <summary>
        /// Finds the zones and consoles.
        /// </summary>
        private void Awake()
        {
            _feed = GetComponent<RaidFeed>();
            _zones = _ship.GetComponentsInChildren<GravityZone>(true);
            _consoles = _ship.GetComponentsInChildren<MapConsole>(true);
            for (int i = 0; i < _consoles.Length; i++)
                _consoles[i].Bind(_ship, FirstConsoleId + i);
            _orders.OnChange += Orders_OnChange;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            _orders.OnChange -= Orders_OnChange;
        }

        /// <summary>
        /// Makes the consoles usable, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            foreach (MapConsole console in _consoles)
                InteractableRegistry.Register(console);
        }

        /// <summary>
        /// Stops them being usable.
        /// </summary>
        public override void OnStopNetwork()
        {
            foreach (MapConsole console in _consoles)
                InteractableRegistry.Unregister(console);
        }

        /// <summary>
        /// Fills the list with the zones as set up.
        /// </summary>
        public override void OnStartServer()
        {
            foreach (GravityZone zone in _zones)
                _orders.Add(new GravityOrder { IsOn = zone.StartsOn });
        }

        /// <summary>
        /// Client: asks to switch a zone, by its index in <see cref="Zones"/>. The server ignores
        /// anyone who isn't at a console, and everyone once the raid is over.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void RequestSwitch(int index, bool on, NetworkConnection sender = null)
        {
            if (index < 0 || index >= _zones.Length || _orders[index].IsOn == on || PlayStop.IsStopped || !IsAtConsole(sender))
                return;
            Switch(index, on);
            _feed.Announce($"{CrewAuthenticator.NameOf(sender)} turned {(on ? "on" : "off")} the gravity in the {_zones[index].DisplayName}");
        }

        /// <summary>
        /// Server: sets every zone back for a new raid.
        /// </summary>
        public void ResetServer()
        {
            for (int i = 0; i < _zones.Length; i++)
                Switch(i, _zones[i].StartsOn);
        }

        /// <summary>
        /// Server: switches a zone from this tick on.
        /// </summary>
        private void Switch(int index, bool on)
        {
            _orders[index] = new GravityOrder { StartTick = SimClock.SimTick, IsOn = on };
        }

        /// <summary>
        /// Server: true if this client's player is at one of the consoles.
        /// </summary>
        private bool IsAtConsole(NetworkConnection sender)
        {
            foreach (PlayerSim player in PlayerSim.All)
            {
                if (player.Owner != sender)
                    continue;
                foreach (MapConsole console in _consoles)
                {
                    if (console.IsAtConsole(player))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Passes a switching on to its zone. Runs for late joiners too.
        /// </summary>
        private void Orders_OnChange(SyncListOperation operation, int index, GravityOrder previous, GravityOrder next, bool asServer)
        {
            if (operation == SyncListOperation.Add || operation == SyncListOperation.Set)
                _zones[index].SetOrder(next);
        }
    }
}
