using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Every number that shapes the two ship paths, plus the limits the path validator checks them
    /// against. The hauler flies a perfectly straight line; the raider waits at a far offset from
    /// it, makes one smooth approach when the crew presses start, then flies perfectly parallel.
    /// Read by <see cref="ShipPairPath"/>. Every peer reads the same asset, so nothing here is
    /// sent over the network.
    /// </summary>
    [CreateAssetMenu(fileName = "ShipPathConfig", menuName = "WTA/Ship Path Config")]
    public class ShipPathConfig : ScriptableObject
    {
        /// <summary>
        /// Debug switch: both ships stay at their time-zero pose with the raider already parallel,
        /// to test movement without any ship motion. Works over the network because every peer
        /// reads the same asset.
        /// </summary>
        [Header("Debug")]
        [SerializeField]
        private bool _freeze;

        /// <summary>
        /// The hauler's world position at tick zero.
        /// </summary>
        [Header("Hauler")]
        [SerializeField]
        private Vector3 _haulerStart = Vector3.zero;

        /// <summary>
        /// The hauler's heading in degrees around world up. It never turns.
        /// </summary>
        [SerializeField]
        private float _heading;

        /// <summary>
        /// Speed of both ships along the heading, in m/s. ASSUMPTION: 5 m/s. Constant velocity
        /// can't be felt aboard, but positions grow without limit (6 km after 20 minutes), and
        /// float precision drops the further they go.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _cruiseSpeed = 5f;

        /// <summary>
        /// Where the raider waits before the approach, in the hauler's local space (x right,
        /// y up, z forward), in metres.
        /// </summary>
        [Header("Raider")]
        [SerializeField]
        private Vector3 _farOffset = new(300f, 40f, -400f);

        /// <summary>
        /// Where the raider flies after the approach, in the hauler's local space, in metres.
        /// </summary>
        [SerializeField]
        private Vector3 _parallelOffset = new(36f, 0f, 0f);

        /// <summary>
        /// Seconds the approach takes, from the far offset to the parallel one.
        /// </summary>
        [SerializeField, Min(1f)]
        private float _approachSeconds = 60f;

        /// <summary>
        /// Seconds between pressing start and the raider moving. The start tick is set this far
        /// ahead, so every client has it before it matters and nobody sees the raider jump.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _approachLeadSeconds = 1f;

        /// <summary>
        /// Extra hull-to-hull gap required beyond both ships' hull-zone distances, in metres, so a
        /// body can never be in both ships' zones at once.
        /// </summary>
        [Header("Validation limits")]
        [SerializeField, Min(0f)]
        private float _gapMargin = 2f;

        /// <summary>
        /// Most fictitious acceleration allowed at any hull corner, in m/s². Kept well under the
        /// magboot hold (8 m/s²) so boots never let go because of the path.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _maxFictitiousAcceleration = 3f;

        /// <inheritdoc cref="_freeze"/>
        public bool Freeze => _freeze;

        /// <inheritdoc cref="_haulerStart"/>
        public Vector3 HaulerStart => _haulerStart;

        /// <inheritdoc cref="_heading"/>
        public float Heading => _heading;

        /// <inheritdoc cref="_cruiseSpeed"/>
        public float CruiseSpeed => _cruiseSpeed;

        /// <inheritdoc cref="_farOffset"/>
        public Vector3 FarOffset => _farOffset;

        /// <inheritdoc cref="_parallelOffset"/>
        public Vector3 ParallelOffset => _parallelOffset;

        /// <inheritdoc cref="_approachSeconds"/>
        public float ApproachSeconds => _approachSeconds;

        /// <inheritdoc cref="_approachLeadSeconds"/>
        public float ApproachLeadSeconds => _approachLeadSeconds;

        /// <inheritdoc cref="_gapMargin"/>
        public float GapMargin => _gapMargin;

        /// <inheritdoc cref="_maxFictitiousAcceleration"/>
        public float MaxFictitiousAcceleration => _maxFictitiousAcceleration;
    }
}
