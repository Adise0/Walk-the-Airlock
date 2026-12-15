using UnityEngine;

namespace WTA.Loot
{
    /// <summary>
    /// Numbers shared by every crate: size, weight, what it can be worth and when it counts as
    /// lost. One asset, read by <see cref="Crate"/>. How many crates there are isn't here: that's
    /// the number of <see cref="CrateSpawnPoint"/> markers on the ship.
    /// New in the slice: the PoC had no cargo.
    /// </summary>
    [CreateAssetMenu(fileName = "CrateConfig", menuName = "WTA/Crate Config")]
    public class CrateConfig : ScriptableObject
    {
        /// <summary>
        /// Edge length of the cube, in metres. Sets both the collider and the visual.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _size = 1f;

        /// <summary>
        /// Mass in kilograms. A player's body has a mass of 1, so walking into a crate only nudges
        /// it.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _mass = 40f;

        /// <summary>
        /// How quickly a spinning crate settles. ASSUMPTION: 0.05, so it tumbles for a long time
        /// but not forever.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _angularDamping = 0.05f;

        /// <summary>
        /// Least a crate can be worth.
        /// </summary>
        [SerializeField, Min(0)]
        private int _minValue = 50;

        /// <summary>
        /// Most a crate can be worth.
        /// </summary>
        [SerializeField, Min(0)]
        private int _maxValue = 150;

        /// <summary>
        /// Furthest a crate can be picked up from, measured to its centre, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _pickupRange = 2.5f;

        /// <summary>
        /// Furthest the hull a crate is secured to can be from the carrier's eyes, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _secureReach = 3f;

        /// <summary>
        /// Seconds F must be held to secure a crate, and to free it again.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _secureSeconds = 1f;

        /// <summary>
        /// A crate in space further than this from every ship is gone for good, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _lostDistance = 300f;

        /// <inheritdoc cref="_size"/>
        public float Size => _size;

        /// <inheritdoc cref="_mass"/>
        public float Mass => _mass;

        /// <inheritdoc cref="_angularDamping"/>
        public float AngularDamping => _angularDamping;

        /// <inheritdoc cref="_minValue"/>
        public int MinValue => _minValue;

        /// <inheritdoc cref="_maxValue"/>
        public int MaxValue => _maxValue;

        /// <inheritdoc cref="_pickupRange"/>
        public float PickupRange => _pickupRange;

        /// <inheritdoc cref="_secureReach"/>
        public float SecureReach => _secureReach;

        /// <inheritdoc cref="_secureSeconds"/>
        public float SecureSeconds => _secureSeconds;

        /// <inheritdoc cref="_lostDistance"/>
        public float LostDistance => _lostDistance;
    }
}
