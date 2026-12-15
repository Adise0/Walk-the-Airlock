using UnityEngine;

namespace WTA.Combat
{
    /// <summary>
    /// How much someone can take and how they recover. One asset for the players, later one for
    /// the guards. Read by <see cref="Health"/>.
    /// New in the slice: the PoC only had health on fighters.
    /// </summary>
    [CreateAssetMenu(fileName = "HealthConfig", menuName = "WTA/Health Config")]
    public class HealthConfig : ScriptableObject
    {
        /// <summary>
        /// Health when unhurt.
        /// </summary>
        [SerializeField, Min(1f)]
        private float _max = 100f;

        /// <summary>
        /// Seconds without being hit before health starts to refill.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _refillDelay = 5f;

        /// <summary>
        /// Health refilled per second after that. Zero means it never refills. ASSUMPTION: 50, so
        /// even from nearly dead it takes only two seconds.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _refillPerSecond = 50f;

        /// <inheritdoc cref="_max"/>
        public float Max => _max;

        /// <inheritdoc cref="_refillDelay"/>
        public float RefillDelay => _refillDelay;

        /// <inheritdoc cref="_refillPerSecond"/>
        public float RefillPerSecond => _refillPerSecond;
    }
}
