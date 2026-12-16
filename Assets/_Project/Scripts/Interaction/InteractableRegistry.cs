using System.Collections.Generic;

namespace WTA.Interaction
{
    /// <summary>
    /// Every interactable alive on this peer, by id. Interactables add and remove themselves when
    /// their network object starts and stops; <see cref="InteractionQuery"/> walks the list to
    /// find what the player aims at, and the simulation looks up the id that came with the input.
    /// </summary>
    public static class InteractableRegistry
    {
        /// <summary>
        /// Interactables by id.
        /// </summary>
        private static readonly Dictionary<int, IInteractable> _interactables = new();

        /// <summary>
        /// Every registered interactable, in no particular order.
        /// </summary>
        public static Dictionary<int, IInteractable>.ValueCollection All => _interactables.Values;

        /// <summary>
        /// Adds an interactable under its current id.
        /// </summary>
        public static void Register(IInteractable interactable)
        {
            _interactables[interactable.InteractableId] = interactable;
        }

        /// <summary>
        /// Removes an interactable. Does nothing if its id now belongs to another one.
        /// </summary>
        public static void Unregister(IInteractable interactable)
        {
            if (TryGet(interactable.InteractableId, out IInteractable current) && ReferenceEquals(current, interactable))
                _interactables.Remove(interactable.InteractableId);
        }

        /// <summary>
        /// Finds an interactable by id.
        /// </summary>
        public static bool TryGet(int id, out IInteractable interactable)
        {
            return _interactables.TryGetValue(id, out interactable);
        }
    }
}
