using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Core;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The raid's shared state, owned by the server and copied to every client, late joiners
    /// included. For now that's only when the raid starts (the hauler starts moving and the raider
    /// starts its approach); "raid ended" will live here too (M8). It pushes the start into the
    /// ShipPairPath on every peer, so the path stays free of networking.
    /// A scene NetworkObject in the raid scene. The ship's start console (M5) calls
    /// <see cref="StartRaid"/> on the server. Until then the temporary DevApproachKey calls
    /// <see cref="RequestStartRaid"/> from a client.
    /// New in the slice: the PoC's ships moved from the first tick.
    /// </summary>
    public class RaidState : NetworkBehaviour
    {
        /// <summary>
        /// The path this starts.
        /// </summary>
        [SerializeField]
        private ShipPairPath _path;

        /// <summary>
        /// Server tick at which the raid starts, or <see cref="ShipPairPath.NotStarted"/>.
        /// </summary>
        private readonly SyncVar<long> _raidStartTick = new(ShipPairPath.NotStarted);

        /// <summary>
        /// True once someone has started the raid (it may still be in its lead time).
        /// </summary>
        public bool IsRaidStarted => _raidStartTick.Value != ShipPairPath.NotStarted;

        /// <summary>
        /// Listens to the SyncVar, so every change reaches the path on every peer.
        /// </summary>
        private void Awake()
        {
            _raidStartTick.OnChange += RaidStartTick_OnChange;
        }

        /// <summary>
        /// Stops listening to the SyncVar.
        /// </summary>
        private void OnDestroy()
        {
            _raidStartTick.OnChange -= RaidStartTick_OnChange;
        }

        /// <summary>
        /// Starts the raid, once. The start tick is set the configured lead time ahead, so it
        /// reaches every client before the ships move.
        /// </summary>
        [Server]
        public void StartRaid()
        {
            if (IsRaidStarted)
                return;
            long leadTicks = (long)Math.Ceiling(_path.Config.ApproachLeadSeconds / SimClock.TickDelta);
            _raidStartTick.Value = SimClock.SimTick + leadTicks;
        }

        /// <summary>
        /// Asks the server to start the raid. Any client may ask.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void RequestStartRaid()
        {
            StartRaid();
        }

        /// <summary>
        /// Hands the new start tick to the path. Runs on the server when it sets the value and on
        /// clients when the value arrives, including the initial value a late joiner receives.
        /// </summary>
        private void RaidStartTick_OnChange(long previous, long next, bool asServer)
        {
            _path.SetRaidStartTick(next);
        }
    }
}
