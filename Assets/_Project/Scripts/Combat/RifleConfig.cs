using UnityEngine;

namespace WTA.Combat
{
    /// <summary>
    /// The players' rifle: how it fires, what a hit does, and where it is held. One asset, read by
    /// the Player layer's PlayerRifle and PlayerSim.
    /// New in the slice.
    /// </summary>
    [CreateAssetMenu(fileName = "RifleConfig", menuName = "WTA/Rifle Config")]
    public class RifleConfig : ScriptableObject
    {
        /// <summary>
        /// Shots per second while the trigger is held. Rounded to whole ticks, so 4 is really 3.75.
        /// </summary>
        [Header("Firing")]
        [SerializeField, Min(0.1f)]
        private float _shotsPerSecond = 4f;

        /// <summary>
        /// Furthest a shot reaches, in metres.
        /// </summary>
        [SerializeField, Min(1f)]
        private float _range = 150f;

        /// <summary>
        /// Seconds after dropping or throwing a crate before the rifle fires, so the click that
        /// threw the crate doesn't also shoot it.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _readyDelay = 0.5f;

        /// <summary>
        /// Speed each shot pushes a floating shooter back with, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _recoil = 0.4f;

        /// <summary>
        /// Health a hit takes away. Players and guards have 100.
        /// </summary>
        [Header("Hits")]
        [SerializeField, Min(0f)]
        private float _damage = 25f;

        /// <summary>
        /// Push a hit gives a loose body, in newton-seconds: 200 starts a 40 kg crate off at
        /// 5 m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _impulse = 200f;

        /// <summary>
        /// Players can hurt each other.
        /// </summary>
        [SerializeField]
        private bool _friendlyFire = true;

        /// <summary>
        /// Where the owner sees the rifle, from the eyes in view axes.
        /// </summary>
        [Header("Look")]
        [SerializeField]
        private Vector3 _viewPoint = new(0.25f, -0.22f, 0.6f);

        /// <summary>
        /// Where others see it, from the body's centre in body axes.
        /// </summary>
        [SerializeField]
        private Vector3 _bodyPoint = new(0.32f, 0.35f, 0.45f);

        /// <summary>
        /// Seconds a shot's tracer and impact stay visible.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _tracerSeconds = 0.08f;

        /// <inheritdoc cref="_shotsPerSecond"/>
        public float ShotsPerSecond => _shotsPerSecond;

        /// <inheritdoc cref="_range"/>
        public float Range => _range;

        /// <inheritdoc cref="_readyDelay"/>
        public float ReadyDelay => _readyDelay;

        /// <inheritdoc cref="_recoil"/>
        public float Recoil => _recoil;

        /// <inheritdoc cref="_damage"/>
        public float Damage => _damage;

        /// <inheritdoc cref="_impulse"/>
        public float Impulse => _impulse;

        /// <inheritdoc cref="_friendlyFire"/>
        public bool FriendlyFire => _friendlyFire;

        /// <inheritdoc cref="_viewPoint"/>
        public Vector3 ViewPoint => _viewPoint;

        /// <inheritdoc cref="_bodyPoint"/>
        public Vector3 BodyPoint => _bodyPoint;

        /// <inheritdoc cref="_tracerSeconds"/>
        public float TracerSeconds => _tracerSeconds;
    }
}
