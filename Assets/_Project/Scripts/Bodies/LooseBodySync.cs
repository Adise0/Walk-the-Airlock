using System.Collections.Generic;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;
using WTA.Core;
using WTA.Ships;

namespace WTA.Bodies
{
    /// <summary>
    /// Shows a body that only the server simulates (a crate, a guard) on every client.
    /// Server: after every second tick, sends the body's pose as a <see cref="BodySnapshot"/>.
    /// They go unreliably, because the next one replaces a lost one.
    /// Client: keeps the received snapshots in a short buffer and plays them back a few ticks
    /// late, so there is nearly always a newer one to blend toward. Each tick it puts the kinematic
    /// body at the blended pose, so players bump into it, and <see cref="FrameBodyView"/> draws it.
    /// Until the first snapshot arrives the body and its visual are hidden.
    /// Carried: <see cref="Suspend"/> switches the body off and stops both sending and showing;
    /// whoever carries it draws it. <see cref="Resume"/> lets it loose again.
    /// Predicted: playback is too late for something this player just threw or shot. From then on
    /// (<see cref="Resume"/>, <see cref="Predict"/>) the client runs the same physics on the body
    /// as the server, and on loose bodies next to it. It remembers where the body was at each
    /// tick, so a snapshot is compared with that same tick, not with the present, and only a real
    /// difference is corrected, a bit at a time. Once both lie still, playback takes over.
    /// Replays step the physics again for the players, so a predicted body is frozen during them.
    /// Guards have that switched off: the client can't know what they will do next.
    /// Fixed: <see cref="Fix"/> pins the body in place on this peer, with nothing sent or played
    /// back. The owning component makes sure every peer does it.
    /// The owning component creates the body and calls <see cref="Bind"/>; the body must start
    /// kinematic on clients, with the same mass, shape and damping as on the server.
    /// Sits next to that component.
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
        /// Shortest switch from predicting to playback, in ticks.
        /// </summary>
        private const int MinHandoverTicks = 15;

        /// <summary>
        /// Fastest the switch to playback may move the body, in metres per second.
        /// </summary>
        private const float HandoverSpeed = 0.5f;

        /// <summary>
        /// Client: how many past ticks of a predicted body are kept, about two seconds. A snapshot
        /// older than that isn't compared.
        /// </summary>
        private const int HistoryTicks = 64;

        /// <summary>
        /// Client: ticks a body is predicted at least, so one that hasn't begun to move yet isn't
        /// taken for one that lies still.
        /// </summary>
        private const int MinPredictedTicks = 15;

        /// <summary>
        /// Client: share of the difference to the server corrected per snapshot. ASSUMPTION: 0.2,
        /// which takes most of it away in about half a second.
        /// </summary>
        private const float CorrectionShare = 0.2f;

        /// <summary>
        /// Client: difference to the server, in metres, that is corrected in one go.
        /// </summary>
        private const float MaxEasedError = 3f;

        /// <summary>
        /// Client: differences in position (metres) and rotation (degrees) too small to correct.
        /// They are mostly rounding from sending, and correcting them would keep the body awake.
        /// </summary>
        private const float IgnoredError = 0.01f, IgnoredAngle = 0.5f;

        /// <summary>
        /// Speed (metres per second) and spin (radians per second) below which a body lies still.
        /// </summary>
        private const float StillSpeed = 0.05f;

        /// <summary>
        /// Client: how close, centre to centre in metres, a loose body must be to a predicted one to
        /// be predicted too. ASSUMPTION: 1.6, so crates that touch react to each other.
        /// </summary>
        private const float NeighbourReach = 1.6f;

        /// <summary>
        /// Client: how far ahead a predicted body looks for others, in seconds of its own movement.
        /// </summary>
        private const float NeighbourSeconds = 0.15f;

        /// <summary>
        /// Every loose body on this peer.
        /// </summary>
        private static readonly List<LooseBodySync> _all = new();

        /// <summary>
        /// Clients may simulate this body themselves after a throw or a shot. Off for bodies that
        /// move on their own.
        /// </summary>
        [SerializeField]
        private bool _canPredict = true;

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
        /// Client: the body is simulated here, not played back.
        /// </summary>
        private bool _predicting;

        /// <summary>
        /// Client: the predicted body lies still where the server has it, so playback can take over.
        /// </summary>
        private bool _settled;

        /// <summary>
        /// Client: where a predicted body was after each past tick, oldest first, each in the frame
        /// it was in. Corrections are added to these too, so none is made twice.
        /// </summary>
        private readonly List<BodySnapshot> _history = new();

        /// <summary>
        /// Client: a predicted body is held still while players are replayed.
        /// </summary>
        private bool _frozen;

        /// <summary>
        /// Client: the velocity a frozen body gets back.
        /// </summary>
        private Vector3 _frozenVelocity;

        /// <summary>
        /// Client: the spin a frozen body gets back.
        /// </summary>
        private Vector3 _frozenSpin;

        /// <summary>
        /// Client: how fast playback is moving the body, in its frame.
        /// </summary>
        private Vector3 _playbackVelocity;

        /// <summary>
        /// Client: how fast playback is turning the body, in its frame.
        /// </summary>
        private Vector3 _playbackSpin;

        /// <summary>
        /// Client: ticks left of the switch from predicting to playback.
        /// </summary>
        private int _handoverTicksLeft;

        /// <summary>
        /// Client: ticks the whole switch takes.
        /// </summary>
        private int _handoverTicks = MinHandoverTicks;

        /// <summary>
        /// Client: how far the predicted body was from playback when the switch began.
        /// </summary>
        private Vector3 _handoverPosition;

        /// <summary>
        /// Client: how far the predicted body was turned from playback when the switch began.
        /// </summary>
        private Quaternion _handoverRotation = Quaternion.identity;

        /// <summary>
        /// Client: the server tick that loose bodies were last shown at, or 0 if none were. It is
        /// the same for all of them, give or take a fraction of a tick. Sent along with shots, so
        /// the server knows what the shooter saw.
        /// </summary>
        public static double ShownTick { get; private set; }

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
            StopPredicting();
            _handoverTicksLeft = 0;
            _buffer.Clear();
            _view.Unbind();
            _body.Body.gameObject.SetActive(false);
            _view.gameObject.SetActive(true);
        }

        /// <summary>
        /// The body is loose again, at a pose and velocity in a frame. On the server it simulates
        /// from there; on a client it is predicted.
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
            _playbackVelocity = velocity;
            _playbackSpin = Vector3.zero;
            Predict();
        }

        /// <summary>
        /// Client: simulates the body here from now on, with how it was moving, along with loose
        /// bodies next to it. Does nothing more if it already is. False if it can't be: on the
        /// server, or while the body is carried, fixed or not shown yet, or if
        /// it is a kind that never is.
        /// </summary>
        public bool Predict()
        {
            if (!_canPredict || IsServerStarted || _body == null || !_shown || _suspended || _fixed)
                return false;
            _settled = false;
            if (_predicting)
                return true;
            _predicting = true;
            _history.Clear();
            _buffer.Clear();
            _earliestTick = SimClock.SimTick;
            _handoverTicksLeft = 0;
            _frozenVelocity = _playbackVelocity;
            _frozenSpin = _playbackSpin;
            _frozen = true;
            if (!SimClock.IsReplaying)
                Unfreeze();
            PredictNeighbours(_playbackVelocity);
            return true;
        }

        /// <summary>
        /// Client: goes back to a body that only playback moves.
        /// </summary>
        private void StopPredicting()
        {
            if (!_predicting)
                return;
            _predicting = false;
            _frozen = false;
            _history.Clear();
            _body.Body.isKinematic = true;
        }

        /// <summary>
        /// Client: also predicts loose bodies that a predicted one touches or is about to hit.
        /// Otherwise it would bounce off a body that can't move here but does on the server.
        /// </summary>
        private void PredictNeighbours(Vector3 velocity)
        {
            float reach = NeighbourReach + velocity.magnitude * NeighbourSeconds;
            foreach (LooseBodySync other in _all)
            {
                if (other._predicting || other._body == null || other._body.Frame != _body.Frame)
                    continue;
                if (Vector3.Distance(other._body.Position, _body.Position) < reach)
                    other.Predict();
            }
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
            StopPredicting();
            _handoverTicksLeft = 0;
            _buffer.Clear();
            _body.Body.isKinematic = true;
            _playbackVelocity = Vector3.zero;
            _playbackSpin = Vector3.zero;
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
            _predicting = false;
            _frozen = false;
            _body = null;
        }

        /// <summary>
        /// Hooks into the tick and the replays, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            TimeManager.OnTick += TimeManager_OnTick;
            TimeManager.OnPostTick += TimeManager_OnPostTick;
            PredictionManager.OnPreReconcile += PredictionManager_OnPreReconcile;
            PredictionManager.OnPostReconcile += PredictionManager_OnPostReconcile;
            _all.Add(this);
        }

        /// <summary>
        /// Unhooks from both.
        /// </summary>
        public override void OnStopNetwork()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
            TimeManager.OnPostTick -= TimeManager_OnPostTick;
            PredictionManager.OnPreReconcile -= PredictionManager_OnPreReconcile;
            PredictionManager.OnPostReconcile -= PredictionManager_OnPostReconcile;
            _all.Remove(this);
        }

        /// <summary>
        /// Client: holds a predicted body still before players are replayed.
        /// </summary>
        private void PredictionManager_OnPreReconcile(uint clientTick, uint serverTick)
        {
            if (!_predicting || _frozen)
                return;
            _frozenVelocity = _body.Velocity;
            _frozenSpin = _body.Body.angularVelocity;
            _frozen = true;
            _body.Body.isKinematic = true;
        }

        /// <summary>
        /// Client: lets a predicted body go on after the replays.
        /// </summary>
        private void PredictionManager_OnPostReconcile(uint clientTick, uint serverTick)
        {
            if (_predicting && _frozen)
                Unfreeze();
        }

        /// <summary>
        /// Client: makes the body move by physics, with the velocity and spin kept for it.
        /// </summary>
        private void Unfreeze()
        {
            _frozen = false;
            _body.Body.isKinematic = false;
            _body.SetVelocity(_frozenVelocity);
            _body.Body.angularVelocity = _frozenSpin;
        }

        /// <summary>
        /// Client: before physics runs, moves playback on by one tick and places the body there. A
        /// predicted body instead gets the forces the server gives it, until it has settled.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (IsServerStarted || _body == null || _suspended || _fixed || !SimClock.IsReady)
                return;
            if (_buffer.Count > 0)
                AdvancePlayback();
            if (_predicting && !_settled)
            {
                SimulatePrediction();
                return;
            }
            if (_buffer.Count == 0)
                return;
            BodySnapshot pose = SamplePlayback();
            if (_predicting)
                BeginHandover(pose);
            PlaceBody(ApplyHandover(pose));
        }

        /// <summary>
        /// Client: what the server does to a loose body each tick. A moving one also takes the
        /// bodies in its way along.
        /// </summary>
        private void SimulatePrediction()
        {
            long previousTick = SimClock.SimTick - 1;
            _body.UpdateFrame(previousTick);
            _body.ApplySurroundings(previousTick);
            if (_body.Velocity.magnitude > StillSpeed)
                PredictNeighbours(_body.Velocity);
        }

        /// <summary>
        /// Client: compares a snapshot with where the predicted body was at that same tick, and
        /// moves the body by a share of the difference. The past states since then move along: they
        /// would have been off by the same amount. Also notes when both lie still in one place.
        /// </summary>
        private void Correct(BodySnapshot server)
        {
            int index = _history.FindIndex(state => state.Tick == server.Tick);
            if (index < 0 || _history[index].Ship != _body.Frame)
                return;
            BodySnapshot local = _history[index];
            server = server.InFrame(local.Ship);
            Vector3 offset = server.Position - local.Position;
            Quaternion turn = server.Rotation * Quaternion.Inverse(local.Rotation);
            bool isClose = offset.magnitude < IgnoredError && Quaternion.Angle(server.Rotation, local.Rotation) < IgnoredAngle;
            if (isClose && IsStill(server) && IsStill(local) && IsStill(_history[^1]))
            {
                _settled = _history.Count >= MinPredictedTicks;
                return;
            }
            _settled = false;
            if (isClose)
                return;

            float share = offset.magnitude > MaxEasedError ? 1f : CorrectionShare;
            offset *= share;
            turn = Quaternion.Slerp(Quaternion.identity, turn, share);
            Vector3 velocity = (server.Velocity - local.Velocity) * share;
            Vector3 spin = (server.Spin - local.Spin) * share;
            for (int i = index; i < _history.Count; i++)
            {
                BodySnapshot state = _history[i];
                state.Position += offset;
                state.Rotation = turn * state.Rotation;
                state.Velocity += velocity;
                state.Spin += spin;
                _history[i] = state;
            }
            Vector3 newSpin = _body.Body.angularVelocity + spin;
            _body.Place(_body.Position + offset, turn * _body.Rotation, _body.Velocity + velocity);
            _body.Body.angularVelocity = newSpin;
        }

        /// <summary>
        /// True if a body in this state neither moves nor turns, or hardly.
        /// </summary>
        private static bool IsStill(in BodySnapshot state)
        {
            return state.Velocity.magnitude < StillSpeed && state.Spin.magnitude < StillSpeed;
        }

        /// <summary>
        /// Client: ends predicting and remembers how far the body is from playback's pose, in the
        /// space of the ship that pose is relative to. The body still holds the previous tick's
        /// result, so that tick's ship poses apply. The further apart, the longer the switch takes.
        /// </summary>
        private void BeginHandover(BodySnapshot pose)
        {
            BodySnapshot current = BodySnapshot.Of(_body, SimClock.SimTick - 1).InFrame(pose.Ship);
            StopPredicting();
            _handoverPosition = current.Position - pose.Position;
            _handoverRotation = current.Rotation * Quaternion.Inverse(pose.Rotation);
            float seconds = _handoverPosition.magnitude / HandoverSpeed;
            _handoverTicks = Mathf.Max(MinHandoverTicks, Mathf.CeilToInt(seconds / (float)TimeManager.TickDelta));
            _handoverTicksLeft = _handoverTicks;
        }

        /// <summary>
        /// Client: playback's pose plus what is left of the gap from predicting, one tick less each
        /// time.
        /// </summary>
        private BodySnapshot ApplyHandover(BodySnapshot pose)
        {
            if (_handoverTicksLeft <= 0)
                return pose;
            float left = _handoverTicksLeft / (float)_handoverTicks;
            _handoverTicksLeft--;
            pose.Position += _handoverPosition * left;
            pose.Rotation = Quaternion.Slerp(Quaternion.identity, _handoverRotation, left) * pose.Rotation;
            return pose;
        }

        /// <summary>
        /// After physics: hands the result to the view and, on the server, sends it every
        /// <see cref="SendInterval"/> ticks. A client notes where a predicted body got to.
        /// </summary>
        private void TimeManager_OnPostTick()
        {
            if (_body == null || !_shown)
                return;
            _view.TakeSnapshot();
            if (_predicting)
                RememberState();
            if (IsServerStarted && !_fixed && SimClock.SimTick % SendInterval == 0)
                SendSnapshot(CaptureSnapshot(SimClock.SimTick));
        }

        /// <summary>
        /// Client: adds the predicted body's state to its history and drops the oldest.
        /// </summary>
        private void RememberState()
        {
            _history.Add(BodySnapshot.Of(_body, SimClock.SimTick));
            if (_history.Count > HistoryTicks)
                _history.RemoveAt(0);
        }

        /// <summary>
        /// Server: the body's state at a tick, relative to its own ship or, out in space, to the
        /// nearest one.
        /// </summary>
        private BodySnapshot CaptureSnapshot(long tick)
        {
            BodySnapshot state = BodySnapshot.Of(_body, tick);
            if (!state.Aboard && ShipRegistry.TryGetNearest(state.Position, tick, out ShipRoot nearest, out _))
                return state.InFrame(nearest.ShipId);
            return state;
        }

        /// <summary>
        /// Carries a snapshot to every client, which adds it to its buffer and corrects a predicted
        /// body with it. Snapshots that arrive out of order, while carried or fixed, or from before
        /// the body was let go or shot are dropped.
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
            if (_predicting)
                Correct(snapshot);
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
            ShownTick = _playbackTick;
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
            from = from.InFrame(to.Ship);
            float blend = Mathf.Clamp01((float)((_playbackTick - from.Tick) / (to.Tick - from.Tick)));
            to.Position = Vector3.Lerp(from.Position, to.Position, blend);
            to.Rotation = Quaternion.Slerp(from.Rotation, to.Rotation, blend);
            to.Velocity = Vector3.Lerp(from.Velocity, to.Velocity, blend);
            to.Spin = Vector3.Lerp(from.Spin, to.Spin, blend);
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
            int frame = pose.Aboard ? pose.Ship : FrameMath.World;
            pose.Tick = SimClock.SimTick;
            pose = pose.InFrame(frame);
            _playbackVelocity = pose.Velocity;
            _playbackSpin = pose.Spin;
            if (!_shown)
                SetVisible(true);
            _body.SetFrame(frame);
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
