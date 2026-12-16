using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// What someone on magboots wants to know from <see cref="ShipZones.TryGetSurface"/>: where they
    /// are, how they stand, and which way they are pushing. All ship-local.
    /// Filled by the player's motor, the guards' motor and the guards' navigator.
    /// New in the slice.
    /// </summary>
    public struct SurfaceQuery
    {
        /// <summary>
        /// Middle of the body.
        /// </summary>
        public Vector3 Point;

        /// <summary>
        /// Furthest a surface may be from it, in metres.
        /// </summary>
        public float Reach;

        /// <summary>
        /// From the middle of the body toward its head, as long as its feet are further from the
        /// middle than its sides are. With no surface to stay on, it makes the one under the feet
        /// win from a wall that is only nearer to the waist. Zero to simply take the nearest.
        /// </summary>
        public Vector3 Standing;

        /// <summary>
        /// Which way the surface stood on faces, or zero if none.
        /// </summary>
        public Vector3 CurrentUp;

        /// <summary>
        /// The direction the body is pushing in, or zero if it isn't.
        /// </summary>
        public Vector3 Push;

        /// <summary>
        /// Furthest a wall may be to push against, in metres from the middle of the body.
        /// </summary>
        public float PushReach;

        /// <summary>
        /// How straight the push must be: the cosine of the largest angle from straight into the
        /// wall.
        /// </summary>
        public float PushCosine;

        /// <summary>
        /// How tall the body is, in metres. Surfaces without that much room to stand up on them, like
        /// the sides of a narrow doorway, are left alone. Zero to not look at room at all.
        /// </summary>
        public float BodyHeight;

        /// <summary>
        /// True to let go at the rim of an opening too narrow to stand in, to go into it. False to
        /// hold on and walk across.
        /// </summary>
        public bool StepsIn;

        /// <summary>
        /// True to move over to a wall that is pushed against, false to only report it.
        /// </summary>
        public bool MayClimb;
    }
}
