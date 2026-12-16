using UnityEngine;

namespace WTA.Hauler
{
    /// <summary>
    /// Marks a spot guards walk through, at the height of their middle. Needed wherever they can't
    /// walk straight on: one on each side of every doorway inside, and outside along every edge of
    /// the hull. At an edge the marker belongs diagonally out from the corner, 0.9 m from it, where
    /// a guard is halfway over.
    /// A door to the outside needs one just inside it, one where a guard has climbed out over the
    /// sill and stands on the hull below it, and one on either side of that, past the frame.
    /// Placed as children of the hauler. Read by <see cref="GuardNavigator"/>.
    /// New in the slice.
    /// </summary>
    public class GuardWaypoint : MonoBehaviour
    {
        /// <summary>
        /// Draws the marker.
        /// </summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.position, 0.3f);
        }
    }
}
