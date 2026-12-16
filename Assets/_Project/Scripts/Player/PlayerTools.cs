using UnityEngine;
using WTA.Bodies;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// The tools a player has on them: where one ends up when let go, and showing them. Which ones
    /// there are is decided by PlayerSim (its predicted <see cref="ToolBelt"/>); this only follows
    /// it. Once per tick PlayerSim reports the belt, and this tells the tools when they are taken or
    /// let go. Each frame it draws the one in hand: low in the owner's view, or at the body's side
    /// for everyone else. The others are hidden.
    /// Sits on the player prefab, on every peer. For crates there is <see cref="PlayerCarry"/>.
    /// New in the slice: the PoC had no tools.
    /// </summary>
    public class PlayerTools : MonoBehaviour
    {
        /// <summary>
        /// Most colliders the room check looks at.
        /// </summary>
        private const int MaxOverlaps = 32;

        /// <summary>
        /// Reused buffer for the room check.
        /// </summary>
        private static readonly Collider[] _overlaps = new Collider[MaxOverlaps];

        /// <summary>
        /// Eye height, and where tools are let go.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// The player they belong to.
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
        /// The tools shown on the player.
        /// </summary>
        private ToolBelt _shown = ToolBelt.Empty;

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
        /// Finds a tool by its id. False if there is none, or if it isn't on this peer (yet).
        /// </summary>
        public static bool TryGetTool(int id, out ITool tool)
        {
            tool = InteractableRegistry.TryGet(id, out IInteractable interactable) ? interactable as ITool : null;
            return tool != null;
        }

        /// <summary>
        /// Where a tool let go ends up, in the body's frame: in front of the body, or inside it if
        /// there is no room there. People pass through a tool until it is clear of them, so that
        /// always works.
        /// </summary>
        public Pose GetReleasePose(FrameBody body, ITool tool, out bool hasRoom)
        {
            Vector3 position = body.Position + body.Rotation * _tuning.ToolPoint;
            hasRoom = HasRoom(body, position, tool);
            return new Pose(hasRoom ? position : body.Position, body.Rotation);
        }

        /// <summary>
        /// Shows this tick's belt. A tool that is no longer in it is let go with
        /// <paramref name="velocity"/> at <paramref name="pose"/>, or where one would be let go now
        /// if that isn't known. Those in it are claimed every tick, in case another player wrongly
        /// showed one first.
        /// </summary>
        public void Show(in ToolBelt belt, FrameBody body, Pose? pose, Vector3 velocity)
        {
            foreach (ToolKind kind in ToolBelt.AllKinds)
            {
                int id = belt.Get(kind);
                int shownId = _shown.Get(kind);
                if (shownId != id && TryGetTool(shownId, out ITool released))
                    released.ShowReleased(_sim, body.Frame, pose ?? GetReleasePose(body, released, out _), velocity);
                if (TryGetTool(id, out ITool tool))
                    tool.ShowCarried(_sim);
            }
            _shown = belt;
        }

        /// <summary>
        /// True if a tool fits at a position in the body's frame, turned like the body. The body
        /// doesn't count, and neither does the tool itself: when the owner replays the tick they let
        /// go in, it is already loose right there.
        /// </summary>
        private static bool HasRoom(FrameBody body, Vector3 position, ITool tool)
        {
            ShipRoot ship = body.Ship;
            Vector3 centre = ship == null ? position : ship.Proxy.ToProxy(position);
            Quaternion rotation = ship == null ? body.Rotation : ship.Proxy.ToProxy(body.Rotation);
            int count = body.Scene.OverlapBox(centre, tool.Size * 0.5f, _overlaps, rotation, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_overlaps[i].attachedRigidbody != body.Body && !tool.Owns(_overlaps[i]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Draws the tool in hand with the body that was just drawn, and hides the others.
        /// </summary>
        private void View_Drawn()
        {
            foreach (ToolKind kind in ToolBelt.AllKinds)
            {
                if (!TryGetTool(_shown.Get(kind), out ITool tool))
                    continue;
                if (kind == _sim.Tool)
                    DrawInHand(tool);
                else
                    tool.HideCarried(_sim);
            }
        }

        /// <summary>
        /// Draws one tool where the owner or the others see it.
        /// </summary>
        private void DrawInHand(ITool tool)
        {
            Transform body = _view.transform;
            if (_look.enabled)
            {
                Vector3 eye = body.position + body.up * _tuning.EyeHeight;
                tool.DrawCarried(_sim, eye + _look.WorldLook * tool.ViewHold.position, _look.WorldLook * tool.ViewHold.rotation);
            }
            else
            {
                Quaternion aim = FrameMath.RotationToWorld(_view.DrawnFrame, SimClock.RenderTick, _sim.Aim);
                tool.DrawCarried(_sim, body.position + body.rotation * tool.BodyHold.position, aim * tool.BodyHold.rotation);
            }
        }
    }
}
