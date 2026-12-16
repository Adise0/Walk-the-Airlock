using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// What the magboots, and the hands on a ladder, remember from one tick to the next. Part of <see cref="PlayerState"/>, so
    /// the server corrects it like the rest; changed only by <see cref="PlayerMotor"/>.
    /// New in the slice: the PoC picked the surface anew every tick.
    /// </summary>
    public struct BootsGrip
    {
        /// <summary>
        /// The boots are locked onto a surface (they hold over a longer distance than they lock).
        /// </summary>
        public bool Attached;

        /// <summary>
        /// Which way the surface stood on faces, in the frame: the one the boots hold, or the deck
        /// when walking in gravity, so that walking out of gravity stays on the same floor. Zero if
        /// none.
        /// </summary>
        public Vector3 SurfaceUp;

        /// <summary>
        /// Ticks the player has been pushing straight into a wall, up to the moment they climb it.
        /// </summary>
        public int ClimbTicks;

        /// <summary>
        /// Ticks for which ladders are still ignored, after jumping off one.
        /// </summary>
        public int LadderPause;
    }
}
