using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Bodies;
using WTA.Core;
using WTA.Hauler;
using WTA.Interaction;
using WTA.Player;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// Every door of one ship: the server decides when each opens and closes, and the orders are
    /// synced to every client, late joiners included. One list for the whole ship, because ships
    /// exist before networking and a network object per door would be wasteful.
    /// Doors without a switch open when a player or a guard comes close and close behind them. Of the two
    /// doors of an airlock only one is ever open: someone waiting in the chamber goes first, else
    /// the doors take turns. Doors with a switch do what the <see cref="DoorSwitch"/> says. No door
    /// closes on someone or something; if anything gets in the way while it closes, it opens again.
    /// Doors to the outside stay shut until the raid starts, or the crew could float over to the
    /// hauler without flying there. Those with a <see cref="HackPanel"/> don't open for anyone
    /// outside until it is hacked; from inside they always do. How far each panel is, is synced
    /// here too.
    /// Sits next to <see cref="RaidState"/>, once per ship. The doors and switches themselves are in
    /// the ship prefabs.
    /// New in the slice.
    /// </summary>
    [RequireComponent(typeof(RaidState))]
    public class ShipDoors : NetworkBehaviour
    {
        /// <summary>
        /// First id given to switches and panels, far above any network object's id.
        /// </summary>
        private const int FirstSwitchId = 100000;

        /// <summary>
        /// Room for those ids per ship.
        /// </summary>
        private const int SwitchIdsPerShip = 1000;

        /// <summary>
        /// Seconds a door stays open after the last one at it has left.
        /// </summary>
        private const float LingerSeconds = 0.8f;

        /// <summary>
        /// The same for an airlock door, when someone waits at the other one.
        /// </summary>
        private const float AirlockLingerSeconds = 0.1f;

        /// <summary>
        /// Seconds an airlock door stays open for someone in front of it while others wait outside
        /// the other one.
        /// </summary>
        private const float TurnSeconds = 2f;

        /// <summary>
        /// Server: raised when someone hacks a panel, with their id and the panel.
        /// </summary>
        public static event Action<int, HackPanel> HackedServer;

        /// <summary>
        /// The ship.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// The last order of each door, in the order of <see cref="_doors"/>.
        /// </summary>
        private readonly SyncList<DoorMotion> _motions = new();

        /// <summary>
        /// How far each panel is, in the order of <see cref="_panels"/>.
        /// </summary>
        private readonly SyncList<HackStage> _stages = new();

        /// <summary>
        /// The doors, in the same order on every peer.
        /// </summary>
        private ShipDoor[] _doors;

        /// <summary>
        /// The switches, in the same order on every peer.
        /// </summary>
        private DoorSwitch[] _switches;

        /// <summary>
        /// The hack panels, in the same order on every peer.
        /// </summary>
        private HackPanel[] _panels;

        /// <summary>
        /// The panel of each door, or null.
        /// </summary>
        private HackPanel[] _doorPanels;

        /// <summary>
        /// Index of each door's airlock partner, or -1.
        /// </summary>
        private int[] _partners;

        /// <summary>
        /// Server: who is at each door this tick.
        /// </summary>
        private DoorPresence[] _presence;

        /// <summary>
        /// Server: ticks each open door has had nobody to stay open for.
        /// </summary>
        private int[] _idleTicks;

        /// <summary>
        /// Says whether the raid has started.
        /// </summary>
        private RaidState _raid;

        /// <inheritdoc cref="_ship"/>
        public ShipRoot Ship => _ship;

        /// <summary>
        /// True once any of the ship's panels has been hacked.
        /// </summary>
        public bool IsAnyHacked => Array.Exists(_panels, panel => panel.Stage == HackStage.Hacked);

        /// <summary>
        /// Finds the doors, switches and panels and listens to the orders.
        /// </summary>
        private void Awake()
        {
            _raid = GetComponent<RaidState>();
            _doors = _ship.GetComponentsInChildren<ShipDoor>(true);
            _switches = _ship.GetComponentsInChildren<DoorSwitch>(true);
            _panels = _ship.GetComponentsInChildren<HackPanel>(true);
            _doorPanels = Array.ConvertAll(_doors, door => Array.Find(_panels, panel => panel.Door == door));
            _partners = new int[_doors.Length];
            _presence = new DoorPresence[_doors.Length];
            _idleTicks = new int[_doors.Length];
            for (int i = 0; i < _doors.Length; i++)
                _partners[i] = _doors[i].Partner == null ? -1 : Array.IndexOf(_doors, _doors[i].Partner);
            for (int i = 0; i < _switches.Length; i++)
                _switches[i].Bind(this, FirstSwitchId + _ship.ShipId * SwitchIdsPerShip + i);
            for (int i = 0; i < _panels.Length; i++)
                _panels[i].Bind(this, FirstSwitchId + _ship.ShipId * SwitchIdsPerShip + _switches.Length + i);
            _motions.OnChange += Motions_OnChange;
            _stages.OnChange += Stages_OnChange;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            _motions.OnChange -= Motions_OnChange;
            _stages.OnChange -= Stages_OnChange;
        }

        /// <summary>
        /// Makes the switches and panels usable, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            foreach (DoorSwitch doorSwitch in _switches)
                InteractableRegistry.Register(doorSwitch);
            foreach (HackPanel panel in _panels)
                InteractableRegistry.Register(panel);
        }

        /// <summary>
        /// Makes them unusable again.
        /// </summary>
        public override void OnStopNetwork()
        {
            foreach (DoorSwitch doorSwitch in _switches)
                InteractableRegistry.Unregister(doorSwitch);
            foreach (HackPanel panel in _panels)
                InteractableRegistry.Unregister(panel);
        }

        /// <summary>
        /// Shuts every door, covers every panel and begins watching.
        /// </summary>
        public override void OnStartServer()
        {
            for (int i = 0; i < _doors.Length; i++)
                _motions.Add(default);
            for (int i = 0; i < _panels.Length; i++)
                _stages.Add(HackStage.Covered);
            TimeManager.OnTick += TimeManager_OnTick;
        }

        /// <summary>
        /// Stops watching.
        /// </summary>
        public override void OnStopServer()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
        }

        /// <summary>
        /// True if a door may not open yet: it leads outside and the raid hasn't started.
        /// </summary>
        public bool IsLocked(ShipDoor door)
        {
            return door.LeadsOutside && !_raid.IsRaidStarted;
        }

        /// <summary>
        /// Server: someone used a door's switch. Opens it, or closes it if nothing is in the way.
        /// </summary>
        public void UseServer(ShipDoor door)
        {
            if (!door.IsOpen && !IsLocked(door))
                Order(Array.IndexOf(_doors, door), true);
            else if (door.IsOpen && door.CanClose(SimClock.SimTick - 1))
                Order(Array.IndexOf(_doors, door), false);
        }

        /// <summary>
        /// Server: someone was done at a hack panel: the cover is off, the door is hacked, or, if it
        /// already was, its door is worked like with a switch. Hacking opens a door at once, unless
        /// it opens by itself.
        /// </summary>
        public void UsePanelServer(HackPanel panel, int userId)
        {
            int index = Array.IndexOf(_panels, panel);
            if (panel.Stage == HackStage.Covered)
            {
                _stages[index] = HackStage.Uncovered;
            }
            else if (panel.Stage == HackStage.Uncovered)
            {
                _stages[index] = HackStage.Hacked;
                if (!panel.Door.IsAutomatic && !panel.Door.IsOpen)
                    UseServer(panel.Door);
                HackedServer?.Invoke(userId, panel);
            }
            else if (!panel.Door.IsAutomatic)
            {
                UseServer(panel.Door);
            }
        }

        /// <summary>
        /// Server: shuts every door and covers every panel again, for a new raid.
        /// </summary>
        public void ResetServer()
        {
            for (int i = 0; i < _doors.Length; i++)
            {
                _idleTicks[i] = 0;
                _motions[i] = default;
            }
            for (int i = 0; i < _panels.Length; i++)
                _stages[i] = HackStage.Covered;
        }

        /// <summary>
        /// Server: sends a door the other way from where it is now.
        /// </summary>
        private void Order(int index, bool opens)
        {
            long tick = SimClock.SimTick;
            _idleTicks[index] = 0;
            _motions[index] = new DoorMotion { StartTick = tick, From = _doors[index].GetProgress(tick), Opens = opens };
        }

        /// <summary>
        /// Server: one tick. Looks who is where, then decides for each door.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (!SimClock.IsReady || !_ship.Pose.IsReady)
                return;
            SenseAll();
            for (int i = 0; i < _doors.Length; i++)
            {
                if (_doors[i].IsOpen)
                    StepOpen(i);
                else
                    StepClosed(i);
            }
        }

        /// <summary>
        /// Server: finds out who is at which automatic door. Bodies still hold the previous tick's
        /// result, so that tick's poses apply.
        /// </summary>
        private void SenseAll()
        {
            Array.Clear(_presence, 0, _presence.Length);
            foreach (PlayerSim player in PlayerSim.All)
            {
                if (player.Body != null && !player.IsOut)
                    SenseBody(player.Body, false);
            }
            foreach (Guard guard in Guard.All)
            {
                if (!guard.IsDead)
                    SenseBody(guard.Body, true);
            }
        }

        /// <summary>
        /// Server: finds out which automatic doors someone is at. Someone outside a door that still
        /// has to be hacked doesn't count, unless they are <paramref name="crew"/>.
        /// </summary>
        private void SenseBody(FrameBody body, bool crew)
        {
            if (body.Frame != _ship.ShipId && body.Frame != FrameMath.World)
                return;
            Vector3 position = body.Position;
            Quaternion rotation = Quaternion.identity;
            if (body.Frame == FrameMath.World)
                FrameMath.ToFrame(_ship.ShipId, SimClock.SimTick - 1, ref position, ref rotation);
            for (int i = 0; i < _doors.Length; i++)
            {
                if (!_doors[i].IsAutomatic || IsLocked(_doors[i]))
                    continue;
                DoorPresence presence = _doors[i].Sense(position);
                if (presence == DoorPresence.InFront && !crew && IsSealed(i))
                    continue;
                if (presence > _presence[i])
                    _presence[i] = presence;
            }
        }

        /// <summary>
        /// True if a door has a panel that hasn't been hacked yet. In front of an airlock's outer
        /// door is outside; inside is the chamber.
        /// </summary>
        private bool IsSealed(int index)
        {
            return _doorPanels[index] != null && _doorPanels[index].Stage != HackStage.Hacked;
        }

        /// <summary>
        /// Server: closes an open automatic door once nobody needs it, or once it is the other
        /// airlock door's turn.
        /// </summary>
        private void StepOpen(int index)
        {
            ShipDoor door = _doors[index];
            if (!door.IsAutomatic)
                return;
            bool yields = false;
            if (_partners[index] >= 0)
            {
                DoorPresence atPartner = _presence[_partners[index]];
                double openSeconds = (SimClock.SimTick - door.LastOrderTick) * SimClock.TickDelta;
                yields = atPartner == DoorPresence.InChamber || atPartner == DoorPresence.InFront && openSeconds >= TurnSeconds;
            }
            if (_presence[index] != DoorPresence.None && !yields)
            {
                _idleTicks[index] = 0;
                return;
            }
            _idleTicks[index]++;
            if (_idleTicks[index] * SimClock.TickDelta >= (yields ? AirlockLingerSeconds : LingerSeconds) && door.CanClose(SimClock.SimTick - 1))
                Order(index, false);
        }

        /// <summary>
        /// Server: opens a closed automatic door if someone is at it, and any closing door that has
        /// something in its way.
        /// </summary>
        private void StepClosed(int index)
        {
            ShipDoor door = _doors[index];
            bool closing = door.GetProgress(SimClock.SimTick - 1) > 0f;
            if (closing && !door.CanClose(SimClock.SimTick - 1))
                Order(index, true);
            else if (_presence[index] != DoorPresence.None && HasTurn(index))
                Order(index, true);
        }

        /// <summary>
        /// Server: true if a door may open as far as its airlock partner is concerned. The partner
        /// must be shut. If someone waits there too, the one in the chamber goes first, and else the
        /// door that wasn't used last.
        /// </summary>
        private bool HasTurn(int index)
        {
            int partner = _partners[index];
            if (partner < 0)
                return true;
            if (_doors[partner].IsOpen || _doors[partner].GetProgress(SimClock.SimTick) > 0f)
                return false;
            if (_presence[partner] == DoorPresence.None)
                return true;
            if (_presence[index] != _presence[partner])
                return _presence[index] == DoorPresence.InChamber;
            long own = _doors[index].LastOrderTick;
            long other = _doors[partner].LastOrderTick;
            return own < other || own == other && index < partner;
        }

        /// <summary>
        /// Passes an order on to its door. Runs on the server when it gives one and on clients when
        /// it arrives, including the orders a late joiner receives.
        /// </summary>
        private void Motions_OnChange(SyncListOperation operation, int index, DoorMotion previous, DoorMotion next, bool asServer)
        {
            if (operation == SyncListOperation.Add || operation == SyncListOperation.Set)
                _doors[index].SetMotion(next);
        }

        /// <summary>
        /// Passes a stage on to its panel, the same way.
        /// </summary>
        private void Stages_OnChange(SyncListOperation operation, int index, HackStage previous, HackStage next, bool asServer)
        {
            if (operation == SyncListOperation.Add || operation == SyncListOperation.Set)
                _panels[index].SetStage(next);
        }
    }
}
