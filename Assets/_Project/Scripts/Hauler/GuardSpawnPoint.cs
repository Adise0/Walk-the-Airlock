using UnityEngine;

namespace WTA.Hauler
{
    /// <summary>
    /// Marks a guard's post: this object's position is the feet, its forward the way they face. The
    /// guard starts here and comes back here when there is nobody to chase. Placed as children of
    /// the hauler, in the front section. Read by <see cref="GuardSpawner"/>.
    /// New in the slice.
    /// </summary>
    public class GuardSpawnPoint : MonoBehaviour
    {
        /// <summary>
        /// Draws the marker.
        /// </summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Vector3 middle = transform.position + transform.up * 0.9f;
            Gizmos.DrawWireSphere(middle, 0.4f);
            Gizmos.DrawRay(middle, transform.forward * 0.8f);
        }
    }
}
