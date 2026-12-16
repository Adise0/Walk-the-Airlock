using UnityEngine;
using WTA.Bodies;

namespace WTA.Combat
{
    /// <summary>
    /// A moving capsule that clients see slightly late: a guard. The server checks shots against
    /// where it was when the shooter saw it, or they would have to aim ahead of it.
    /// Implementations add themselves to <see cref="RewindRegistry"/>.
    /// New in the slice.
    /// </summary>
    public interface IRewindable
    {
        /// <summary>
        /// The physics body, which the normal shot check skips when rewinding.
        /// </summary>
        Rigidbody Body { get; }

        /// <summary>
        /// The capsule's radius, in metres.
        /// </summary>
        float Radius { get; }

        /// <summary>
        /// The capsule's full height, in metres.
        /// </summary>
        float Height { get; }

        /// <summary>
        /// Where it was at a past tick. False if nothing is known.
        /// </summary>
        bool TryGetPast(double tick, out BodySnapshot past);
    }
}
