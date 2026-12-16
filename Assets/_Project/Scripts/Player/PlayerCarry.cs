using UnityEngine;
using WTA.Bodies;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// The hands of a player: where a carried thing is, whether it fits there when let go,
    /// where it would be secured, and showing it there. What is carried is decided by PlayerSim (its predicted held id); this
    /// only follows it. Once per tick PlayerSim reports the held id, and this tells the carryable
    /// when it is taken, let go or secured. Each frame it draws it: low in the owner's view, or in front of
    /// the body for everyone else.
    /// A carried thing has no collider, so it can poke into walls; letting go is refused there.
    /// Sits on the player prefab, active on every peer.
    /// New in the slice: the PoC had nothing to carry.
    /// </summary>
    public class PlayerCarry : MonoBehaviour
    {
        /// <summary>
        /// Most colliders the room check looks at.
        /// </summary>
        private const int MaxOverlaps = 32;

        /// <summary>
        /// How far something may overlap its surroundings and still fit, in metres, so a crate just
        /// touching a wall can be let go.
        /// </summary>
        private const float FitSlack = 0.03f;

        /// <summary>
        /// How far off the surface the check for hull in the way of securing starts, in metres, so
        /// it doesn't hit the surface itself.
        /// </summary>
        private const float SurfaceGap = 0.05f;

        /// <summary>
        /// Reused buffer for the room check.
        /// </summary>
        private static readonly Collider[] _overlaps = new Collider[MaxOverlaps];

        /// <summary>
        /// The player these hands belong to.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// Where carried things are held.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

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
        /// Id of what is shown in the hands, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        private int _shownId = InteractionQuery.NoTarget;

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
        /// Finds a carried thing by its held id. False for empty hands, or if it isn't on this
        /// peer.
        /// </summary>
        public static bool TryGetHeld(int heldId, out ICarryable held)
        {
            held = InteractableRegistry.TryGet(heldId, out IInteractable interactable) ? interactable as ICarryable : null;
            return held != null;
        }

        /// <summary>
        /// Where something let go ends up: in front of the body, turned like the body, in the
        /// body's frame. It is just clear of the player's own capsule.
        /// </summary>
        public Pose GetReleasePose(FrameBody body)
        {
            return new Pose(body.Position + body.Rotation * _tuning.CarryPoint, body.Rotation);
        }

        /// <summary>
        /// Where something falls out of a dead player's hands: in front of them, or beside or
        /// behind them if there is no room there. If it fits nowhere, the middle of the body,
        /// which is sure to be clear of walls.
        /// </summary>
        public Pose FindDropPose(FrameBody body, ICarryable held)
        {
            for (int turn = 0; turn < 4; turn++)
            {
                Quaternion rotation = body.Rotation * Quaternion.Euler(0f, 90f * turn, 0f);
                if (HasRoom(body, held, rotation))
                    return new Pose(body.Position + rotation * _tuning.CarryPoint, rotation);
            }
            return new Pose(body.Position, body.Rotation);
        }

        /// <summary>
        /// True if a held thing fits where it would be let go, with no hull, crate or other player
        /// in the way. The thing itself doesn't count: when the owner replays the tick they let
        /// go in, it is already loose right there.
        /// </summary>
        public bool HasRoom(FrameBody body, ICarryable held)
        {
            return HasRoom(body, held, body.Rotation);
        }

        /// <summary>
        /// The same, with the hands turned another way than the body.
        /// </summary>
        private bool HasRoom(FrameBody body, ICarryable held, Quaternion frameRotation)
        {
            Rigidbody own = body.Body;
            Quaternion rotation = body.Ship == null ? frameRotation : body.Ship.Proxy.ToProxy(frameRotation);
            Vector3 centre = own.position + rotation * _tuning.CarryPoint;
            Vector3 halfExtents = Vector3.one * (held.Size * 0.5f - FitSlack);
            int count = body.Scene.OverlapBox(centre, halfExtents, _overlaps, rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_overlaps[i].attachedRigidbody != own && !held.Owns(_overlaps[i]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Where a held thing would be secured: on the crew ship's hull where the player looks,
        /// inside or outside, lying flat on it. The pose is in the body's frame, which
        /// must be the crew ship's. False if there is no such hull in reach, if it is a door, which
        /// would move away from under it, or (with
        /// <paramref name="blocked"/>) if another crate or a player, the carrier included, is in
        /// the way. Hull may overlap it: wedging one into a corner is fine.
        /// </summary>
        public bool TryGetSecurePose(FrameBody body, Quaternion look, ICarryable held, out Pose pose, out bool blocked)
        {
            pose = Pose.identity;
            blocked = false;
            ShipRoot ship = body.Ship;
            if (ship == null || ship.Role != ShipRole.Raider)
                return false;
            Vector3 eye = body.Position + body.Rotation * Vector3.up * _tuning.EyeHeight;
            if (!ship.Zones.TryRaycastHull(eye, look * Vector3.forward, held.SecureReach, out Vector3 point, out Vector3 normal, out bool moves) || moves)
                return false;
            pose = new Pose(point + normal * (held.Size * 0.5f), LayFlat(look, normal));
            blocked = !ship.Zones.HasLineOfSight(point + normal * SurfaceGap, pose.position) || !IsFreeOfBodies(ship, pose, held);
            return !blocked;
        }

        /// <summary>
        /// Turns a cube's rotation the shortest way that puts one of its faces flat on a surface
        /// facing <paramref name="normal"/>: the cube axis already closest to the normal is turned
        /// onto it. How the cube is turned around the normal stays as it was held.
        /// </summary>
        private static Quaternion LayFlat(Quaternion rotation, Vector3 normal)
        {
            Vector3 local = Quaternion.Inverse(rotation) * normal;
            Vector3 size = new(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            Vector3 axis;
            if (size.x >= size.y && size.x >= size.z)
                axis = new Vector3(Mathf.Sign(local.x), 0f, 0f);
            else if (size.y >= size.z)
                axis = new Vector3(0f, Mathf.Sign(local.y), 0f);
            else
                axis = new Vector3(0f, 0f, Mathf.Sign(local.z));
            return Quaternion.FromToRotation(rotation * axis, normal) * rotation;
        }

        /// <summary>
        /// True if no body (player or crate) is where a held thing would be secured.
        /// </summary>
        private static bool IsFreeOfBodies(ShipRoot ship, Pose pose, ICarryable held)
        {
            Vector3 halfExtents = Vector3.one * (held.Size * 0.5f - FitSlack);
            int count = ship.Proxy.PhysicsScene.OverlapBox(ship.Proxy.ToProxy(pose.position), halfExtents, _overlaps, ship.Proxy.ToProxy(pose.rotation), Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!ship.Proxy.IsHullCollider(_overlaps[i]) && !held.Owns(_overlaps[i]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Shows this tick's held id. If it changed, the old thing is let go from the hands with
        /// <paramref name="releaseVelocity"/>, or secured if <paramref name="securedPose"/> is set
        /// (both in the body's frame). The new one is claimed every
        /// tick, in case another player wrongly showed it first.
        /// </summary>
        public void ShowHeld(int heldId, FrameBody body, Vector3 releaseVelocity, Pose? securedPose)
        {
            if (_shownId != heldId && TryGetHeld(_shownId, out ICarryable released))
            {
                if (securedPose.HasValue)
                    released.ShowSecured(_sim, body.Frame, securedPose.Value);
                else
                    released.ShowReleased(_sim, body.Frame, GetReleasePose(body), releaseVelocity);
            }
            _shownId = heldId;
            if (TryGetHeld(heldId, out ICarryable held))
                held.ShowCarried(_sim);
        }

        /// <summary>
        /// Draws the held thing with the body that was just drawn. The owner sees it fixed in the
        /// view, others in front of the body.
        /// </summary>
        private void View_Drawn()
        {
            if (!TryGetHeld(_shownId, out ICarryable held))
                return;
            Transform body = _view.transform;
            if (_look.enabled)
            {
                Vector3 eye = body.position + body.up * _tuning.EyeHeight;
                held.DrawCarried(_sim, eye + _look.WorldLook * _tuning.CarryViewPoint, _look.WorldLook);
            }
            else
            {
                held.DrawCarried(_sim, body.position + body.rotation * _tuning.CarryPoint, body.rotation);
            }
        }
    }
}
