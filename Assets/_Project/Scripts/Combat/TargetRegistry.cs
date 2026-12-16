using System.Collections.Generic;

namespace WTA.Combat
{
    /// <summary>
    /// Everyone the guards may hunt, on this peer.
    /// </summary>
    public static class TargetRegistry
    {
        /// <summary>
        /// The registered targets.
        /// </summary>
        private static readonly List<ITarget> _targets = new();

        /// <inheritdoc cref="_targets"/>
        public static IReadOnlyList<ITarget> All => _targets;

        /// <summary>
        /// Adds a target.
        /// </summary>
        public static void Register(ITarget target)
        {
            _targets.Add(target);
        }

        /// <summary>
        /// Removes a target.
        /// </summary>
        public static void Unregister(ITarget target)
        {
            _targets.Remove(target);
        }

        /// <summary>
        /// Finds a target by its id. False if it isn't one.
        /// </summary>
        public static bool TryGet(int targetId, out ITarget target)
        {
            foreach (ITarget candidate in _targets)
            {
                if (candidate.TargetId != targetId)
                    continue;
                target = candidate;
                return true;
            }
            target = null;
            return false;
        }
    }
}
