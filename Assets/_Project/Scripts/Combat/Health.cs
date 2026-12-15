using UnityEngine;

namespace WTA.Combat
{
    /// <summary>
    /// Someone's health and the wait until it refills. A plain value that its owner keeps and
    /// steps once per tick, so a player can have it in their predicted state: it is sent and
    /// corrected along with everything else.
    /// Only the server calls <see cref="Hurt"/>; refilling runs on every peer.
    /// New in the slice.
    /// </summary>
    public struct Health
    {
        /// <summary>
        /// Health left. Zero is dead.
        /// </summary>
        public float Value;

        /// <summary>
        /// Seconds until it starts to refill.
        /// </summary>
        public float RefillWait;

        /// <summary>
        /// True once there is nothing left.
        /// </summary>
        public bool IsDead => Value <= 0f;

        /// <summary>
        /// Unhurt.
        /// </summary>
        public static Health Full(HealthConfig config)
        {
            return new Health { Value = config.Max };
        }

        /// <summary>
        /// Takes some away and starts the wait over.
        /// </summary>
        public void Hurt(float damage, HealthConfig config)
        {
            Value = Mathf.Max(0f, Value - damage);
            RefillWait = config.RefillDelay;
        }

        /// <summary>
        /// One tick: waits, then refills. The dead stay dead.
        /// </summary>
        public void Step(HealthConfig config, float delta)
        {
            if (IsDead || Value >= config.Max)
                return;
            if (RefillWait > 0f)
                RefillWait -= delta;
            else
                Value = Mathf.Min(config.Max, Value + config.RefillPerSecond * delta);
        }
    }
}
