using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Inside the ship: a body here belongs to this ship's frame. A ship's interior can be made
    /// of several of these. Read by <see cref="ShipZones.IsInShipZone"/>.
    /// Replaces the PoC's single interior Bounds.
    /// </summary>
    public class InteriorVolume : ShipVolume
    {
        /// <inheritdoc/>
        protected override Color GizmoColor => Color.cyan;
    }
}
