using System;
using FishNet.Managing;
using FishNet.Managing.Predicting;
using FishNet.Managing.Timing;
using FishNet.Transporting;

namespace WTA.Core
{
    /// <summary>
    /// One tick number for everyone: the server's. Clients count their own ticks, run ahead of the
    /// server, and replay old ticks when the server corrects them; this translates "the tick being
    /// simulated right now" into the server's numbering, so anything driven by time (ship poses,
    /// the breach opening) comes out the same on every peer, during replays too.
    /// Rule: simulation code (replicate methods, physics hooks, AI ticks) reads only
    /// <see cref="SimTick"/>; drawing code (LateUpdate) reads only <see cref="RenderTick"/>.
    /// Nothing uses Time.time for gameplay.
    /// Initialized by SessionBootstrap; read by everything that simulates or draws.
    /// Replaces the PoC's ShipClock (same offset logic) and adds <see cref="IsReady"/>.
    /// </summary>
    public static class SimClock
    {
        /// <summary>
        /// How far behind the newest simulated tick drawing happens. Two ticks back means drawing
        /// always falls between two ticks that are already simulated, never ahead of them.
        /// </summary>
        private const double RenderDelayTicks = 2d;

        /// <summary>
        /// The session's NetworkManager, or null before <see cref="Initialize"/>.
        /// </summary>
        private static NetworkManager _networkManager;

        /// <summary>
        /// The PredictionManager on the NetworkManager's object. FishNet's own property for it is
        /// internal.
        /// </summary>
        private static PredictionManager _predictionManager;

        /// <summary>
        /// Server tick minus client tick, learned exactly at the latest reconcile.
        /// </summary>
        private static long _reconciledOffset;

        /// <summary>
        /// True once a reconcile has given the exact offset in this connection.
        /// </summary>
        private static bool _hasReconciledOffset;

        /// <summary>
        /// True once ticks mean something on this peer: the server is running, or the client has
        /// synced FishNet's estimate of the server tick. The offset is then estimated until the
        /// first reconcile replaces it with the exact value (<see cref="HasExactOffset"/>).
        /// ASSUMPTION: the spec waits for the first reconcile, but reconciles only happen once a
        /// predicted object exists, so clients would never be ready before players spawn.
        /// </summary>
        public static bool IsReady
        {
            get
            {
                if (_networkManager == null)
                    return false;
                if (_networkManager.IsServerStarted)
                    return true;
                return _networkManager.IsClientStarted && _networkManager.TimeManager.Tick != TimeManager.UNSET_TICK;
            }
        }

        /// <summary>
        /// True on a peer that runs the server and no client (the dedicated server, or the editor
        /// acting as one).
        /// </summary>
        public static bool IsServerOnly => _networkManager != null && _networkManager.IsServerStarted && !_networkManager.IsClientStarted;

        /// <summary>
        /// True if <see cref="Offset"/> comes from a reconcile rather than an estimate. Always
        /// true on the server, where the offset is zero by definition.
        /// </summary>
        public static bool HasExactOffset => _networkManager != null && (_networkManager.IsServerStarted || _hasReconciledOffset);

        /// <summary>
        /// Server tick minus this peer's local tick. Zero on the server. On a client, exact once a
        /// reconcile arrived, until then FishNet's estimate of the server tick minus the local tick.
        /// </summary>
        public static long Offset
        {
            get
            {
                if (_networkManager.IsServerStarted)
                    return 0;
                if (_hasReconciledOffset)
                    return _reconciledOffset;
                TimeManager time = _networkManager.TimeManager;
                return (long)time.Tick - time.LocalTick;
            }
        }

        /// <summary>
        /// The server-aligned tick being simulated now: during a client replay the replayed tick,
        /// while a reconciled state is applied that state's tick, otherwise the current tick.
        /// State after this tick's physics step belongs to this tick.
        /// </summary>
        public static long SimTick => LocalSimTick + Offset;

        /// <summary>
        /// The fractional server-aligned tick to draw at, <see cref="RenderDelayTicks"/> behind the
        /// newest tick and advancing smoothly every frame.
        /// </summary>
        public static double RenderTick
        {
            get
            {
                TimeManager time = _networkManager.TimeManager;
                return time.LocalTick - RenderDelayTicks + time.GetTickPercentAsDouble() + Offset;
            }
        }

        /// <summary>
        /// Seconds per tick (1/30 at the configured tick rate).
        /// </summary>
        public static double TickDelta => _networkManager.TimeManager.TickDelta;

        /// <summary>
        /// How far this frame is between the last tick and the next, from 0 to 1. Drawing code
        /// uses it to blend between the last two tick results.
        /// </summary>
        public static float TickFraction => (float)_networkManager.TimeManager.GetTickPercentAsDouble();

        /// <summary>
        /// True while a client is replaying old ticks after a correction from the server.
        /// Always false on the server.
        /// </summary>
        public static bool IsReplaying => _predictionManager != null && _predictionManager.IsReconciling;

        /// <summary>
        /// Raised just before the main scene's physics step for a tick, replays included, with
        /// the step length in seconds. <see cref="SimTick"/> is the tick being stepped.
        /// Forwards FishNet's TimeManager.OnPrePhysicsSimulation, so ship code never touches
        /// FishNet directly.
        /// </summary>
        public static event Action<float> BeforePhysicsStep;

        /// <summary>
        /// Raised just after the main scene's physics step for a tick, replays included, with the
        /// step length in seconds. Forwards FishNet's TimeManager.OnPostPhysicsSimulation.
        /// </summary>
        public static event Action<float> AfterPhysicsStep;

        /// <summary>
        /// The local tick being simulated now, in this peer's own numbering.
        /// </summary>
        private static uint LocalSimTick
        {
            get
            {
                if (_predictionManager.IsReconciling)
                    return _predictionManager.ClientReplayTick != TimeManager.UNSET_TICK
                        ? _predictionManager.ClientReplayTick
                        : _predictionManager.ClientStateTick;
                return _networkManager.TimeManager.LocalTick;
            }
        }

        /// <summary>
        /// Binds the clock to a NetworkManager and starts learning the offset from its reconciles.
        /// Safe to call again: the same manager is ignored, a new one replaces the old.
        /// </summary>
        public static void Initialize(NetworkManager networkManager)
        {
            if (_networkManager == networkManager)
                return;

            Unbind();
            _networkManager = networkManager;
            _predictionManager = networkManager.GetComponent<PredictionManager>();
            _hasReconciledOffset = false;
            _predictionManager.OnPreReconcile += PredictionManager_OnPreReconcile;
            _networkManager.ClientManager.OnClientConnectionState += ClientManager_OnClientConnectionState;
            _networkManager.TimeManager.OnPrePhysicsSimulation += TimeManager_OnPrePhysicsSimulation;
            _networkManager.TimeManager.OnPostPhysicsSimulation += TimeManager_OnPostPhysicsSimulation;
        }

        /// <summary>
        /// Stops listening to the current NetworkManager, if any.
        /// </summary>
        private static void Unbind()
        {
            if (_predictionManager != null)
                _predictionManager.OnPreReconcile -= PredictionManager_OnPreReconcile;
            if (_networkManager == null)
                return;
            _networkManager.ClientManager.OnClientConnectionState -= ClientManager_OnClientConnectionState;
            _networkManager.TimeManager.OnPrePhysicsSimulation -= TimeManager_OnPrePhysicsSimulation;
            _networkManager.TimeManager.OnPostPhysicsSimulation -= TimeManager_OnPostPhysicsSimulation;
        }

        /// <summary>
        /// Passes FishNet's before-physics event on to <see cref="BeforePhysicsStep"/>.
        /// </summary>
        private static void TimeManager_OnPrePhysicsSimulation(float delta)
        {
            BeforePhysicsStep?.Invoke(delta);
        }

        /// <summary>
        /// Passes FishNet's after-physics event on to <see cref="AfterPhysicsStep"/>.
        /// </summary>
        private static void TimeManager_OnPostPhysicsSimulation(float delta)
        {
            AfterPhysicsStep?.Invoke(delta);
        }

        /// <summary>
        /// A reconcile pairs a client tick with the server tick of the same state, which gives the
        /// exact offset between the two numberings.
        /// </summary>
        private static void PredictionManager_OnPreReconcile(uint clientTick, uint serverTick)
        {
            _reconciledOffset = (long)serverTick - clientTick;
            _hasReconciledOffset = true;
        }

        /// <summary>
        /// Forgets the exact offset when the client disconnects, so a later connection doesn't
        /// start from the previous server's numbering.
        /// </summary>
        private static void ClientManager_OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped)
                _hasReconciledOffset = false;
        }
    }
}
