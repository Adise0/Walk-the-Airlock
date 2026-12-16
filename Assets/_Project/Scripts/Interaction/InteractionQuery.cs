using UnityEngine;
using WTA.Ships;

namespace WTA.Interaction
{
    /// <summary>
    /// Finds what a player is aiming at, without needing colliders on interactables: of those in
    /// range, inside a cone around the view, not behind hull and not being carried, the one closest to the centre of
    /// the view.
    /// Called every frame by the owner's PlayerTargeting. The result is only a wish: the
    /// simulation checks it again on every peer that runs the tick.
    /// </summary>
    public static class InteractionQuery
    {
        /// <summary>
        /// Id meaning "nothing".
        /// </summary>
        public const int NoTarget = -1;

        /// <summary>
        /// Furthest from the view's centre a target can be, in degrees. ASSUMPTION: the spec's
        /// "20° cone" means 20° to each side.
        /// </summary>
        private const float MaxAngle = 20f;

        /// <summary>
        /// Hull this close in front of a point doesn't hide it, in metres, so a point placed right on
        /// a console, or a little inside it, still works.
        /// </summary>
        private const float SurfaceSlack = 0.1f;

        /// <summary>
        /// The best target for an eye in world space, comparing world positions at
        /// <paramref name="renderTick"/> (what the player sees), or null. With
        /// <paramref name="handsFull"/>, things to pick up are left out, so crates already secured
        /// don't get in the way of securing the next one.
        /// </summary>
        public static IInteractable FindTarget(Vector3 eye, Vector3 forward, int viewerFrame, bool handsFull, double renderTick)
        {
            IInteractable best = null;
            float bestAngle = MaxAngle;
            foreach (IInteractable candidate in InteractableRegistry.All)
            {
                if (candidate is IHoldable holdable && (handsFull || holdable.IsCarried))
                    continue;
                Vector3 point = WorldPoint(candidate, renderTick);
                Vector3 toPoint = point - eye;
                if (toPoint.sqrMagnitude > candidate.Range * candidate.Range)
                    continue;
                float angle = Vector3.Angle(forward, toPoint);
                if (angle > bestAngle || !HasLineOfSight(eye, point, viewerFrame, candidate.Frame, renderTick))
                    continue;
                best = candidate;
                bestAngle = angle;
            }
            return best;
        }

        /// <summary>
        /// An interactable's use point in world space at a tick.
        /// </summary>
        public static Vector3 WorldPoint(IInteractable interactable, double tick)
        {
            Vector3 point = interactable.FramePoint;
            Quaternion rotation = Quaternion.identity;
            FrameMath.ToWorld(interactable.Frame, tick, ref point, ref rotation);
            return point;
        }

        /// <summary>
        /// True if no hull stands between two world points. It asks the target's ship, or the
        /// viewer's if the target is loose in space; with neither on a ship there is no hull to
        /// check. ASSUMPTION: the other ship never stands in between, as the ships stay metres
        /// apart and ranges are short.
        /// </summary>
        private static bool HasLineOfSight(Vector3 eye, Vector3 point, int viewerFrame, int targetFrame, double tick)
        {
            int frame = targetFrame != FrameMath.World ? targetFrame : viewerFrame;
            if (frame == FrameMath.World || !ShipRegistry.TryGet(frame, out ShipRoot ship))
                return true;
            Quaternion rotation = Quaternion.identity;
            FrameMath.ToFrame(frame, tick, ref eye, ref rotation);
            FrameMath.ToFrame(frame, tick, ref point, ref rotation);
            return ship.Zones.HasLineOfSight(eye, Vector3.MoveTowards(point, eye, SurfaceSlack));
        }
    }
}
