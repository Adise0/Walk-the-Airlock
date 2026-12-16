using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;
using WTA.Bodies;
using WTA.Combat;
using WTA.Core;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// A guard's rifle: aiming, firing, and showing both.
    /// Server: <see cref="Guard"/> calls <see cref="Step"/> every tick with whom to shoot at. The
    /// rifle then aims for a moment, fires once, and pauses. While aiming it follows the target,
    /// but for the last bit it holds still, so someone who keeps moving sideways is missed.
    /// Clients: a laser shows where the shot would go for as long as the guard aims, then a tracer
    /// shows where it went. Both come as unreliable messages; a lost one only costs a flicker.
    /// Sits on the guard prefab, next to <see cref="Guard"/>.
    /// New in the slice.
    /// </summary>
    public class GuardRifle : NetworkBehaviour
    {
        /// <summary>
        /// Seconds the laser stays after the last message about it: a few ticks, so one lost
        /// message doesn't make it blink.
        /// </summary>
        private const float LaserSeconds = 0.15f;

        /// <summary>
        /// Guard numbers.
        /// </summary>
        [SerializeField]
        private GuardConfig _config;

        /// <summary>
        /// The drawn body.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The visible rifle, on the drawn body.
        /// </summary>
        [SerializeField]
        private Transform _model;

        /// <summary>
        /// The tip of the barrel, where laser and tracer start.
        /// </summary>
        [SerializeField]
        private Transform _muzzle;

        /// <summary>
        /// The line shown while aiming, in world space.
        /// </summary>
        [SerializeField]
        private LineRenderer _laser;

        /// <summary>
        /// The line of the last shot, in world space.
        /// </summary>
        [SerializeField]
        private LineRenderer _tracer;

        /// <summary>
        /// Server: seconds it has been aiming. Zero when it isn't.
        /// </summary>
        private float _aimed;

        /// <summary>
        /// Server: seconds until it may aim again.
        /// </summary>
        private float _pause;

        /// <summary>
        /// Server: where it aims, as a direction relative to the guarded ship.
        /// </summary>
        private Vector3 _direction;

        /// <summary>
        /// Client: frame the laser or last shot ends in.
        /// </summary>
        private int _endFrame;

        /// <summary>
        /// Client: where it ends, in that frame.
        /// </summary>
        private Vector3 _endPoint;

        /// <summary>
        /// Client: seconds the laser stays visible.
        /// </summary>
        private float _laserTimeLeft;

        /// <summary>
        /// Client: seconds the last shot stays visible.
        /// </summary>
        private float _tracerTimeLeft;

        /// <summary>
        /// Server: true while aiming. The guard stands still meanwhile.
        /// </summary>
        public bool IsAiming => _aimed > 0f;

        /// <summary>
        /// Starts following the drawn body.
        /// </summary>
        private void OnEnable()
        {
            _view.Drawn += View_Drawn;
        }

        /// <summary>
        /// Stops following.
        /// </summary>
        private void OnDisable()
        {
            _view.Drawn -= View_Drawn;
        }

        /// <summary>
        /// Server: one tick. <paramref name="target"/> is where the one to shoot is, relative to
        /// the ship, or null if there is nobody in sight and range. An aim once started is always
        /// finished with a shot, so running behind a wall makes it hit the wall.
        /// <paramref name="tick"/> is the tick whose result the bodies hold.
        /// </summary>
        public void Step(FrameBody body, ShipRoot ship, Vector3? target, long tick, float delta)
        {
            if (body.Ship != ship)
            {
                _aimed = 0f;
                return;
            }
            _pause -= delta;
            if (!IsAiming && (_pause > 0f || !target.HasValue))
                return;
            Vector3 eye = body.Position + body.Rotation * Vector3.up * _config.EyeHeight;
            if (target.HasValue && _aimed < _config.AimSeconds - _config.AimHoldSeconds)
                _direction = (target.Value - eye).normalized;
            _aimed += delta;
            ShotHit hit = ShotQuery.Cast(ship.ShipId, eye, _direction, _config.ShotReach, tick, body.Body);
            if (_aimed < _config.AimSeconds)
            {
                SendAim(hit.Frame, hit.Point);
                return;
            }
            _aimed = 0f;
            _pause = _config.ShotPause;
            SendShot(hit.Frame, hit.Point);
            if (ShootableRegistry.TryGet(hit.Body, out IShootable shootable) && shootable is not Guard)
                shootable.OnShotServer(new Shot(ObjectId, _config.ShotDamage, _config.ShotImpulse), hit);
        }

        /// <summary>
        /// Server: stops aiming, because the guard died.
        /// </summary>
        public void Lower()
        {
            _aimed = 0f;
        }

        /// <summary>
        /// Shows on clients where the guard is aiming.
        /// </summary>
        [ObserversRpc]
        private void SendAim(int frame, Vector3 point, Channel channel = Channel.Unreliable)
        {
            _endFrame = frame;
            _endPoint = point;
            _laserTimeLeft = LaserSeconds;
        }

        /// <summary>
        /// Shows a shot on clients.
        /// </summary>
        [ObserversRpc]
        private void SendShot(int frame, Vector3 point, Channel channel = Channel.Unreliable)
        {
            _endFrame = frame;
            _endPoint = point;
            _laserTimeLeft = 0f;
            _tracerTimeLeft = _config.TracerSeconds;
        }

        /// <summary>
        /// Points the rifle and draws the laser or the last shot, once the body has been drawn.
        /// With neither, the rifle points ahead.
        /// </summary>
        private void View_Drawn()
        {
            bool laser = _laserTimeLeft > 0f;
            bool tracer = _tracerTimeLeft > 0f;
            _laser.enabled = laser;
            _tracer.enabled = tracer;
            _laserTimeLeft -= Time.deltaTime;
            _tracerTimeLeft -= Time.deltaTime;
            if (!laser && !tracer)
            {
                _model.localRotation = Quaternion.identity;
                return;
            }
            Vector3 end = _endPoint;
            Quaternion rotation = Quaternion.identity;
            FrameMath.ToWorld(_endFrame, SimClock.RenderTick, ref end, ref rotation);
            Vector3 aim = end - _model.position;
            if (aim.sqrMagnitude > 0.01f)
                _model.rotation = Quaternion.LookRotation(aim, _view.transform.up);
            LineRenderer line = tracer ? _tracer : _laser;
            line.SetPosition(0, _muzzle.position);
            line.SetPosition(1, end);
            _laser.enabled = !tracer;
        }
    }
}
