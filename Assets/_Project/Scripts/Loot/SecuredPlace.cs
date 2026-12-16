using UnityEngine;

namespace WTA.Loot
{
    /// <summary>
    /// Where a crate is secured, as synced by <see cref="Crate"/>. The default value means it
    /// isn't. One struct, so the place and the fact always arrive together.
    /// </summary>
    public struct SecuredPlace
    {
        /// <summary>
        /// True if the crate is secured.
        /// </summary>
        public bool IsSecured;

        /// <summary>
        /// The ship it is stuck to.
        /// </summary>
        public int Ship;

        /// <summary>
        /// Position of its centre, ship-local.
        /// </summary>
        public Vector3 Position;

        /// <summary>
        /// Rotation, ship-local.
        /// </summary>
        public Quaternion Rotation;
    }
}
