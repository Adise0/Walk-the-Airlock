using System;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;
using WTA.Core;
using WTA.Hauler;
using WTA.Loot;
using WTA.Player;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The raid from start to end and back again, owned by the server and copied to every client,
    /// late joiners included.
    /// Start: the hauler starts moving and the raider starts its approach. The start tick goes into
    /// the ShipPairPath on every peer, so the path stays free of networking.
    /// End: someone sells. The server adds up the <see cref="RaidResult"/> and play stops for
    /// everyone (<see cref="PlayStop"/>).
    /// New raid: the server puts everything back where it was: ships, crates, guards, doors and
    /// the players. The scene stays loaded, so there is no loading screen and nobody reconnects.
    /// It does the same by itself when the last player leaves.
    /// A scene NetworkObject in the raid scene. The <see cref="HelmConsole"/> next to it starts and
    /// ends the raid; the results screen shows the result and asks for a new one.
    /// New in the slice: the PoC's ships moved from the first tick and nothing ended.
    /// </summary>
    public class RaidState : NetworkBehaviour
    {
        /// <summary>
        /// Seconds between asking for a new raid and play going on. Clients need it to hear where
        /// they respawn.
        /// </summary>
        private const float RestartSeconds = 0.5f;

        /// <summary>
        /// The path this starts.
        /// </summary>
        [SerializeField]
        private ShipPairPath _path;

        /// <summary>
        /// The crates, for a new raid.
        /// </summary>
        [SerializeField]
        private CrateSpawner _crates;

        /// <summary>
        /// The guards, for a new raid and for who killed how many.
        /// </summary>
        [SerializeField]
        private GuardSpawner _guards;

        /// <summary>
        /// The doors of both ships, for a new raid.
        /// </summary>
        [SerializeField]
        private ShipDoors[] _doors = Array.Empty<ShipDoors>();

        /// <summary>
        /// The tools, for a new raid.
        /// </summary>
        [SerializeField]
        private ToolSupply _tools;

        /// <summary>
        /// The crew ship's gravity, set back for a new raid.
        /// </summary>
        [SerializeField]
        private ShipGravity _gravity;

        /// <summary>
        /// Server tick at which the raid starts, or <see cref="ShipPairPath.NotStarted"/>.
        /// </summary>
        private readonly SyncVar<long> _raidStartTick = new(ShipPairPath.NotStarted);

        /// <summary>
        /// How the last raid ended. Set just before <see cref="_endTick"/>.
        /// </summary>
        private readonly SyncVar<RaidResult> _result = new();

        /// <summary>
        /// Server tick at which play stopped, or <see cref="PlayStop.Never"/>.
        /// </summary>
        private readonly SyncVar<long> _endTick = new(PlayStop.Never);

        /// <summary>
        /// Server: tick at which play goes on in the new raid, or <see cref="PlayStop.Never"/>.
        /// </summary>
        private long _resumeTick = PlayStop.Never;

        /// <summary>
        /// True once someone has started the raid (it may still be in its lead time).
        /// </summary>
        public bool IsRaidStarted => _raidStartTick.Value != ShipPairPath.NotStarted;

        /// <summary>
        /// True if the raid had been started before the tick being simulated. While a client
        /// replays older ticks this is false again, so the hold that started the raid replays as it
        /// was and doesn't run on into selling.
        /// </summary>
        public bool IsRaidStartedAtTick => IsRaidStarted && SimClock.SimTick > _raidStartTick.Value - LeadTicks;

        /// <summary>
        /// True between starting the raid and the ships moving.
        /// </summary>
        public bool IsRaidStarting => IsRaidStartedAtTick && SimClock.SimTick < _raidStartTick.Value;

        /// <summary>
        /// Ticks between starting the raid and the ships moving.
        /// </summary>
        private long LeadTicks => (long)Math.Ceiling(_path.Config.ApproachLeadSeconds / SimClock.TickDelta);

        /// <summary>
        /// True from selling until the next raid is ready.
        /// </summary>
        public bool IsOver => _endTick.Value != PlayStop.Never;

        /// <summary>
        /// Someone has picked up a crate in this raid.
        /// </summary>
        public bool IsAnyCrateTaken => _crates.IsAnyTaken;

        /// <summary>
        /// True once a door to the outside has been hacked, so the crew can get in.
        /// </summary>
        public bool IsAnyDoorHacked => Array.Exists(_doors, doors => doors.IsAnyHacked);

        /// <summary>
        /// How the raid ended, while <see cref="IsOver"/>.
        /// </summary>
        public RaidResult Result => _result.Value;

        /// <summary>
        /// Listens to the SyncVars, so every change reaches every peer.
        /// </summary>
        private void Awake()
        {
            _raidStartTick.OnChange += RaidStartTick_OnChange;
            _endTick.OnChange += EndTick_OnChange;
        }

        /// <summary>
        /// Stops listening to the SyncVars.
        /// </summary>
        private void OnDestroy()
        {
            _raidStartTick.OnChange -= RaidStartTick_OnChange;
            _endTick.OnChange -= EndTick_OnChange;
        }

        /// <summary>
        /// Starts watching the clock and who leaves.
        /// </summary>
        public override void OnStartServer()
        {
            TimeManager.OnTick += TimeManager_OnTick;
            ServerManager.OnRemoteConnectionState += ServerManager_OnRemoteConnectionState;
        }

        /// <summary>
        /// Stops watching.
        /// </summary>
        public override void OnStopServer()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
            ServerManager.OnRemoteConnectionState -= ServerManager_OnRemoteConnectionState;
        }

        /// <summary>
        /// Leaves nothing stopped behind for the next session.
        /// </summary>
        public override void OnStopNetwork()
        {
            PlayStop.Set(PlayStop.Never);
        }

        /// <summary>
        /// Starts the raid, once. The start tick is set the configured lead time ahead, so it
        /// reaches every client before the ships move.
        /// </summary>
        [Server]
        public void StartRaid()
        {
            if (IsRaidStarted || IsOver)
                return;
            _raidStartTick.Value = SimClock.SimTick + LeadTicks;
        }

        /// <summary>
        /// Ends the raid: adds up the result and stops play from this tick on.
        /// </summary>
        [Server]
        public void EndRaid(int sellerId)
        {
            if (!IsRaidStarted || IsOver)
                return;
            _result.Value = AddUp(sellerId);
            _endTick.Value = SimClock.SimTick;
        }

        /// <summary>
        /// Asks the server for a new raid. Anyone in the crew may, once the raid is over.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void RequestNewRaid()
        {
            if (IsOver && _resumeTick == PlayStop.Never)
                StartOver();
        }

        /// <summary>
        /// Server: puts everything back for a new raid. Players are placed at the resume tick, each
        /// at their own spawn point.
        /// </summary>
        private void StartOver()
        {
            if (!IsOver)
                _endTick.Value = SimClock.SimTick;
            _resumeTick = SimClock.SimTick + (long)Math.Ceiling(RestartSeconds / SimClock.TickDelta);
            _raidStartTick.Value = ShipPairPath.NotStarted;
            foreach (ShipDoors doors in _doors)
                doors.ResetServer();
            _gravity.ResetServer();
            _tools.ClearServer();
            _crates.RespawnAll();
            _guards.RespawnAll();
            for (int i = 0; i < PlayerSim.All.Count; i++)
                PlayerSim.All[i].RestartServer(i, _resumeTick);
        }

        /// <summary>
        /// Server: lets play go on once the new raid is ready.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (SimClock.SimTick < _resumeTick)
                return;
            _resumeTick = PlayStop.Never;
            _endTick.Value = PlayStop.Never;
        }

        /// <summary>
        /// Server: when the last player leaves, gets the ships ready for whoever comes next.
        /// </summary>
        private void ServerManager_OnRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped || _resumeTick != PlayStop.Never)
                return;
            foreach (NetworkConnection other in ServerManager.Clients.Values)
            {
                if (other != connection && other.IsAuthenticated)
                    return;
            }
            StartOver();
        }

        /// <summary>
        /// Server: the raid's result as things stand now.
        /// </summary>
        private RaidResult AddUp(int sellerId)
        {
            Crate.GetSecured(out int crates, out int value);
            RaidResult result = new()
            {
                SoldBy = "Someone",
                Crates = crates,
                Value = value,
                Seconds = Mathf.Max(0f, (float)((SimClock.SimTick - _raidStartTick.Value) * SimClock.TickDelta)),
                Crew = new CrewResult[PlayerSim.All.Count],
            };
            for (int i = 0; i < result.Crew.Length; i++)
            {
                PlayerSim player = PlayerSim.All[i];
                string playerName = CrewAuthenticator.NameOf(player.Owner);
                if (player.ObjectId == sellerId)
                    result.SoldBy = playerName;
                result.Crew[i] = new CrewResult
                {
                    Name = playerName,
                    Crates = CountSecuredBy(player.ObjectId),
                    Kills = _guards.GetKills(player.ObjectId),
                    Deaths = player.Deaths,
                    TimesLost = player.TimesLost,
                };
            }
            return result;
        }

        /// <summary>
        /// Server: how many of the secured crates a player put there.
        /// </summary>
        private static int CountSecuredBy(int playerId)
        {
            int count = 0;
            foreach (Crate crate in Crate.All)
            {
                if (crate.IsSecured && crate.SecuredBy == playerId)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// Hands the new start tick to the path. Runs on the server when it sets the value and on
        /// clients when the value arrives, including the initial value a late joiner receives.
        /// </summary>
        private void RaidStartTick_OnChange(long previous, long next, bool asServer)
        {
            _path.SetRaidStartTick(next);
        }

        /// <summary>
        /// Stops play from that tick on, or lets it go on. Runs on every peer, like the start.
        /// </summary>
        private void EndTick_OnChange(long previous, long next, bool asServer)
        {
            PlayStop.Set(next);
        }
    }
}
