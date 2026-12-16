using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;
using WTA.Bodies;
using WTA.Combat;
using WTA.Core;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// The player's rifle: what a shot hits, and showing the rifle and its shots. When it fires is
    /// decided in PlayerSim's predicted tick, which calls <see cref="Fire"/>.
    /// The server finds the real hit, applies it, and tells the other clients where the shot ended.
    /// The owner doesn't wait for that: their client finds the hit itself, for the tracer and
    /// for showing what it hit react at once.
    /// Each frame the rifle is drawn low in the owner's view, or at the body's side pointing where
    /// the player looks for everyone else.
    /// Sits on the player prefab, on every peer.
    /// New in the slice: the PoC only had fighter guns.
    /// </summary>
    public class PlayerRifle : NetworkBehaviour
    {
        /// <summary>
        /// Rifle numbers.
        /// </summary>
        [SerializeField]
        private RifleConfig _config;

        /// <summary>
        /// Eye height.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// The player holding it.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// The drawn body.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The owner's view direction.
        /// </summary>
        [SerializeField]
        private PlayerLook _look;

        /// <summary>
        /// The visible rifle.
        /// </summary>
        [SerializeField]
        private Transform _model;

        /// <summary>
        /// The tip of the barrel, where tracers start.
        /// </summary>
        [SerializeField]
        private Transform _muzzle;

        /// <summary>
        /// The line of the last shot, in world space.
        /// </summary>
        [SerializeField]
        private LineRenderer _tracer;

        /// <summary>
        /// The flash where the last shot ended.
        /// </summary>
        [SerializeField]
        private Transform _impact;

        /// <summary>
        /// Frame the last shot ended in.
        /// </summary>
        private int _shotFrame;

        /// <summary>
        /// Where the last shot ended, in that frame.
        /// </summary>
        private Vector3 _shotPoint;

        /// <summary>
        /// Seconds the last shot stays visible.
        /// </summary>
        private float _shotTimeLeft;

        /// <inheritdoc cref="_config"/>
        public RifleConfig Config => _config;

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
        /// Fires one shot from the eyes along the look (in the body's frame). On the server it hits
        /// for real; on the owner's client it only shows. <paramref name="tick"/> is the tick whose
        /// result the bodies hold, <paramref name="seenTick"/> the one the owner saw guards at.
        /// </summary>
        public void Fire(FrameBody body, Quaternion look, long tick, double seenTick)
        {
            if (!IsServerStarted && !IsOwner)
                return;
            Vector3 eye = body.Position + body.Rotation * Vector3.up * _tuning.EyeHeight;
            ShotHit hit = ShotQuery.Cast(body.Frame, eye, look * Vector3.forward, _config.Range, tick, body.Body, IsServerStarted ? seenTick : 0d);
            ShowShot(hit.Frame, hit.Point);
            bool hitTarget = ShootableRegistry.TryGet(hit.Body, out IShootable target);
            if (target is PlayerSim && !_config.FriendlyFire)
                hitTarget = false;
            Shot shot = new(ObjectId, _config.Damage, _config.Impulse);
            if (IsServerStarted)
            {
                if (hitTarget)
                    target.OnShotServer(shot, hit);
                SendShot(hit.Frame, hit.Point);
            }
            else if (hitTarget)
            {
                target.ShowShot(shot, hit);
            }
        }

        /// <summary>
        /// Shows a shot on the other clients. Unreliable: a lost one only costs a tracer.
        /// </summary>
        [ObserversRpc(ExcludeOwner = true)]
        private void SendShot(int frame, Vector3 point, Channel channel = Channel.Unreliable)
        {
            ShowShot(frame, point);
        }

        /// <summary>
        /// Remembers a shot to draw for the next moment.
        /// </summary>
        private void ShowShot(int frame, Vector3 point)
        {
            _shotFrame = frame;
            _shotPoint = point;
            _shotTimeLeft = _config.TracerSeconds;
        }

        /// <summary>
        /// Draws the rifle with the body that was just drawn, then the last shot.
        /// </summary>
        private void View_Drawn()
        {
            _model.gameObject.SetActive(_sim.IsRifleOut);
            Transform body = _view.transform;
            if (_look.enabled)
            {
                Vector3 eye = body.position + body.up * _tuning.EyeHeight;
                _model.SetPositionAndRotation(eye + _look.WorldLook * _config.ViewPoint, _look.WorldLook);
            }
            else
            {
                Quaternion aim = FrameMath.RotationToWorld(_view.DrawnFrame, SimClock.RenderTick, _sim.Aim);
                _model.SetPositionAndRotation(body.position + body.rotation * _config.BodyPoint, aim);
            }
            DrawShot();
        }

        /// <summary>
        /// Draws the last shot from the barrel to where it ended, for as long as it lasts.
        /// </summary>
        private void DrawShot()
        {
            bool visible = _shotTimeLeft > 0f;
            _tracer.enabled = visible;
            _impact.gameObject.SetActive(visible);
            if (!visible)
                return;
            _shotTimeLeft -= Time.deltaTime;
            Vector3 end = _shotPoint;
            Quaternion rotation = Quaternion.identity;
            FrameMath.ToWorld(_shotFrame, SimClock.RenderTick, ref end, ref rotation);
            _tracer.SetPosition(0, _muzzle.position);
            _tracer.SetPosition(1, end);
            _impact.position = end;
        }
    }
}
