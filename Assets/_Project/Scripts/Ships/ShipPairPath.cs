using UnityEngine;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// The scripted motion of the two ships, as pure functions of time: both wait still until the
    /// raid starts; then the hauler ramps up to cruise speed along a straight line, and the raider,
    /// at an offset from it, blends from "far" to "parallel". Same time in, same pose out, on every
    /// peer and during replays.
    /// The only runtime input is the raid start tick, which RaidState (Session layer) pushes in
    /// from its SyncVar through <see cref="SetRaidStartTick"/>. The path itself knows nothing about
    /// networking.
    /// Lives in the raid scene; ShipRoot reads <see cref="Hauler"/> or <see cref="Raider"/>, and
    /// the editor validator calls the seconds-based methods directly.
    /// Replaces the PoC's ShipPairPath (orbit plus noise, moving from the first tick) with the
    /// slice's straight-line design.
    /// </summary>
    public class ShipPairPath : MonoBehaviour
    {
        /// <summary>
        /// Raid start tick meaning "not started yet".
        /// </summary>
        public const long NotStarted = -1;

        /// <summary>
        /// The path's numbers.
        /// </summary>
        [SerializeField]
        private ShipPathConfig _config;

        /// <summary>
        /// Server tick at which the raid starts (the hauler starts moving and the raider starts its
        /// approach), or <see cref="NotStarted"/>.
        /// </summary>
        private long _raidStartTick = NotStarted;

        /// <summary>
        /// Backing field of <see cref="Hauler"/>, created on first use.
        /// </summary>
        private HaulerPose _hauler;

        /// <summary>
        /// Backing field of <see cref="Raider"/>, created on first use.
        /// </summary>
        private RaiderPose _raider;

        /// <inheritdoc cref="_config"/>
        public ShipPathConfig Config => _config;

        /// <inheritdoc cref="_raidStartTick"/>
        public long RaidStartTick => _raidStartTick;

        /// <summary>
        /// The hauler's pose by tick. Created on first use so it works whatever the Awake order.
        /// </summary>
        public IShipPose Hauler => _hauler ??= new HaulerPose(this);

        /// <summary>
        /// The raider's pose by tick. Created on first use so it works whatever the Awake order.
        /// </summary>
        public IShipPose Raider => _raider ??= new RaiderPose(this);

        /// <summary>
        /// True once poses can be asked for by tick: the config is set and the clock is ready.
        /// </summary>
        private bool IsReady => _config != null && SimClock.IsReady;

        /// <summary>
        /// The raid start, in seconds, or +infinity if it hasn't started.
        /// </summary>
        private double RaidStartSeconds => _raidStartTick == NotStarted
            ? double.PositiveInfinity
            : _raidStartTick * SimClock.TickDelta;

        /// <summary>
        /// Sets the tick the raid starts at, or <see cref="NotStarted"/>. Called on every peer by
        /// RaidState when its SyncVar changes.
        /// </summary>
        public void SetRaidStartTick(long tick)
        {
            _raidStartTick = tick;
        }

        /// <summary>
        /// The hauler at a time in seconds since tick zero, given when the raid started (+infinity
        /// if it hasn't): still at its start before that, then along the heading.
        /// </summary>
        public void GetHaulerPose(double seconds, double raidStartSeconds, out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Euler(0f, _config.Heading, 0f);
            double distance = _config.Freeze ? 0d : CruiseDistance(seconds - raidStartSeconds);
            position = _config.HaulerStart + rotation * Vector3.forward * (float)distance;
        }

        /// <summary>
        /// The raider at a time in seconds, given when the raid started (+infinity if it hasn't):
        /// the hauler's pose plus an offset in the hauler's space, with the same rotation, so the
        /// two always fly perfectly aligned.
        /// </summary>
        public void GetRaiderPose(double seconds, double raidStartSeconds, out Vector3 position, out Quaternion rotation)
        {
            GetHaulerPose(seconds, raidStartSeconds, out Vector3 haulerPosition, out rotation);
            position = haulerPosition + rotation * GetRaiderOffset(seconds, raidStartSeconds);
        }

        /// <summary>
        /// Metres travelled along the heading a time after the raid start. Zero before it; during
        /// the ramp the speed follows smoothstep (3u² − 2u³) up to cruise speed, whose integral is
        /// ramp × cruise × (u³ − u⁴/2); after it, cruise speed, having lost half a ramp's worth of
        /// distance. Acceleration is zero at both ends of the ramp and peaks at 1.5 × cruise / ramp
        /// in the middle, so nobody aboard feels a jolt.
        /// </summary>
        private double CruiseDistance(double sinceStart)
        {
            if (double.IsNaN(sinceStart) || sinceStart <= 0d)
                return 0d;
            double speed = _config.CruiseSpeed;
            double ramp = _config.CruiseRampSeconds;
            if (sinceStart >= ramp)
                return speed * (sinceStart - ramp * 0.5d);
            double u = sinceStart / ramp;
            return speed * ramp * u * u * u * (1d - u * 0.5d);
        }

        /// <summary>
        /// The raider's offset from the hauler: far before the raid starts, parallel after the
        /// approach, and a quintic blend between them. The quintic starts and ends with zero speed
        /// and zero acceleration, so nobody aboard feels a jolt. Frozen paths are always parallel.
        /// </summary>
        private Vector3 GetRaiderOffset(double seconds, double raidStartSeconds)
        {
            if (_config.Freeze)
                return _config.ParallelOffset;
            double progress = (seconds - raidStartSeconds) / _config.ApproachSeconds;
            if (double.IsNaN(progress) || progress <= 0d)
                return _config.FarOffset;
            if (progress >= 1d)
                return _config.ParallelOffset;
            double blend = progress * progress * progress * (progress * (progress * 6d - 15d) + 10d);
            return Vector3.LerpUnclamped(_config.FarOffset, _config.ParallelOffset, (float)blend);
        }

        /// <summary>
        /// The hauler's <see cref="IShipPose"/>: converts ticks to seconds and asks the path.
        /// ASSUMPTION: a client that has not yet received the raid start tick draws the hauler
        /// still at its start. The SyncVar arrives with the scene objects, before players spawn.
        /// </summary>
        private sealed class HaulerPose : IShipPose
        {
            /// <summary>
            /// The path this pose reads.
            /// </summary>
            private readonly ShipPairPath _path;

            /// <summary>
            /// Binds the pose to its path.
            /// </summary>
            public HaulerPose(ShipPairPath path)
            {
                _path = path;
            }

            /// <inheritdoc/>
            public bool IsReady => _path.IsReady;

            /// <inheritdoc/>
            public void GetPose(double tick, out Vector3 position, out Quaternion rotation)
            {
                _path.GetHaulerPose(tick * SimClock.TickDelta, _path.RaidStartSeconds, out position, out rotation);
            }
        }

        /// <summary>
        /// The raider's <see cref="IShipPose"/>: converts ticks to seconds and asks the path.
        /// ASSUMPTION: a client that has not yet received the raid start tick draws the raider
        /// still at the far offset. The SyncVar arrives with the scene objects, before players
        /// spawn.
        /// </summary>
        private sealed class RaiderPose : IShipPose
        {
            /// <summary>
            /// The path this pose reads.
            /// </summary>
            private readonly ShipPairPath _path;

            /// <summary>
            /// Binds the pose to its path.
            /// </summary>
            public RaiderPose(ShipPairPath path)
            {
                _path = path;
            }

            /// <inheritdoc/>
            public bool IsReady => _path.IsReady;

            /// <inheritdoc/>
            public void GetPose(double tick, out Vector3 position, out Quaternion rotation)
            {
                _path.GetRaiderPose(tick * SimClock.TickDelta, _path.RaidStartSeconds, out position, out rotation);
            }
        }
    }
}
