using UnityEngine;

namespace WTA.Loot
{
    /// <summary>
    /// Marks where one crate starts on a ship: this object's position is the middle of the crate's
    /// underside, its rotation is the crate's. Placed as children of the hauler, in the hold.
    /// Read by <see cref="CrateSpawner"/>.
    /// New in the slice: the PoC had no cargo.
    /// </summary>
    public class CrateSpawnPoint : MonoBehaviour
    {
        /// <summary>
        /// Draws a crate-sized box standing on the marker.
        /// </summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * 0.5f, Vector3.one);
        }
    }
}
