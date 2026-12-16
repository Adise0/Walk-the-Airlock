using System.Collections.Generic;
using UnityEngine;

namespace WTA.Combat
{
    /// <summary>
    /// Every body the server can rewind for a shot, by its physics body. Filled on the server only.
    /// </summary>
    public static class RewindRegistry
    {
        /// <summary>
        /// Rewindables by body.
        /// </summary>
        private static readonly Dictionary<Rigidbody, IRewindable> _rewindables = new();

        /// <summary>
        /// Every rewindable.
        /// </summary>
        public static IReadOnlyCollection<IRewindable> All => _rewindables.Values;

        /// <summary>
        /// Adds one.
        /// </summary>
        public static void Register(IRewindable rewindable)
        {
            _rewindables[rewindable.Body] = rewindable;
        }

        /// <summary>
        /// Removes one by its body. Called before the body is destroyed.
        /// </summary>
        public static void Unregister(Rigidbody body)
        {
            _rewindables.Remove(body);
        }

        /// <summary>
        /// True if a body can be rewound.
        /// </summary>
        public static bool Contains(Rigidbody body)
        {
            return body != null && _rewindables.ContainsKey(body);
        }
    }
}
