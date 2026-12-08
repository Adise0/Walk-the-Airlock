#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using WTA.Ships;

namespace WTA.DebugTools
{
    /// <summary>
    /// TEMPORARY M2 check: F7 drops a ball into a ship's physics proxy, a few metres above a
    /// ship-local point (the bridge floor by default), and draws it on the moving ship. If the
    /// proxy works, the ball falls and settles on the floor however the ship moves. Pressing F7
    /// again drops a fresh one. Local to each peer and never networked; it uses the proxy scene's
    /// plain physics gravity, not the ship's gravity zones (those come with frame bodies in M3).
    /// Sits on the debug object in the raid scene. Delete it once players walk in M3.
    /// </summary>
    public class ProxyDropTest : MonoBehaviour
    {
        /// <summary>
        /// Radius of the ball, in metres.
        /// </summary>
        private const float Radius = 0.3f;

        /// <summary>
        /// Id of the ship to drop into.
        /// </summary>
        [SerializeField]
        private int _shipId;

        /// <summary>
        /// Ship-local point the ball is dropped from.
        /// </summary>
        [SerializeField]
        private Vector3 _dropPoint = new(0f, 3f, 11f);

        /// <summary>
        /// The ball's body in the proxy scene.
        /// </summary>
        private Rigidbody _body;

        /// <summary>
        /// The ball drawn in the main scene.
        /// </summary>
        private Transform _view;

        /// <summary>
        /// The ship being tested, found when the ball is dropped.
        /// </summary>
        private ShipRoot _ship;

        /// <summary>
        /// Drops a ball on F7.
        /// </summary>
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f7Key.wasPressedThisFrame)
                Drop();
        }

        /// <summary>
        /// Draws the ball where the proxy says it is, carried by the ship.
        /// </summary>
        private void LateUpdate()
        {
            if (_body == null || _ship == null)
                return;
            Vector3 shipLocal = _ship.Proxy.ToShipLocal(_body.position);
            _view.position = _ship.transform.TransformPoint(shipLocal);
        }

        /// <summary>
        /// Removes the ball.
        /// </summary>
        private void OnDestroy()
        {
            Clear();
        }

        /// <summary>
        /// Replaces any previous ball with a new one: a body in the proxy scene and a collider-less
        /// sphere in the main scene to show it.
        /// </summary>
        private void Drop()
        {
            if (!ShipRegistry.TryGet(_shipId, out _ship) || _ship.Proxy == null)
                return;
            Clear();
            GameObject body = new("ProxyDropTest_Body");
            SceneManager.MoveGameObjectToScene(body, _ship.Proxy.Scene);
            body.transform.position = _ship.Proxy.ToProxy(_dropPoint);
            body.AddComponent<SphereCollider>().radius = Radius;
            _body = body.AddComponent<Rigidbody>();
            GameObject view = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            view.name = "ProxyDropTest_View";
            Destroy(view.GetComponent<Collider>());
            view.transform.localScale = Vector3.one * (Radius * 2f);
            _view = view.transform;
        }

        /// <summary>
        /// Destroys the current ball, if any.
        /// </summary>
        private void Clear()
        {
            if (_body != null)
                Destroy(_body.gameObject);
            if (_view != null)
                Destroy(_view.gameObject);
            _body = null;
            _view = null;
        }
    }
}
#endif
