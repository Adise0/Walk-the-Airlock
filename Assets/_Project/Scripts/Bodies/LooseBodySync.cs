using System.Collections.Generic;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;
using WTA.Core;
using WTA.Ships;

namespace WTA.Bodies
{
    /// <summary>
    /// Shows a body that only the server simulates (a crate, later a guard) on every client.
    /// Server: after every second tick, sends the body's pose as a <see cref="BodySnapshot"/>.
    /// They go unreliably, because the next one replaces a lost one.
    /// Client: keeps the received snapshots in a short buffer and plays them back a few ticks
    /// late, so there is nearly always a newer one to blend toward. Each tick it puts the kinematic
    /// body at the blended pose, so players bump into it, and <see cref="FrameBodyView"/> draws it.
    /// Until the first snapshot arrives the body and its visual are hidden.
    /// Carried: <see cref="Suspend"/> switches the body off and stops both sending and showing;
    /// whoever carries it draws it. <see cref="Resume"/> lets it loose again. The server's
    /// snapshots of that only arrive later, so a client first coasts: it flies the body itself
    /// from the release pose and velocity, stopping at the first thing it hits. Once playback has
    /// reached the release, the gap between the two fades out over <see cref="HandoverTicks"/>.
    /// Fixed: <see cref="Fix"/> pins the body in place on this peer, with nothing sent or played
    /// back. The owning component makes sure every peer does it.
    /// The owning component creates the body and calls <see cref="Bind"/>; it must make the body
    /// kinematic on clients. Sits next to that component.
    /// New in the slice: the PoC had no loose bodies. FishNet's NetworkTransform can't be used,
    /// because it knows nothing about ship frames.
    /// </summary>
    public class LooseBodySync : NetworkBehaviour
    {
        /// <summary>
        /// Ticks between two snapshots: 15 per second at 30 ticks per second.
        /// </summary>
        private const long SendInterval = 2;

        /// <summary>
        /// How far playback stays behind the newest snapshot, in ticks. ASSUMPTION: 4, two send
        /// intervals, so one lost snapshot doesn't show.
        /// </summary>
        private const double PlaybackDelay = 4d;

        /// <summary>
        /// Share of the playback timing error corrected per tick. Small, so uneven arrival doesn't
        /// show as uneven speed.
        /// </summary>
        private const double PlaybackCorrection = 0.05d;

        /// <summary>
        /// Playback timing error, in ticks, past which playback jumps to where it should be.
        /// </summary>
        private const double MaxPlaybackError = 15d;

        /// <summary>
        /// Ticks the switch from coasting to playback takes. Playback runs about 0.2 s late, so a
        /// thrown crate is a metre or so behind where it coasted to. ASSUMPTION: half a second, so
        /// it only seems to slow down a little; the spec's 0.2 s would pull it backwards.
        /// </summary>
        private const int HandoverTicks = 15;

        /// <summary>
        /// Client: received snapshots, oldest first. The first is the one being blended from.
        /// </summary>
        private readonly List<BodySnapshot> _buffer = new();

        /// <summary>
        /// The body sent or shown, or null when not bound.
        /// </summary>
        private FrameBody _body;

        /// <summary>
        /// Draws the body.
        /// </summary>
        private FrameBodyView _view;

        /// <summary>
        /// Client: the server tick being shown, with a fraction.
        /// </summary>
        private double _playbackTick;

        /// <summary>
        /// Client: the body has been placed at least once.
        /// </summary>
        private bool _shown;

        /// <summary>
        /// The body is being carried, so there is nothing to send or show.
        /// </summary>
        private bool _suspended;

        /// <summary>
        /// The body is pinned in place.
        /// </summary>
        private bool _fixed;

        /// <summary>
        /// Client: snapshots before this tick are ignored, as they are from before the release.
        /// </summary>
        private long _earliestTick = long.MinValue;

        /// <summary>
        /// Client: flying the body from its release, until playback reaches it.
        /// </summary>
        private bool _coasting;

        /// <summary>
        /// Client: the coasting body's velocity, in its frame.
        /// </summary>
        private Vector3 _coastVelocity;

        /// <summary>
        /// Client: ticks left of the switch from coasting to playback.
        /// </summary>
        private int _handoverTicksLeft;

        /// <summary>
        /// Client: how far coasting had got from playback when the switch began.
        /// </summary>
        private Vector3 _handoverPosition;

        /// <summary>
        /// Client: how far coasting had turned from playback when the switch began.
        /// </summary>
        private Quaternion _handoverRotation = Quaternion.identity;

        /// <inheritdoc cref="_fixed"/>
        public bool IsFixed => _fixed;

        /// <summary>
        /// Starts sending (server) or showing (client) a body. On the server the body must already
        /// be at its starting pose.
        /// </summary>
        public void Bind(FrameBody body, FrameBodyView view)
        {
            _body = body;
            _view = view;
            _buffer.Clear();
            _shown = IsServerStarted;
            SetVisible(_shown);
            if (_shown)
                _view.Bind(_body);
        }

        /// <summary>
        /// The body is now carried: switches it off and leaves the visual to the carrier. Does
        /// nothing if it already is.
        /// </summary>
        public void Suspend()
        {
            if (_suspended || _body == null)
                return;
            _suspended = true;
            _fixed = false;
            _shown = false;
            _coasting = false;
            _handoverTicksLeft = 0;
            _buffer.Clear();
            _view.Unbind();
            _body.Body.gameObject.SetActive(false);
            _view.gameObject.SetActive(true);
        }

        /// <summary>
        /// The body is loose again, at a pose and velocity in a frame. On the server it simulates
        /// from there; on a client it coasts until the server's snapshots take over.
        /// </summary>
        public void Resume(int frame, Pose pose, Vector3 velocity)
        {
            if (!_suspended || _body == null)
                return;
            _suspended = false;
            _body.Body.isKinematic = !IsServerStarted;
            _body.Body.gameObject.SetActive(true);
            _body.SetFrame(frame);
            _body.Place(pose.position, pose.rotation, velocity);
            _view.BindFromHere(_body);
            _shown = true;
            if (IsServerStarted)
                return;
            _coasting = true;
            _coastVelocity = velocity;
            _earliestTick = SimClock.SimTick;
        }

        /// <summary>
        /// Pins the body at a pose in a frame: solid, but nothing moves it. The drawing eases there
        /// from wherever it was, unless it wasn't visible yet.
        /// </summary>
        public void Fix(int frame, Pose pose)
        {
            if (_body == null)
                return;
            bool wasVisible = _shown || _suspended;
            _fixed = true;
            _suspended = false;
            _coasting = false;
            _handoverTicksLeft = 0;
            _buffer.Clear();
            _body.Body.isKinematic = true;
            SetVisible(true);
            _body.SetFrame(frame);
            _body.Place(pose.position, pose.rotation, Vector3.zero);
            if (wasVisible)
                _view.BindFromHere(_body);
            else
                _view.Bind(_body);
            _shown = true;
        }

        /// <summary>
        /// Client: the body is no longer pinned on the server. It stays where it is until new
        /// snapshots move it.
        /// </summary>
        public void Unfix()
        {
            _fixed = false;
        }

        /// <summary>
        /// Stops sending or showing. Called before the owner destroys the body.
        /// </summary>
        public void Unbind()
        {
            if (_view != null)
                _view.Unbind();
            _body = null;
        }

        /// <summary>
        /// Hooks into the tick, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            TimeManager.OnTick += TimeManager_OnTick;
            TimeManager.OnPostTick += TimeManager_OnPostTick;
        }

        /// <summary>
        /// Unhooks from the tick.
        /// </summary>
        public override void OnStopNetwork()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
            TimeManager.OnPostTick -= TimeManager_OnPostTick;
        }

        /// <summary>
        /// Client: moves playback on by one tick and places the body there, before physics runs.
        /// While coasting, playback still advances, and takes over once it reaches the first
        /// snapshot since the release.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (IsServerStarted || _body == null || _suspended || _fixed || !SimClock.IsReady)
                return;
            if (_buffer.Count > 0)
                AdvancePlayback();
            if (_coasting && (_buffer.Count == 0 || _playbackTick < _buffer[0].Tick))
            {
                Coast();
                return;
            }
            if (_buffer.Count == 0)
                return;
            BodySnapshot pose = SamplePlayback();
            if (_coasting)
                BeginHandover(pose);
            PlaceBody(ApplyHandover(pose));
        }

        /// <summary>
        /// Client: flies the body on for one tick, with what its surroundings do to it. It stops
        /// where it would hit something; the real bounce comes from the server. Frame changes are
        /// left to the server too, as coasting is too short to get far.
        /// </summary>
        private void Coast()
        {
            float delta = (float)TimeManager.TickDelta;
            _coastVelocity += _body.GetSurroundingAcceleration(SimClock.SimTick - 1, _coastVelocity) * delta;
            float distance = _coastVelocity.magnitude * delta;
            if (distance < 0.0001f)
                return;
            Vector3 direction = _coastVelocity.normalized;
            if (_body.Body.SweepTest(direction, out RaycastHit hit, distance, QueryTriggerInteraction.Ignore))
            {
                distance = hit.distance;
                _coastVelocity = Vector3.zero;
            }
            _body.Place(_body.Position + direction * distance, _body.Rotation, Vector3.zero);
        }

        /// <summary>
        /// Client: ends coasting and remembers how far the body is from playback's pose, in the
        /// space of the ship that pose is relative to. The body still holds the previous tick's
        /// result, so that tick's ship poses apply.
        /// </summary>
        private void BeginHandover(BodySnapshot pose)
        {
            long previousTick = SimClock.SimTick - 1;
            Vector3 position = _body.Position;
            Quaternion rotation = _body.Rotation;
            if (_body.Frame != pose.Ship)
            {
                FrameMath.ToWorld(_body.Frame, previousTick, ref position, ref rotation);
                FrameMath.ToFrame(pose.Ship, previousTick, ref position, ref rotation);
            }
            _coasting = false;
            _handoverTicksLeft = HandoverTicks;
            _handoverPosition = position - pose.Position;
            _handoverRotation = rotation * Quaternion.Inverse(pose.Rotation);
        }

        /// <summary>
        /// Client: playback's pose plus what is left of the gap from coasting, one tick less each
        /// time.
        /// </summary>
        private BodySnapshot ApplyHandover(BodySnapshot pose)
        {
            if (_handoverTicksLeft <= 0)
                return pose;
            float left = _handoverTicksLeft / (float)HandoverTicks;
            _handoverTicksLeft--;
            pose.Position += _handoverPosition * left;
            pose.Rotation = Quaternion.Slerp(Quaternion.identity, _handoverRotation, left) * pose.Rotation;
            return pose;
        }

        /// <summary>
        /// After physics: hands the result to the view and, on the server, sends it every
        /// <see cref="SendInterval"/> ticks.
        /// </summary>
        private void TimeManager_OnPostTick()
        {
            if (_body == null || !_shown)
                return;
            _view.TakeSnapshot();
            if (IsServerStarted && !_fixed && SimClock.SimTick % SendInterval == 0)
                SendSnapshot(CaptureSnapshot(SimClock.SimTick));
        }

        /// <summary>
        /// Server: the body's pose at a tick, relative to its own ship or, out in space, to the
        /// nearest one.
        /// </summary>
        private BodySnapshot CaptureSnapshot(long tick)
        {
            Vector3 position = _body.Position;
            Quaternion rotation = _body.Rotation;
            bool aboard = _body.Ship != null;
            int ship = _body.Frame;
            if (!aboard && ShipRegistry.TryGetNearest(position, tick, out ShipRoot nearest, out _))
            {
                ship = nearest.ShipId;
                FrameMath.ToFrame(ship, tick, ref position, ref rotation);
            }
            return new BodySnapshot
            {
                Tick = tick,
                Ship = ship,
                Aboard = aboard,
                Position = position,
                Rotation = rotation,
            };
        }

        /// <summary>
        /// Carries a snapshot to every client, which adds it to its buffer. Snapshots that arrive
        /// out of order, while carried or fixed, or from before the last release are dropped.
        /// </summary>
        [ObserversRpc]
        private void SendSnapshot(BodySnapshot snapshot, Channel channel = Channel.Unreliable)
        {
            if (IsServerStarted || _body == null || _suspended || _fixed || snapshot.Tick < _earliestTick)
                return;
            if (_buffer.Count > 0 && snapshot.Tick <= _buffer[^1].Tick)
                return;
            if (_buffer.Count == 0)
                _playbackTick = snapshot.Tick - PlaybackDelay;
            _buffer.Add(snapshot);
        }

        /// <summary>
        /// Moves playback one tick on and nudges it toward <see cref="PlaybackDelay"/> behind the
        /// newest snapshot, then drops the snapshots it has passed, keeping the one it is blending
        /// from.
        /// </summary>
        private void AdvancePlayback()
        {
            _playbackTick += 1d;
            double error = _buffer[^1].Tick - PlaybackDelay - _playbackTick;
            bool jump = error > MaxPlaybackError || error < -MaxPlaybackError;
            _playbackTick += jump ? error : error * PlaybackCorrection;
            while (_buffer.Count > 1 && _buffer[1].Tick <= _playbackTick)
                _buffer.RemoveAt(0);
        }

        /// <summary>
        /// The pose at the playback tick, blended between the two snapshots around it. With only
        /// one snapshot, or before the first, it's the oldest one. If the two are relative to
        /// different ships, the older is first turned into the newer one's space.
        /// </summary>
        private BodySnapshot SamplePlayback()
        {
            BodySnapshot from = _buffer[0];
            if (_buffer.Count == 1)
                return from;
            BodySnapshot to = _buffer[1];
            if (from.Ship != to.Ship)
            {
                FrameMath.ToWorld(from.Ship, from.Tick, ref from.Position, ref from.Rotation);
                FrameMath.ToFrame(to.Ship, from.Tick, ref from.Position, ref from.Rotation);
            }
            float blend = Mathf.Clamp01((float)((_playbackTick - from.Tick) / (to.Tick - from.Tick)));
            to.Position = Vector3.Lerp(from.Position, to.Position, blend);
            to.Rotation = Quaternion.Slerp(from.Rotation, to.Rotation, blend);
            return to;
        }

        /// <summary>
        /// Puts the body at a pose relative to a ship: straight into that ship's frame if aboard,
        /// otherwise into the world next to where the ship is this tick. The first time, it also
        /// makes the body visible there.
        /// </summary>
        private void PlaceBody(BodySnapshot pose)
        {
            if (!FrameMath.TryGetPose(pose.Ship, SimClock.SimTick, out _, out _))
                return;
            if (!pose.Aboard)
                FrameMath.ToWorld(pose.Ship, SimClock.SimTick, ref pose.Position, ref pose.Rotation);
            if (!_shown)
                SetVisible(true);
            _body.SetFrame(pose.Aboard ? pose.Ship : FrameMath.World);
            _body.Place(pose.Position, pose.Rotation, Vector3.zero);
            if (_shown)
                return;
            _shown = true;
            _view.Bind(_body);
        }

        /// <summary>
        /// Turns the physics body and the visual on or off together.
        /// </summary>
        private void SetVisible(bool visible)
        {
            _body.Body.gameObject.SetActive(visible);
            _view.gameObject.SetActive(visible);
        }
    }
}
