using UnityEngine;
using WTA.Ships;

namespace WTA.Combat
{
    /// <summary>
    /// Finds what an instant shot hits, across every frame. Bodies aboard a ship live in that
    /// ship's own physics scene and bodies in space in the main one, so the same line is checked
    /// in each, in that frame's space, and the nearest hit wins. That lets someone in space shoot
    /// through an open door at someone inside.
    /// Plain and static. The server asks it for the real hit; the shooter's client asks it for the
    /// tracer it shows at once.
    /// New in the slice.
    /// </summary>
    public static class ShotQuery
    {
        /// <summary>
        /// Most colliders one line can cross in one frame.
        /// </summary>
        private const int MaxHits = 64;

        /// <summary>
        /// How much nearer a hit in the main scene must be to beat one aboard a ship, in metres.
        /// The main scene has a copy of every hull too; on a tie the ship's own frame is wanted, so
        /// the mark moves with the ship.
        /// </summary>
        private const float WorldHitAdvantage = 0.1f;

        /// <summary>
        /// Reused buffer for the rays.
        /// </summary>
        private static readonly RaycastHit[] _hits = new RaycastHit[MaxHits];

        /// <summary>
        /// Follows a line from a point in a frame. <paramref name="tick"/> is the tick whose result
        /// the bodies hold, which gives the ships' poses. <paramref name="ignore"/> is the
        /// shooter's own body.
        /// </summary>
        public static ShotHit Cast(int frame, Vector3 origin, Vector3 direction, float range, long tick, Rigidbody ignore)
        {
            ShotHit best = new()
            {
                Frame = frame,
                Point = origin + direction * range,
                Direction = direction,
            };
            Quaternion aim = Quaternion.FromToRotation(Vector3.forward, direction);
            FrameMath.ToWorld(frame, tick, ref origin, ref aim);
            float nearest = range;
            foreach (ShipRoot ship in ShipRegistry.All)
            {
                if (!ship.Pose.IsReady)
                    continue;
                Vector3 shipOrigin = origin;
                Quaternion shipAim = aim;
                FrameMath.ToFrame(ship.ShipId, tick, ref shipOrigin, ref shipAim);
                Vector3 shipDirection = shipAim * Vector3.forward;
                if (!TryRaycast(ship.Proxy.PhysicsScene, ship.Proxy.ToProxy(shipOrigin), shipDirection, nearest, ignore, out RaycastHit hit))
                    continue;
                nearest = hit.distance;
                best.Frame = ship.ShipId;
                best.Point = ship.Proxy.ToShipLocal(hit.point);
                best.Direction = shipDirection;
                best.Body = hit.rigidbody;
            }
            if (TryRaycast(Physics.defaultPhysicsScene, origin, aim * Vector3.forward, nearest, ignore, out RaycastHit worldHit) && worldHit.distance < nearest - WorldHitAdvantage)
            {
                best.Frame = FrameMath.World;
                best.Point = worldHit.point;
                best.Direction = aim * Vector3.forward;
                best.Body = worldHit.rigidbody;
            }
            return best;
        }

        /// <summary>
        /// The nearest hit in one physics scene that isn't the ignored body.
        /// </summary>
        private static bool TryRaycast(PhysicsScene scene, Vector3 origin, Vector3 direction, float distance, Rigidbody ignore, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            int count = scene.Raycast(origin, direction, _hits, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].rigidbody == ignore && ignore != null)
                    continue;
                if (found && _hits[i].distance >= nearest.distance)
                    continue;
                nearest = _hits[i];
                found = true;
            }
            return found;
        }
    }
}
