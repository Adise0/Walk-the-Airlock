using UnityEngine;
using UnityEngine.Rendering;
using WTA.Bodies;
using WTA.Core;

namespace WTA.Player
{
    /// <summary>
    /// Puts the main camera in the owner's head: eye height above the drawn body's centre, along
    /// the body's up, turned to <see cref="PlayerLook.WorldLook"/>. It moves right after the body
    /// is drawn (on <see cref="FrameBodyView.Drawn"/>), so the camera never lags its own body by a
    /// frame. While active, the owner's body renderers only cast shadows, so the player doesn't see
    /// the inside of their own capsule.
    /// Sits on the player prefab, enabled for the owner only.
    /// Replaces the camera part of the PoC's ShipPlayer.LateUpdate.
    /// </summary>
    public class PlayerCameraRig : MonoBehaviour
    {
        /// <summary>
        /// Eye height and near clip distance.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// The drawn body.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The owner's view.
        /// </summary>
        [SerializeField]
        private PlayerLook _look;

        /// <summary>
        /// The camera being driven: the scene's main camera.
        /// </summary>
        private Camera _camera;

        /// <summary>
        /// The renderers of the player's own body, without what they hold.
        /// </summary>
        [SerializeField]
        private Renderer[] _bodyRenderers;

        /// <summary>
        /// Takes the main camera, hides the body from it and starts following.
        /// </summary>
        private void OnEnable()
        {
            _camera = Camera.main;
            if (_camera != null)
                _camera.nearClipPlane = _tuning.NearClip;
            SetShadowsOnly(true);
            _view.Drawn += View_Drawn;
        }

        /// <summary>
        /// Stops following and shows the body normally again.
        /// </summary>
        private void OnDisable()
        {
            _view.Drawn -= View_Drawn;
            SetShadowsOnly(false);
        }

        /// <summary>
        /// Places the camera at the eyes of the just-drawn body, with the player's field of view.
        /// </summary>
        private void View_Drawn()
        {
            if (_camera == null)
                return;
            _camera.fieldOfView = GameSettings.FieldOfView;
            Transform body = _view.transform;
            _camera.transform.SetPositionAndRotation(body.position + body.up * _tuning.EyeHeight, _look.WorldLook);
        }

        /// <summary>
        /// Switches the body's renderers between shadows only and normal.
        /// </summary>
        private void SetShadowsOnly(bool shadowsOnly)
        {
            foreach (Renderer bodyRenderer in _bodyRenderers)
                bodyRenderer.shadowCastingMode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }
    }
}
