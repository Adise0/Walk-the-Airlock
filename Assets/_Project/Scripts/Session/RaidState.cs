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
    /// included. For now that's only when the raider's approach starts; "raid ended" will live
    /// here too (M8). It pushes the approach start into the ShipPairPath on every peer, so the
    /// path stays free of networking.
    /// A scene NetworkObject in the raid scene. The ship's start console (M5) calls
    /// <see cref="StartApproach"/> on the server. Until then the temporary DevApproachKey calls
    /// <see cref="RequestStartApproach"/> from a client.
    /// New in the slice: the PoC's ships moved from the first tick.
    /// </summary>
    public class RaidState : NetworkBehaviour
    {
        /// <summary>
        /// The path whose approach this starts.
        /// </summary>
        [SerializeField]
        private ShipPairPath _path;

        /// <summary>
        /// Server tick at which the approach starts, or <see cref="ShipPairPath.NotStarted"/>.
        /// </summary>
        private readonly SyncVar<long> _approachStartTick = new(ShipPairPath.NotStarted);

        /// <summary>
        /// True once someone has started the approach (it may still be in its lead time).
        /// </summary>
        public bool IsApproachStarted => _approachStartTick.Value != ShipPairPath.NotStarted;

        /// <summary>
        /// Listens to the SyncVar, so every change reaches the path on every peer.
        /// </summary>
        private void Awake()
        {
            _approachStartTick.OnChange += ApproachStartTick_OnChange;
        }

        /// <summary>
        /// Stops listening to the SyncVar.
        /// </summary>
        private void OnDestroy()
        {
            _approachStartTick.OnChange -= ApproachStartTick_OnChange;
        }

        /// <summary>
        /// Starts the approach, once per raid. The start tick is set the configured lead time
        /// ahead, so it reaches every client before the raider moves.
        /// </summary>
        [Server]
        public void StartApproach()
        {
            if (IsApproachStarted)
                return;
            long leadTicks = (long)Math.Ceiling(_path.Config.ApproachLeadSeconds / SimClock.TickDelta);
            _approachStartTick.Value = SimClock.SimTick + leadTicks;
        }

        /// <summary>
        /// Asks the server to start the approach. Any client may ask.
        /// </summary>
        [ServerRpc(RequireOwnership = false)]
        public void RequestStartApproach()
        {
            StartApproach();
        }

        /// <summary>
        /// Hands the new start tick to the path. Runs on the server when it sets the value and on
        /// clients when the value arrives, including the initial value a late joiner receives.
        /// </summary>
        private void ApproachStartTick_OnChange(long previous, long next, bool asServer)
        {
            _path.SetApproachStartTick(next);
        }
    }
}
