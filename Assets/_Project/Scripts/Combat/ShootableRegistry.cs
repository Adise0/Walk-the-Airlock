using System.Collections.Generic;
using UnityEngine;

namespace WTA.Combat
{
    /// <summary>
    /// Everything that reacts to shots, by its physics body. Bodies are separate objects from the
    /// things they belong to, so a ray that hits one needs this to find the owner.
    /// </summary>
    public static class ShootableRegistry
    {
        /// <summary>
        /// Shootables by body.
        /// </summary>
        private static readonly Dictionary<Rigidbody, IShootable> _shootables = new();

        /// <summary>
        /// Adds a shootable under its body.
        /// </summary>
        public static void Register(Rigidbody body, IShootable shootable)
        {
            _shootables[body] = shootable;
        }

        /// <summary>
        /// Removes a body. Called before the body is destroyed.
        /// </summary>
        public static void Unregister(Rigidbody body)
        {
            _shootables.Remove(body);
        }

        /// <summary>
        /// Finds what a hit body belongs to. False for hull, nothing, or a body that doesn't react.
        /// </summary>
        public static bool TryGet(Rigidbody body, out IShootable shootable)
        {
            shootable = null;
            return body != null && _shootables.TryGetValue(body, out shootable);
        }
    }
}
