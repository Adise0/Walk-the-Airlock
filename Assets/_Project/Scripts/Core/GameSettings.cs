using UnityEngine;
using UnityEngine.Rendering;

namespace WTA.Core
{
    /// <summary>
    /// What the player at this computer has set, kept between sessions in PlayerPrefs. Only for
    /// how the game looks, sounds and steers here; nothing of it reaches the server.
    /// Setting a value saves it and takes effect at once. The settings screen writes it; the look,
    /// the camera and Unity's own sound and display read it. It sits in Core so the player code
    /// doesn't need to know the screen.
    /// The window's size and mode aren't saved here, because Unity remembers those by itself.
    /// New in the slice.
    /// </summary>
    public static class GameSettings
    {
        /// <summary>
        /// Lowest mouse sensitivity.
        /// </summary>
        public const float MinSensitivity = 0.2f;

        /// <summary>
        /// Highest mouse sensitivity.
        /// </summary>
        public const float MaxSensitivity = 3f;

        /// <summary>
        /// Narrowest field of view, in degrees.
        /// </summary>
        public const float MinFieldOfView = 70f;

        /// <summary>
        /// Widest field of view, in degrees.
        /// </summary>
        public const float MaxFieldOfView = 100f;

        /// <summary>
        /// Field of view until the player changes it, in degrees.
        /// </summary>
        private const float DefaultFieldOfView = 85f;

        /// <summary>
        /// Where the mouse sensitivity is saved.
        /// </summary>
        private const string SensitivityKey = "WTA.Sensitivity";

        /// <summary>
        /// Where the inverted mouse is saved.
        /// </summary>
        private const string InvertYKey = "WTA.InvertY";

        /// <summary>
        /// Where the field of view is saved.
        /// </summary>
        private const string FieldOfViewKey = "WTA.FieldOfView";

        /// <summary>
        /// Where the volume is saved.
        /// </summary>
        private const string VolumeKey = "WTA.Volume";

        /// <summary>
        /// Where VSync is saved.
        /// </summary>
        private const string VSyncKey = "WTA.VSync";

        /// <summary>
        /// Multiplies the mouse sensitivity in PlayerTuning.
        /// </summary>
        private static float _sensitivity = 1f;

        /// <summary>
        /// Moving the mouse up looks down.
        /// </summary>
        private static bool _invertY;

        /// <summary>
        /// The camera's vertical field of view, in degrees.
        /// </summary>
        private static float _fieldOfView = DefaultFieldOfView;

        /// <summary>
        /// Volume of everything, from 0 to 1.
        /// </summary>
        private static float _volume = 1f;

        /// <summary>
        /// Frames wait for the screen, so the picture doesn't tear.
        /// </summary>
        private static bool _vSync = true;

        /// <inheritdoc cref="_sensitivity"/>
        public static float Sensitivity
        {
            get => _sensitivity;
            set
            {
                _sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
                PlayerPrefs.SetFloat(SensitivityKey, _sensitivity);
            }
        }

        /// <inheritdoc cref="_invertY"/>
        public static bool InvertY
        {
            get => _invertY;
            set
            {
                _invertY = value;
                PlayerPrefs.SetInt(InvertYKey, value ? 1 : 0);
            }
        }

        /// <inheritdoc cref="_fieldOfView"/>
        public static float FieldOfView
        {
            get => _fieldOfView;
            set
            {
                _fieldOfView = Mathf.Clamp(value, MinFieldOfView, MaxFieldOfView);
                PlayerPrefs.SetFloat(FieldOfViewKey, _fieldOfView);
            }
        }

        /// <inheritdoc cref="_volume"/>
        public static float Volume
        {
            get => _volume;
            set
            {
                _volume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(VolumeKey, _volume);
                Apply();
            }
        }

        /// <inheritdoc cref="_vSync"/>
        public static bool VSync
        {
            get => _vSync;
            set
            {
                _vSync = value;
                PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0);
                Apply();
            }
        }

        /// <summary>
        /// Reads what was saved, before the first scene loads.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            _sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, 1f), MinSensitivity, MaxSensitivity);
            _invertY = PlayerPrefs.GetInt(InvertYKey, 0) != 0;
            _fieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(FieldOfViewKey, DefaultFieldOfView), MinFieldOfView, MaxFieldOfView);
            _volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            _vSync = PlayerPrefs.GetInt(VSyncKey, 1) != 0;
            Apply();
        }

        /// <summary>
        /// Passes on what Unity itself has to know. VSync stays alone on a dedicated server, which
        /// has no screen and sets its own frame rate, and in the editor, where it would change the
        /// project's quality settings.
        /// </summary>
        private static void Apply()
        {
            AudioListener.volume = _volume;
            if (!Application.isEditor && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                QualitySettings.vSyncCount = _vSync ? 1 : 0;
        }
    }
}
