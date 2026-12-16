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
    /// Corrections: when a reconcile moves the latest result, the drawn pose doesn't jump. The
    /// correction becomes a visual offset (frame space) that fades out over
    /// <see cref="CorrectionEaseSeconds"/>. A correction bigger than
    /// <see cref="MaxEasedCorrection"/> snaps instead, since easing it would look like sliding.
    /// Only the drawing is offset; the body itself is always exactly where the simulation put it.
    /// ASSUMPTION: a correction that changes the frame, or a frame change with an offset still
    /// fading, snaps. Both are rare, and the offset is meaningless across frames.
    /// Sits on the visible object of a player, crate or guard. Shared by all of them.
    /// Replaces the PoC's ShipPlayer snapshots, LateUpdate and ToWorld; FishNet's own graphical
    /// smoother can't be used because it smooths in world space toward the NetworkObject's
    /// transform, which never carries the body.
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
        /// Time constant of the correction fade, in seconds: after this long about a third of a
        /// correction is left, after three times this about 5%. ASSUMPTION: 0.1 s.
        /// </summary>
        [SerializeField, Min(0.01f)]
        private float _correctionEaseSeconds = 0.1f;

        /// <summary>
        /// Largest correction that eases, in metres; anything bigger snaps. ASSUMPTION: 1.5 m,
        /// above a full jump's height (about 0.8 m) so a late jump eases in.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _maxEasedCorrection = 1.5f;

        /// <summary>
        /// The render tick everything on screen was last drawn at. Shared by all views, as they
        /// all draw in the same frame.
        /// </summary>
        private static double _lastDrawnTick;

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
        /// Position offset still fading out from past corrections, in the latest frame's space.
        /// </summary>
        private Vector3 _offsetPosition;

        /// <summary>
        /// Rotation offset still fading out from past corrections, applied on top of the blended
        /// rotation, in the latest frame's space.
        /// </summary>
        private Quaternion _offsetRotation = Quaternion.identity;

        /// <inheritdoc cref="_correctionEaseSeconds"/>
        public float CorrectionEaseSeconds => _correctionEaseSeconds;

        /// <inheritdoc cref="_maxEasedCorrection"/>
        public float MaxEasedCorrection => _maxEasedCorrection;

        /// <summary>
        /// The frame of the latest snapshot: the frame the drawn body is (about to be) in.
        /// </summary>
        public int DrawnFrame => _latest.Frame;

        /// <summary>
        /// The drawn body's rotation in <see cref="DrawnFrame"/>'s space this frame, correction
        /// offset included.
        /// </summary>
        public Quaternion DrawnRotationInFrame => _previous.Frame == _latest.Frame
            ? _offsetRotation * Quaternion.Slerp(_previous.Rotation, _latest.Rotation, SimClock.TickFraction)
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
            ClearOffset();
        }

        /// <summary>
        /// Starts drawing a body, but eases in from wherever this object is drawn now instead of
        /// jumping to the body. For a crate leaving someone's hands. This object still stands
        /// where the last frame drew it, so that frame's ship pose applies.
        /// </summary>
        public void BindFromHere(FrameBody body)
        {
            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;
            Bind(body);
            FrameMath.ToFrame(_latest.Frame, _lastDrawnTick, ref position, ref rotation);
            _offsetPosition = position - _latest.Position;
            _offsetRotation = rotation * Quaternion.Inverse(_latest.Rotation);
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
            if (_latest.Frame != _previous.Frame)
                ClearOffset();
        }

        /// <summary>
        /// Recaptures the latest snapshot without shifting. Called after a reconcile. A small
        /// correction is moved into the fading offset, a big one snaps.
        /// </summary>
        public void RetakeLatest()
        {
            if (_body == null)
                return;
            Snapshot corrected = Capture();
            if (corrected.Frame != _latest.Frame || _previous.Frame != _latest.Frame)
                Snap(corrected);
            else if ((_latest.Position - corrected.Position + _offsetPosition).magnitude > _maxEasedCorrection)
                Snap(corrected);
            else
                Ease(corrected);
        }

        /// <summary>
        /// Takes a correction without moving what is drawn: both snapshots move by the correction
        /// (so the blend between them keeps its shape), and the offset grows by the opposite, so
        /// snapshots plus offset still draw the old pose. The offset then fades out in LateUpdate.
        /// </summary>
        private void Ease(Snapshot corrected)
        {
            Vector3 deltaPosition = corrected.Position - _latest.Position;
            Quaternion deltaRotation = corrected.Rotation * Quaternion.Inverse(_latest.Rotation);
            _previous.Position += deltaPosition;
            _previous.Rotation = deltaRotation * _previous.Rotation;
            _offsetPosition -= deltaPosition;
            _offsetRotation *= Quaternion.Inverse(deltaRotation);
            _latest = corrected;
        }

        /// <summary>
        /// Takes a correction by jumping to it: no offset and nothing to blend from.
        /// </summary>
        private void Snap(Snapshot corrected)
        {
            _latest = corrected;
            _previous = corrected;
            ClearOffset();
        }

        /// <summary>
        /// Drops any correction still fading out.
        /// </summary>
        private void ClearOffset()
        {
            _offsetPosition = Vector3.zero;
            _offsetRotation = Quaternion.identity;
        }

        /// <summary>
        /// Fades the correction offset toward zero by the time since the last frame.
        /// </summary>
        private void FadeOffset()
        {
            float keep = Mathf.Exp(-Time.deltaTime / _correctionEaseSeconds);
            _offsetPosition *= keep;
            _offsetRotation = Quaternion.Slerp(Quaternion.identity, _offsetRotation, keep);
        }

        /// <summary>
        /// Places this transform at the blended body pose plus the fading correction offset, then
        /// raises <see cref="Drawn"/>.
        /// </summary>
        private void LateUpdate()
        {
            if (_body == null || !SimClock.IsReady)
                return;
            float alpha = SimClock.TickFraction;
            double renderTick = SimClock.RenderTick;
            _lastDrawnTick = renderTick;
            Vector3 position;
            Quaternion rotation;
            if (_previous.Frame == _latest.Frame)
            {
                FadeOffset();
                position = Vector3.Lerp(_previous.Position, _latest.Position, alpha) + _offsetPosition;
                rotation = _offsetRotation * Quaternion.Slerp(_previous.Rotation, _latest.Rotation, alpha);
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
