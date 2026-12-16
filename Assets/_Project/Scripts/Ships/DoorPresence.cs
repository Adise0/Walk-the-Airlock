namespace WTA.Ships
{
    /// <summary>
    /// Where someone is, as far as a door that opens by itself cares. See
    /// <see cref="ShipDoor.Sense"/>. The order matters: a later value counts for more.
    /// New in the slice.
    /// </summary>
    public enum DoorPresence
    {
        /// <summary>
        /// Not at this door.
        /// </summary>
        None,

        /// <summary>
        /// Right in front of it.
        /// </summary>
        InFront,

        /// <summary>
        /// Right in front of it, in the chamber between the two doors of an airlock.
        /// </summary>
        InChamber,
    }
}
