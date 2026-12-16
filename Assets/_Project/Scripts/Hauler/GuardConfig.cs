using UnityEngine;
using WTA.Combat;

namespace WTA.Hauler
{
    /// <summary>
    /// Every number that shapes a guard. One asset, shared by all guards. Read by
    /// <see cref="Guard"/>, <see cref="GuardMotor"/> and <see cref="GuardRifle"/>.
    /// New in the slice.
    /// </summary>
    [CreateAssetMenu(fileName = "GuardConfig", menuName = "WTA/Guard Config")]
    public class GuardConfig : ScriptableObject
    {
        /// <summary>
        /// How much a guard can take. Its refill isn't used.
        /// </summary>
        [Header("Body")]
        [SerializeField]
        private HealthConfig _health;

        /// <summary>
        /// Mass in kilograms. Heavy enough to shove loose crates out of the way.
        /// </summary>
        [SerializeField, Min(1f)]
        private float _mass = 80f;

        /// <summary>
        /// Radius of the body's capsule, in metres.
        /// </summary>
        [SerializeField, Min(0.05f)]
        private float _radius = 0.4f;

        /// <summary>
        /// Height of the body's capsule, in metres.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _height = 1.8f;

        /// <summary>
        /// Height of the eyes above the body's centre, in metres.
        /// </summary>
        [SerializeField]
        private float _eyeHeight = 0.7f;

        /// <summary>
        /// Speed on foot and on the hull, in m/s. Players walk at 5 and sprint at 8.
        /// </summary>
        [Header("Moving")]
        [SerializeField, Min(0f)]
        private float _walkSpeed = 4f;

        /// <summary>
        /// How fast walking velocity changes, in m/s².
        /// </summary>
        [SerializeField, Min(0f)]
        private float _acceleration = 30f;

        /// <summary>
        /// How fast the body turns, in degrees per second.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _turnSpeed = 300f;

        /// <summary>
        /// Speed at which a guard knocked off the hull flies back to it, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _driftSpeed = 2.5f;

        /// <summary>
        /// How fast that velocity changes, in m/s².
        /// </summary>
        [SerializeField, Min(0f)]
        private float _driftAcceleration = 6f;

        /// <summary>
        /// Furthest a guard notices someone it can see, in metres.
        /// </summary>
        [Header("Hunting")]
        [SerializeField, Min(0f)]
        private float _sightRange = 20f;

        /// <summary>
        /// Furthest a guard hears a player open a door, in metres. Walls don't matter.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _hearRange = 20f;

        /// <summary>
        /// Distance at which a guard gives up on someone, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _loseRange = 40f;

        /// <summary>
        /// Seconds a guard keeps chasing someone it can't see.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _forgetSeconds = 8f;

        /// <summary>
        /// How close a guard comes to someone it can see, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _stopDistance = 12f;

        /// <summary>
        /// Furthest away a guard starts aiming at someone it can see, in metres. A little more than
        /// the stop distance, so stepping back doesn't stop it from shooting.
        /// </summary>
        [Header("Shooting")]
        [SerializeField, Min(0f)]
        private float _aimRange = 15f;

        /// <summary>
        /// Seconds it aims, laser on, before it fires.
        /// </summary>
        [SerializeField, Min(0.05f)]
        private float _aimSeconds = 0.5f;

        /// <summary>
        /// The last part of that, in seconds, during which the aim no longer follows the target.
        /// Longer is easier to dodge.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _aimHoldSeconds = 0.2f;

        /// <summary>
        /// Seconds between a shot and the next aim.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _shotPause = 1f;

        /// <summary>
        /// Furthest a shot and the laser reach, in metres.
        /// </summary>
        [SerializeField, Min(1f)]
        private float _shotReach = 60f;

        /// <summary>
        /// Health a hit takes away. Players have 100.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _shotDamage = 20f;

        /// <summary>
        /// Push a hit gives a loose crate, in newton-seconds. Same as the players' rifle.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _shotImpulse = 200f;

        /// <summary>
        /// Seconds a shot's tracer stays visible.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _tracerSeconds = 0.08f;

        /// <summary>
        /// Distance from every ship past which a drifting dead guard is removed, in metres.
        /// </summary>
        [Header("Dead")]
        [SerializeField, Min(0f)]
        private float _lostDistance = 300f;

        /// <inheritdoc cref="_health"/>
        public HealthConfig Health => _health;

        /// <inheritdoc cref="_mass"/>
        public float Mass => _mass;

        /// <inheritdoc cref="_radius"/>
        public float Radius => _radius;

        /// <inheritdoc cref="_height"/>
        public float Height => _height;

        /// <inheritdoc cref="_eyeHeight"/>
        public float EyeHeight => _eyeHeight;

        /// <inheritdoc cref="_walkSpeed"/>
        public float WalkSpeed => _walkSpeed;

        /// <inheritdoc cref="_acceleration"/>
        public float Acceleration => _acceleration;

        /// <inheritdoc cref="_turnSpeed"/>
        public float TurnSpeed => _turnSpeed;

        /// <inheritdoc cref="_driftSpeed"/>
        public float DriftSpeed => _driftSpeed;

        /// <inheritdoc cref="_driftAcceleration"/>
        public float DriftAcceleration => _driftAcceleration;

        /// <inheritdoc cref="_sightRange"/>
        public float SightRange => _sightRange;

        /// <inheritdoc cref="_hearRange"/>
        public float HearRange => _hearRange;

        /// <inheritdoc cref="_loseRange"/>
        public float LoseRange => _loseRange;

        /// <inheritdoc cref="_forgetSeconds"/>
        public float ForgetSeconds => _forgetSeconds;

        /// <inheritdoc cref="_stopDistance"/>
        public float StopDistance => _stopDistance;

        /// <inheritdoc cref="_aimRange"/>
        public float AimRange => _aimRange;

        /// <inheritdoc cref="_aimSeconds"/>
        public float AimSeconds => _aimSeconds;

        /// <inheritdoc cref="_aimHoldSeconds"/>
        public float AimHoldSeconds => _aimHoldSeconds;

        /// <inheritdoc cref="_shotPause"/>
        public float ShotPause => _shotPause;

        /// <inheritdoc cref="_shotReach"/>
        public float ShotReach => _shotReach;

        /// <inheritdoc cref="_shotDamage"/>
        public float ShotDamage => _shotDamage;

        /// <inheritdoc cref="_shotImpulse"/>
        public float ShotImpulse => _shotImpulse;

        /// <inheritdoc cref="_tracerSeconds"/>
        public float TracerSeconds => _tracerSeconds;

        /// <inheritdoc cref="_lostDistance"/>
        public float LostDistance => _lostDistance;
    }
}
