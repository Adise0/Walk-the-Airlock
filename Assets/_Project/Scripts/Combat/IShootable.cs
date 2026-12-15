namespace WTA.Combat
{
    /// <summary>
    /// Something that reacts to being shot: crates now, players and guards once they have health.
    /// Anything else with a collider just stops the shot.
    /// Implementations add their body to <see cref="ShootableRegistry"/>.
    /// New in the slice: the PoC's only weapons were the fighters'.
    /// </summary>
    public interface IShootable
    {
        /// <summary>
        /// Takes a shot that hit this. Server only, once per shot.
        /// </summary>
        void OnShotServer(in Shot shot, in ShotHit hit);

        /// <summary>
        /// Shows a shot that looks like it hit this, on the shooter's client only, so the shooter
        /// sees it react at once. The server's result follows and corrects it.
        /// </summary>
        void ShowShot(in Shot shot, in ShotHit hit);
    }
}
