using UnityEngine;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// The interaction step of the player's tick: checks the target that came with the input, runs
    /// tap and hold, and on the server does the effect. Using a carryable puts it in the player's
    /// hands right here, so the owner has it at once. Hold progress lives in the player's
    /// predicted state, so the owner sees it at once and corrections carry it along.
    /// Plain and static; called by PlayerSim on every peer that runs the tick.
    /// </summary>
    public static class PlayerInteractor
    {
        /// <summary>
        /// Distance allowed beyond the interactable's range, in metres. The client aims from the
        /// drawn eyes; the simulation measures from the body's centre, a little later.
        /// </summary>
        private const float RangeSlack = 0.5f;

        /// <summary>
        /// Value of the hold ticks meaning this press of F already did something. Nothing else
        /// happens until F is released, or keeping it held would secure and free a crate in turns.
        /// </summary>
        private const int Spent = -1;

        /// <summary>
        /// Runs one tick. <paramref name="holdTarget"/> and <paramref name="holdTicks"/> are the
        /// hold in progress and are updated; <paramref name="heldId"/> is set if something was picked
        /// up. Tapped interactables are used on the press; held ones
        /// after F has been held on the same valid target long enough. Ship poses at <paramref name="tick"/> apply
        /// when the user and the target are in different frames.
        /// </summary>
        public static void Step(IInteractor user, in InteractContext context, in PlayerInput input, ref int holdTarget, ref int holdTicks, ref int heldId, long tick, float delta, bool isServer)
        {
            bool wants = input.InteractPressed || input.InteractHeld;
            if (!wants || !TryGetUsable(context, input.InteractTarget, tick, out IInteractable target))
            {
                BreakHold(input, ref holdTarget, ref holdTicks);
                return;
            }

            if (target.HoldSeconds <= 0f && !input.InteractPressed)
                return;
            if (!StepHold(input, input.InteractTarget, target.HoldSeconds, ref holdTarget, ref holdTicks, delta))
                return;
            if (target is ICarryable)
                heldId = target.InteractableId;
            if (isServer)
                target.OnUseServer(user);
        }

        /// <summary>
        /// True if the target that came with the input can be used, so F belongs to it.
        /// </summary>
        public static bool HasUsableTarget(in InteractContext context, in PlayerInput input, long tick)
        {
            return TryGetUsable(context, input.InteractTarget, tick, out _);
        }

        /// <summary>
        /// Counts one more tick of holding F on something. True on the tick it has been held long
        /// enough, after which this press is spent. With zero seconds that is the first tick.
        /// Switching to something else starts over.
        /// </summary>
        public static bool StepHold(in PlayerInput input, int id, float seconds, ref int holdTarget, ref int holdTicks, float delta)
        {
            if (holdTicks == Spent && !input.InteractPressed)
                return false;
            if (holdTarget != id || holdTicks == Spent)
            {
                holdTarget = id;
                holdTicks = 0;
            }
            holdTicks++;
            if (holdTicks * delta < seconds)
                return false;
            holdTarget = InteractionQuery.NoTarget;
            holdTicks = Spent;
            return true;
        }

        /// <summary>
        /// Breaks off the hold because F was released or there is nothing to use. A spent press
        /// stays spent while F is still down.
        /// </summary>
        public static void BreakHold(in PlayerInput input, ref int holdTarget, ref int holdTicks)
        {
            holdTarget = InteractionQuery.NoTarget;
            if (holdTicks != Spent || !input.InteractHeld)
                holdTicks = 0;
        }

        /// <summary>
        /// Forgets the hold in progress.
        /// </summary>
        public static void ResetHold(ref int holdTarget, ref int holdTicks)
        {
            holdTarget = InteractionQuery.NoTarget;
            holdTicks = 0;
        }

        /// <summary>
        /// Finds the target and checks that it exists, is close enough and lets this user use it.
        /// </summary>
        private static bool TryGetUsable(in InteractContext context, int id, long tick, out IInteractable target)
        {
            if (!InteractableRegistry.TryGet(id, out target))
                return false;
            return DistanceTo(context, target, tick) <= target.Range + RangeSlack && target.CanUse(context, out _);
        }

        /// <summary>
        /// Distance from the user's body to the target's use point: in their shared frame, or
        /// through world space if their frames differ.
        /// </summary>
        private static float DistanceTo(in InteractContext context, IInteractable target, long tick)
        {
            if (context.Frame == target.Frame)
                return Vector3.Distance(context.Position, target.FramePoint);
            Vector3 position = context.Position;
            Quaternion rotation = Quaternion.identity;
            FrameMath.ToWorld(context.Frame, tick, ref position, ref rotation);
            return Vector3.Distance(position, InteractionQuery.WorldPoint(target, tick));
        }
    }
}
