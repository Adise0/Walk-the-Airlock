namespace WTA.Ships
{
    /// <summary>
    /// Which of the path's two poses a ship follows. Set on each ShipRoot.
    /// </summary>
    public enum ShipRole
    {
        /// <summary>
        /// The target ship, flying a straight line.
        /// </summary>
        Hauler,

        /// <summary>
        /// The crew's ship, which approaches the hauler and then flies parallel to it.
        /// </summary>
        Raider,
    }
}
