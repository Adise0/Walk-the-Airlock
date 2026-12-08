using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Marks where a player can appear on a ship: this object's position is the feet, and its
    /// forward is the way they face. Placed as children of the crew ship (four on the bridge).
    /// The ShipRoot caches every marker under it in ship-local space; the player spawn reads them
    /// from there.
    /// Replaces the PoC's single spawn point on ShipFrame, spread by client id.
    /// </summary>
    public class SpawnPoint : MonoBehaviour
    {
        /// <summary>
        /// Draws the feet and the facing.
        /// </summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position + transform.up * 0.9f, 0.4f);
            Gizmos.DrawLine(transform.position + transform.up * 1.5f, transform.position + transform.up * 1.5f + transform.forward * 0.8f);
        }
    }
}
