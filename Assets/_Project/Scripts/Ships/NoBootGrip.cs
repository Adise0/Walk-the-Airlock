using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Magboots don't hold on this part of a ship: railings, ladders, pipes and door frames. It is
    /// still solid, and bodies still bump into it. Covers every collider on this object and under
    /// it. The collision builder puts it on thin pieces; it can also be added by hand
    /// to any part of the model.
    /// Read once by <see cref="ShipPhysicsProxy"/> when it copies the hull.
    /// New in the slice.
    /// </summary>
    [DisallowMultipleComponent]
    public class NoBootGrip : MonoBehaviour
    {
    }
}
