using System;
using UnityEngine;
using WTA.Core;
using WTA.Ships;

namespace WTA.Bodies
{
    /// <summary>
    /// Draws a <see cref="FrameBody"/> smoothly between ticks by moving this object's transform.
    /// It keeps two snapshots (frame, position, rotation in frame space): the previous and the
    /// latest tick result. Every frame it blends between them by the tick fraction:
    /// - Same frame in both: blend in frame space, then place the result on the ship as drawn at
    ///   <see cref="SimClock.RenderTick"/>, so a body on a deck moves exactly with the deck.
    /// - Different frames (it just boarded or left a ship): turn both into world space at the
    ///   render tick, then blend, so the change doesn't jump.
    /// The owner calls <see cref="TakeSnapshot"/> after each tick and <see cref="RetakeLatest"/>
    /// after a reconcile (replays may have corrected the latest result). <see cref="Drawn"/> fires
    /// after the body is placed, so the owner's camera follows the drawn body in the same frame.
    /// Sits on the visible object of a player, crate or guard. Shared by all of them.
    /// Replaces the PoC's ShipPlayer snapshots, LateUpdate and ToWorld.
    /// </summary>
    public class FrameBodyView : MonoBehaviour
    {
        /// <summary>
        /// One tick result, in its frame's space.
        /// </summary>
        private struct Snapshot
        {
            /// <summary>
            /// The frame the body was in.
            /// </summary>
            public int Frame;

            /// <summary>
            /// Position in that frame.
            /// </summary>
            public Vector3 Position;

            /// <summary>
            /// Rotation in that frame.
            /// </summary>
            public Quaternion Rotation;
        }

        /// <summary>
        /// Raised at the end of LateUpdate, once the body has been drawn this frame.
        /// </summary>
        public event Action Drawn;

        /// <summary>
        /// The body being drawn.
        /// </summary>
        private FrameBody _body;

        /// <summary>
        /// The tick result before the latest.
        /// </summary>
        private Snapshot _previous;

        /// <summary>
        /// The latest tick result.
        /// </summary>
        private Snapshot _latest;

        /// <summary>
        /// The frame of the latest snapshot: the frame the drawn body is (about to be) in.
        /// </summary>
        public int DrawnFrame => _latest.Frame;

        /// <summary>
        /// The drawn body's rotation in <see cref="DrawnFrame"/>'s space this frame.
        /// </summary>
        public Quaternion DrawnRotationInFrame => _previous.Frame == _latest.Frame
            ? Quaternion.Slerp(_previous.Rotation, _latest.Rotation, SimClock.TickFraction)
            : _latest.Rotation;

        /// <summary>
        /// Starts drawing a body, with both snapshots set to its current state so nothing blends
        /// in from a stale pose.
        /// </summary>
        public void Bind(FrameBody body)
        {
            _body = body;
            _latest = Capture();
            _previous = _latest;
        }

        /// <summary>
        /// Stops drawing.
        /// </summary>
        public void Unbind()
        {
            _body = null;
        }

        /// <summary>
        /// Shifts the latest snapshot to previous and captures the body as the new latest. Called
        /// by the owner after each tick.
        /// </summary>
        public void TakeSnapshot()
        {
            if (_body == null)
                return;
            _previous = _latest;
            _latest = Capture();
        }

        /// <summary>
        /// Recaptures the latest snapshot without shifting. Called after a reconcile.
        /// </summary>
        public void RetakeLatest()
        {
            if (_body != null)
                _latest = Capture();
        }

        /// <summary>
        /// Places this transform at the blended body pose, then raises <see cref="Drawn"/>.
        /// </summary>
        private void LateUpdate()
        {
            if (_body == null || !SimClock.IsReady)
                return;
            float alpha = SimClock.TickFraction;
            double renderTick = SimClock.RenderTick;
            Vector3 position;
            Quaternion rotation;
            if (_previous.Frame == _latest.Frame)
            {
                position = Vector3.Lerp(_previous.Position, _latest.Position, alpha);
                rotation = Quaternion.Slerp(_previous.Rotation, _latest.Rotation, alpha);
                FrameMath.ToWorld(_latest.Frame, renderTick, ref position, ref rotation);
            }
            else
            {
                Vector3 fromPosition = _previous.Position;
                Quaternion fromRotation = _previous.Rotation;
                FrameMath.ToWorld(_previous.Frame, renderTick, ref fromPosition, ref fromRotation);
                Vector3 toPosition = _latest.Position;
                Quaternion toRotation = _latest.Rotation;
                FrameMath.ToWorld(_latest.Frame, renderTick, ref toPosition, ref toRotation);
                position = Vector3.Lerp(fromPosition, toPosition, alpha);
                rotation = Quaternion.Slerp(fromRotation, toRotation, alpha);
            }
            transform.SetPositionAndRotation(position, rotation);
            Drawn?.Invoke();
        }

        /// <summary>
        /// The body's current state as a snapshot.
        /// </summary>
        private Snapshot Capture()
        {
            return new Snapshot
            {
                Frame = _body.Frame,
                Position = _body.Position,
                Rotation = _body.Rotation,
            };
        }
    }
}
