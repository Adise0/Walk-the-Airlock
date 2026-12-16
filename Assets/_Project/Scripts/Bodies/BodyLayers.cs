using UnityEngine;

namespace WTA.Bodies
{
    /// <summary>
    /// The physics layers of bodies. Living players and guards have one; what they walk straight
    /// through has another: dead guards, and a tool that is still inside whoever let go of it.
    /// Everything else is on the default layer. Shots hit all of them.
    /// Used where bodies are created, and by the ground checks of players and guards.
    /// New in the slice.
    /// </summary>
    public static class BodyLayers
    {
        /// <summary>
        /// Living players and guards. Named "People" in the project's layer list.
        /// </summary>
        public const int People = 8;

        /// <summary>
        /// Loose bodies people walk through. Named "Passable" in the project's layer list.
        /// </summary>
        public const int Passable = 9;

        /// <summary>
        /// The people layer as a mask.
        /// </summary>
        public const int PeopleMask = 1 << People;

        /// <summary>
        /// Everything a person can stand on.
        /// </summary>
        public const int GroundMask = Physics.DefaultRaycastLayers & ~(1 << Passable);

        /// <summary>
        /// Lets people walk through a body, or makes it an ordinary loose one.
        /// </summary>
        public static void SetPassable(Rigidbody body, bool passable)
        {
            body.gameObject.layer = passable ? Passable : 0;
            body.excludeLayers = passable ? PeopleMask : 0;
        }
    }
}
