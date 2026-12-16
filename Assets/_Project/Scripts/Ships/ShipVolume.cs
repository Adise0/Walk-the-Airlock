using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// An oriented box inside a ship, defined by this child object's position and rotation plus
    /// a size, and drawn as a gizmo. The object's scale is ignored; set the size instead.
    /// Volumes never move relative to the ship, so ShipZones caches each one's pose in ship-local
    /// space once, and every test after that runs in ship-local space.
    /// Base of <see cref="InteriorVolume"/> and <see cref="GravityZone"/> (cargo bay and guard
    /// leash come later). Found and cached by <see cref="ShipZones"/>.
    /// Replaces the PoC's interior and gravity Bounds on ShipFrame.
    /// </summary>
    public abstract class ShipVolume : MonoBehaviour
    {
        /// <summary>
        /// The box's size along this object's own axes, in metres.
        /// </summary>
        [SerializeField]
        private Vector3 _size = Vector3.one;

        /// <summary>
        /// Converts a ship-local point into this box's space (centre at zero).
        /// </summary>
        private Matrix4x4 _shipToVolume = Matrix4x4.identity;

        /// <inheritdoc cref="_size"/>
        public Vector3 Size => _size;

        /// <summary>
        /// This box's rotation in ship-local space, cached with its pose.
        /// </summary>
        protected Quaternion RotationInShip { get; private set; } = Quaternion.identity;

        /// <summary>
        /// The box around it, in ship-local space.
        /// </summary>
        public Bounds ShipBounds { get; private set; }

        /// <summary>
        /// Colour of the gizmo, one per volume type.
        /// </summary>
        protected abstract Color GizmoColor { get; }

        /// <summary>
        /// Caches this box's pose relative to the ship's root. Called by ShipZones in Awake,
        /// before the ship has moved.
        /// </summary>
        public void CacheShipSpace(Transform shipRoot)
        {
            Matrix4x4 volumeInShip = shipRoot.worldToLocalMatrix * Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            _shipToVolume = volumeInShip.inverse;
            RotationInShip = Quaternion.Inverse(shipRoot.rotation) * transform.rotation;
            ShipBounds = new Bounds(volumeInShip.GetColumn(3), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 half = _size * 0.5f;
                Vector3 point = new((corner & 1) == 0 ? -half.x : half.x, (corner & 2) == 0 ? -half.y : half.y, (corner & 4) == 0 ? -half.z : half.z);
                Bounds grown = ShipBounds;
                grown.Encapsulate(volumeInShip.MultiplyPoint3x4(point));
                ShipBounds = grown;
            }
        }

        /// <summary>
        /// True if a ship-local point is inside the box grown by <paramref name="margin"/> on every
        /// side (a negative margin shrinks it).
        /// </summary>
        public bool Contains(Vector3 shipLocal, float margin)
        {
            Vector3 point = ToVolume(shipLocal);
            Vector3 half = _size * 0.5f + Vector3.one * margin;
            return Mathf.Abs(point.x) <= half.x && Mathf.Abs(point.y) <= half.y && Mathf.Abs(point.z) <= half.z;
        }

        /// <summary>
        /// A ship-local point from the box's centre, along the box's own axes.
        /// </summary>
        protected Vector3 ToVolume(Vector3 shipLocal)
        {
            return _shipToVolume.MultiplyPoint3x4(shipLocal);
        }

        /// <summary>
        /// Draws the box in its type's colour.
        /// </summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = GizmoColor;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, _size);
        }
    }
}
