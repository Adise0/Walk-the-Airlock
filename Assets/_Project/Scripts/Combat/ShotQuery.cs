using UnityEngine;
using WTA.Bodies;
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
    /// Guards are shown late on clients. Given the tick the shooter saw, the server checks the
    /// line against where each guard was then (<see cref="RewindRegistry"/>) instead of where its
    /// body is now. That is plain geometry on a capsule, so no body has to be moved for it.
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
        /// shooter's own body. <paramref name="seenTick"/> is the tick the shooter saw rewindable
        /// bodies at, or 0 to take them where they are.
        /// </summary>
        public static ShotHit Cast(int frame, Vector3 origin, Vector3 direction, float range, long tick, Rigidbody ignore, double seenTick = 0d)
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
            bool rewind = seenTick > 0d;
            foreach (ShipRoot ship in ShipRegistry.All)
            {
                if (!ship.Pose.IsReady)
                    continue;
                Vector3 shipOrigin = origin;
                Quaternion shipAim = aim;
                FrameMath.ToFrame(ship.ShipId, tick, ref shipOrigin, ref shipAim);
                Vector3 shipDirection = shipAim * Vector3.forward;
                if (!TryRaycast(ship.Proxy.PhysicsScene, ship.Proxy.ToProxy(shipOrigin), shipDirection, nearest, ignore, rewind, out RaycastHit hit))
                    continue;
                nearest = hit.distance;
                best.Frame = ship.ShipId;
                best.Point = ship.Proxy.ToShipLocal(hit.point);
                best.Direction = shipDirection;
                best.Body = hit.rigidbody;
            }
            if (TryRaycast(Physics.defaultPhysicsScene, origin, aim * Vector3.forward, nearest, ignore, rewind, out RaycastHit worldHit) && worldHit.distance < nearest - WorldHitAdvantage)
            {
                nearest = worldHit.distance;
                best.Frame = FrameMath.World;
                best.Point = worldHit.point;
                best.Direction = aim * Vector3.forward;
                best.Body = worldHit.rigidbody;
            }
            if (rewind)
                CastRewound(origin, aim, nearest, tick, seenTick, ref best);
            return best;
        }

        /// <summary>
        /// Checks the line, in world space, against every rewindable body where it was at the tick
        /// the shooter saw, and replaces the hit if one is nearer. The past pose is relative to a
        /// ship, so the line is turned into that ship's space as it is now.
        /// </summary>
        private static void CastRewound(Vector3 origin, Quaternion aim, float nearest, long tick, double seenTick, ref ShotHit best)
        {
            foreach (IRewindable rewindable in RewindRegistry.All)
            {
                if (!rewindable.TryGetPast(seenTick, out BodySnapshot past))
                    continue;
                Vector3 from = origin;
                Quaternion localAim = aim;
                FrameMath.ToFrame(past.Ship, tick, ref from, ref localAim);
                Vector3 direction = localAim * Vector3.forward;
                if (!TryHitCapsule(from, direction, nearest, past, rewindable, out float distance))
                    continue;
                nearest = distance;
                best.Frame = past.Ship;
                best.Point = from + direction * distance;
                best.Direction = direction;
                best.Body = rewindable.Body;
            }
        }

        /// <summary>
        /// Where a line enters a capsule: the closest the line comes to the capsule's axis must be
        /// within its radius. The distance is exact for a line square to the axis and a few
        /// centimetres off otherwise, which is fine for a person.
        /// </summary>
        private static bool TryHitCapsule(Vector3 origin, Vector3 direction, float range, in BodySnapshot pose, IRewindable capsule, out float distance)
        {
            Vector3 axis = pose.Rotation * Vector3.up;
            float half = capsule.Height * 0.5f - capsule.Radius;
            Vector3 toOrigin = origin - pose.Position;
            float slant = Vector3.Dot(direction, axis);
            float alongLine = Vector3.Dot(direction, toOrigin);
            float alongAxis = Vector3.Dot(axis, toOrigin);
            float spread = 1f - slant * slant;
            float line = spread > 0.0001f ? (slant * alongAxis - alongLine) / spread : -alongLine;
            float onAxis = Mathf.Clamp(alongAxis + line * slant, -half, half);
            line = Mathf.Clamp(onAxis * slant - alongLine, 0f, range);
            float gap = (toOrigin + direction * line - axis * onAxis).magnitude;
            distance = Mathf.Max(0f, line - Mathf.Sqrt(Mathf.Max(0f, capsule.Radius * capsule.Radius - gap * gap)));
            return gap <= capsule.Radius;
        }

        /// <summary>
        /// The nearest hit in one physics scene that isn't the ignored body, nor, when rewinding, a
        /// body that is checked in the past instead.
        /// </summary>
        private static bool TryRaycast(PhysicsScene scene, Vector3 origin, Vector3 direction, float distance, Rigidbody ignore, bool rewind, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            int count = scene.Raycast(origin, direction, _hits, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].rigidbody == ignore && ignore != null)
                    continue;
                if (rewind && RewindRegistry.Contains(_hits[i].rigidbody))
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
