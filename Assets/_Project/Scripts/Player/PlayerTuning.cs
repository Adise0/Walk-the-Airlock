using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// Every number that shapes how a player moves, looks and carries, from the spec's starting
    /// values (movement numbers come from the PoC). Read by PlayerSim, the motor and its modes,
    /// PlayerLook and the camera rig. Shared by every player; never sent over the network.
    /// Values for later milestones (boots, float, carry, lost in space) are here already so the
    /// whole table lives in one asset.
    /// Replaces the PoC's serialized fields on ShipPlayer.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerTuning", menuName = "WTA/Player Tuning")]
    public class PlayerTuning : ScriptableObject
    {
        /// <summary>
        /// Walking speed, in m/s.
        /// </summary>
        [Header("Walking")]
        [SerializeField, Min(0f)]
        private float _walkSpeed = 5f;

        /// <summary>
        /// Sprinting speed, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _sprintSpeed = 8f;

        /// <summary>
        /// How fast walking velocity changes while grounded, in m/s².
        /// </summary>
        [SerializeField, Min(0f)]
        private float _groundAcceleration = 60f;

        /// <summary>
        /// How fast walking velocity changes in the air, in m/s².
        /// </summary>
        [SerializeField, Min(0f)]
        private float _airAcceleration = 10f;

        /// <summary>
        /// Climbing speed on a ladder, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _ladderSpeed = 3f;

        /// <summary>
        /// Upward speed of a jump, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _jumpSpeed = 5f;

        /// <summary>
        /// How fast the body turns its up toward gravity's up, in degrees per second.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _uprightTurnSpeed = 180f;

        /// <summary>
        /// Thrust while floating, in m/s².
        /// </summary>
        [Header("Floating")]
        [SerializeField, Min(0f)]
        private float _floatThrust = 4f;

        /// <summary>
        /// How far beyond standing height magboots can lock onto a surface, in metres.
        /// </summary>
        [Header("Magboots")]
        [SerializeField, Min(0f)]
        private float _bootReach = 0.25f;

        /// <summary>
        /// How far beyond standing height magboots keep hold once attached, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _bootKeep = 0.5f;

        /// <summary>
        /// Acceleration pulling the feet onto the surface, in m/s².
        /// </summary>
        [SerializeField, Min(0f)]
        private float _bootPull = 30f;

        /// <summary>
        /// Fictitious acceleration beyond which magboots let go, in m/s².
        /// </summary>
        [SerializeField, Min(0f)]
        private float _bootHold = 8f;

        /// <summary>
        /// How fast the body turns to match the surface on magboots, in degrees per second.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _bootTurnSpeed = 270f;

        /// <summary>
        /// Seconds of walking straight into a wall before magboots climb it.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _bootClimbSeconds = 0.35f;

        /// <summary>
        /// Radius of the body's capsule, in metres.
        /// </summary>
        [Header("Body")]
        [SerializeField, Min(0.05f)]
        private float _capsuleRadius = 0.4f;

        /// <summary>
        /// Height of the body's capsule, in metres.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _capsuleHeight = 1.8f;

        /// <summary>
        /// Height of the eyes above the body's centre, in metres.
        /// </summary>
        [SerializeField]
        private float _eyeHeight = 0.7f;

        /// <summary>
        /// Degrees the view turns per mouse count, before the player's own sensitivity setting.
        /// </summary>
        [Header("Look")]
        [SerializeField, Min(0f)]
        private float _mouseSensitivity = 0.1f;

        /// <summary>
        /// Q/E roll speed while floating, in degrees per second.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _rollSpeed = 90f;

        /// <summary>
        /// Distance from the eyes at which the camera starts drawing, in metres. Must stay well
        /// under the 0.2 m the eyes can get to a wall or another player, or the camera sees through
        /// them.
        /// </summary>
        [SerializeField, Range(0.01f, 0.1f)]
        private float _nearClip = 0.05f;

        /// <summary>
        /// Walking speed multiplier while carrying a crate.
        /// </summary>
        [Header("Carrying")]
        [SerializeField, Range(0f, 1f)]
        private float _carryWalkMultiplier = 0.7f;

        /// <summary>
        /// Thrust multiplier while carrying a crate.
        /// </summary>
        [SerializeField, Range(0f, 1f)]
        private float _carryThrustMultiplier = 0.6f;

        /// <summary>
        /// Where a carried crate's centre is, from the body's centre in body axes. It leaves the
        /// hands from here, and others see it here. Forward must stay above capsule radius plus
        /// half a crate, or letting go pushes the player away.
        /// </summary>
        [SerializeField]
        private Vector3 _carryPoint = new(0f, 0.2f, 1f);

        /// <summary>
        /// Where the carrier sees the crate, from the eyes in view axes.
        /// </summary>
        [SerializeField]
        private Vector3 _carryViewPoint = new(0f, -0.6f, 1f);

        /// <summary>
        /// Speed a thrown crate leaves with, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _throwSpeed = 6f;

        /// <summary>
        /// Speed the thrower is pushed back with while floating, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _throwRecoil = 1.5f;

        /// <summary>
        /// Where a tool is let go, from the body's centre in body axes.
        /// </summary>
        [SerializeField]
        private Vector3 _toolPoint = new(0.2f, 0.4f, 0.75f);

        /// <summary>
        /// Speed a thrown tool leaves with, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _toolThrowSpeed = 10f;

        /// <summary>
        /// Seconds the right mouse button must be held to throw a crate or tool. Released sooner, it
        /// stays in hand.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _throwChargeSeconds = 1f;

        /// <summary>
        /// Distance from every ship's hull beyond which a player is lost in space, in metres.
        /// </summary>
        [Header("Lost in space")]
        [SerializeField, Min(0f)]
        private float _lostDistance = 150f;

        /// <summary>
        /// Seconds before a dead or lost player respawns.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _respawnDelay = 3f;

        /// <inheritdoc cref="_walkSpeed"/>
        public float WalkSpeed => _walkSpeed;

        /// <inheritdoc cref="_sprintSpeed"/>
        public float SprintSpeed => _sprintSpeed;

        /// <inheritdoc cref="_groundAcceleration"/>
        public float GroundAcceleration => _groundAcceleration;

        /// <inheritdoc cref="_airAcceleration"/>
        public float AirAcceleration => _airAcceleration;

        /// <inheritdoc cref="_ladderSpeed"/>
        public float LadderSpeed => _ladderSpeed;

        /// <inheritdoc cref="_jumpSpeed"/>
        public float JumpSpeed => _jumpSpeed;

        /// <inheritdoc cref="_uprightTurnSpeed"/>
        public float UprightTurnSpeed => _uprightTurnSpeed;

        /// <inheritdoc cref="_floatThrust"/>
        public float FloatThrust => _floatThrust;

        /// <inheritdoc cref="_bootReach"/>
        public float BootReach => _bootReach;

        /// <inheritdoc cref="_bootKeep"/>
        public float BootKeep => _bootKeep;

        /// <inheritdoc cref="_bootPull"/>
        public float BootPull => _bootPull;

        /// <inheritdoc cref="_bootHold"/>
        public float BootHold => _bootHold;

        /// <inheritdoc cref="_bootTurnSpeed"/>
        public float BootTurnSpeed => _bootTurnSpeed;

        /// <inheritdoc cref="_bootClimbSeconds"/>
        public float BootClimbSeconds => _bootClimbSeconds;

        /// <inheritdoc cref="_capsuleRadius"/>
        public float CapsuleRadius => _capsuleRadius;

        /// <inheritdoc cref="_capsuleHeight"/>
        public float CapsuleHeight => _capsuleHeight;

        /// <inheritdoc cref="_eyeHeight"/>
        public float EyeHeight => _eyeHeight;

        /// <inheritdoc cref="_mouseSensitivity"/>
        public float MouseSensitivity => _mouseSensitivity;

        /// <inheritdoc cref="_rollSpeed"/>
        public float RollSpeed => _rollSpeed;

        /// <inheritdoc cref="_nearClip"/>
        public float NearClip => _nearClip;

        /// <inheritdoc cref="_carryWalkMultiplier"/>
        public float CarryWalkMultiplier => _carryWalkMultiplier;

        /// <inheritdoc cref="_carryThrustMultiplier"/>
        public float CarryThrustMultiplier => _carryThrustMultiplier;

        /// <inheritdoc cref="_carryPoint"/>
        public Vector3 CarryPoint => _carryPoint;

        /// <inheritdoc cref="_carryViewPoint"/>
        public Vector3 CarryViewPoint => _carryViewPoint;

        /// <inheritdoc cref="_throwSpeed"/>
        public float ThrowSpeed => _throwSpeed;

        /// <inheritdoc cref="_throwRecoil"/>
        public float ThrowRecoil => _throwRecoil;

        /// <inheritdoc cref="_toolPoint"/>
        public Vector3 ToolPoint => _toolPoint;

        /// <inheritdoc cref="_toolThrowSpeed"/>
        public float ToolThrowSpeed => _toolThrowSpeed;

        /// <inheritdoc cref="_throwChargeSeconds"/>
        public float ThrowChargeSeconds => _throwChargeSeconds;

        /// <inheritdoc cref="_lostDistance"/>
        public float LostDistance => _lostDistance;

        /// <inheritdoc cref="_respawnDelay"/>
        public float RespawnDelay => _respawnDelay;
    }
}
