namespace WTA.Ships
{
    /// <summary>
    /// One switching of a <see cref="GravityZone"/>: from which tick on it is on or off. Synced to
    /// every client by the Session layer's ShipGravity, so replayed ticks use the gravity of their
    /// own time.
    /// New in the slice.
    /// </summary>
    public struct GravityOrder
    {
        /// <summary>
        /// The first tick it counts for.
        /// </summary>
        public long StartTick;

        /// <summary>
        /// Whether the zone pulls from then on.
        /// </summary>
        public bool IsOn;
    }
}
