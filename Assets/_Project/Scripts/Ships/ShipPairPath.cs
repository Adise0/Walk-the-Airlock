using UnityEngine;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// The scripted motion of the two ships, as pure functions of time: the hauler on a straight
    /// line, the raider at an offset from it that blends from "far" to "parallel" once the
    /// approach starts. Same time in, same pose out, on every peer and during replays.
    /// The only runtime input is the approach start tick, which RaidState (Session layer) pushes
    /// in from its SyncVar through <see cref="SetApproachStartTick"/>. The path itself knows
    /// nothing about networking.
    /// Lives in the raid scene; ShipRoot reads <see cref="Hauler"/> or <see cref="Raider"/>, and
    /// the editor validator calls the seconds-based methods directly.
    /// Replaces the PoC's ShipPairPath (orbit plus noise) with the slice's straight-line design.
    /// </summary>
    public class ShipPairPath : MonoBehaviour
    {
        /// <summary>
        /// Approach start tick meaning "not pressed yet".
        /// </summary>
        public const long NotStarted = -1;

        /// <summary>
        /// The path's numbers.
        /// </summary>
        [SerializeField]
        private ShipPathConfig _config;

        /// <summary>
        /// Server tick at which the approach starts, or <see cref="NotStarted"/>.
        /// </summary>
        private long _approachStartTick = NotStarted;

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

        /// <inheritdoc cref="_approachStartTick"/>
        public long ApproachStartTick => _approachStartTick;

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
        /// The approach start, in seconds, or +infinity if not pressed yet.
        /// </summary>
        private double ApproachStartSeconds => _approachStartTick == NotStarted
            ? double.PositiveInfinity
            : _approachStartTick * SimClock.TickDelta;

        /// <summary>
        /// Sets the tick the approach starts at, or <see cref="NotStarted"/>. Called on every peer
        /// by RaidState when its SyncVar changes.
        /// </summary>
        public void SetApproachStartTick(long tick)
        {
            _approachStartTick = tick;
        }

        /// <summary>
        /// The hauler at a time in seconds since tick zero: a straight line along the heading.
        /// </summary>
        public void GetHaulerPose(double seconds, out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Euler(0f, _config.Heading, 0f);
            double distance = _config.Freeze ? 0d : seconds * _config.CruiseSpeed;
            position = _config.HaulerStart + rotation * Vector3.forward * (float)distance;
        }

        /// <summary>
        /// The raider at a time in seconds, given when the approach started (+infinity if it
        /// hasn't): the hauler's pose plus an offset in the hauler's space, with the same rotation,
        /// so the two always fly perfectly aligned.
        /// </summary>
        public void GetRaiderPose(double seconds, double approachStartSeconds, out Vector3 position, out Quaternion rotation)
        {
            GetHaulerPose(seconds, out Vector3 haulerPosition, out rotation);
            position = haulerPosition + rotation * GetRaiderOffset(seconds, approachStartSeconds);
        }

        /// <summary>
        /// The raider's offset from the hauler: far before the approach, parallel after it, and a
        /// quintic blend between them. The quintic starts and ends with zero speed and zero
        /// acceleration, so nobody aboard feels a jolt. Frozen paths are always parallel.
        /// </summary>
        private Vector3 GetRaiderOffset(double seconds, double approachStartSeconds)
        {
            if (_config.Freeze)
                return _config.ParallelOffset;
            double progress = (seconds - approachStartSeconds) / _config.ApproachSeconds;
            if (double.IsNaN(progress) || progress <= 0d)
                return _config.FarOffset;
            if (progress >= 1d)
                return _config.ParallelOffset;
            double blend = progress * progress * progress * (progress * (progress * 6d - 15d) + 10d);
            return Vector3.LerpUnclamped(_config.FarOffset, _config.ParallelOffset, (float)blend);
        }

        /// <summary>
        /// The hauler's <see cref="IShipPose"/>: converts ticks to seconds and asks the path.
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
                _path.GetHaulerPose(tick * SimClock.TickDelta, out position, out rotation);
            }
        }

        /// <summary>
        /// The raider's <see cref="IShipPose"/>: converts ticks to seconds and asks the path.
        /// ASSUMPTION: a client that has not yet received the approach start tick draws the raider
        /// at the far offset. The SyncVar arrives with the scene objects, before players spawn.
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
                _path.GetRaiderPose(tick * SimClock.TickDelta, _path.ApproachStartSeconds, out position, out rotation);
            }
        }
    }
}
