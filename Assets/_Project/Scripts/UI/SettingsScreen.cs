using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using Display = UnityEngine.Screen;

namespace WTA.UI
{
    /// <summary>
    /// Mouse, view, sound and display settings, on top of the main menu or the pause menu. Every
    /// change takes effect at once and is saved in <see cref="GameSettings"/>, except the window,
    /// which Unity changes and remembers by itself.
    /// The display settings do nothing in the editor, so they are greyed out there.
    /// New in the slice.
    /// </summary>
    public class SettingsScreen : MenuOverlay
    {
        /// <summary>
        /// The window modes on offer, in the order of <see cref="_modeNames"/>.
        /// </summary>
        private static readonly FullScreenMode[] _modes = { FullScreenMode.FullScreenWindow, FullScreenMode.Windowed };

        /// <summary>
        /// What the window modes are called.
        /// </summary>
        private static readonly List<string> _modeNames = new() { "FULLSCREEN", "WINDOW" };

        /// <summary>
        /// The resolutions on offer, in the order of the list.
        /// </summary>
        private readonly List<Vector2Int> _sizes = new();

        /// <summary>
        /// Mouse sensitivity.
        /// </summary>
        private Slider _sensitivity;

        /// <summary>
        /// Upside-down mouse.
        /// </summary>
        private Toggle _invertY;

        /// <summary>
        /// Field of view.
        /// </summary>
        private Slider _fieldOfView;

        /// <summary>
        /// Volume.
        /// </summary>
        private Slider _volume;

        /// <summary>
        /// Window mode.
        /// </summary>
        private DropdownField _mode;

        /// <summary>
        /// Resolution.
        /// </summary>
        private DropdownField _size;

        /// <summary>
        /// VSync.
        /// </summary>
        private Toggle _vSync;

        /// <summary>
        /// Sensitivity in figures.
        /// </summary>
        private Label _sensitivityText;

        /// <summary>
        /// Field of view in figures.
        /// </summary>
        private Label _fieldOfViewText;

        /// <summary>
        /// Volume in figures.
        /// </summary>
        private Label _volumeText;

        /// <inheritdoc/>
        protected override void Build()
        {
            base.Build();
            _sensitivity = Screen.Q<Slider>("sensitivity");
            _invertY = Screen.Q<Toggle>("invert-y");
            _fieldOfView = Screen.Q<Slider>("field-of-view");
            _volume = Screen.Q<Slider>("volume");
            _mode = Screen.Q<DropdownField>("mode");
            _size = Screen.Q<DropdownField>("size");
            _vSync = Screen.Q<Toggle>("vsync");
            _sensitivityText = Screen.Q<Label>("sensitivity-text");
            _fieldOfViewText = Screen.Q<Label>("field-of-view-text");
            _volumeText = Screen.Q<Label>("volume-text");

            _sensitivity.lowValue = GameSettings.MinSensitivity;
            _sensitivity.highValue = GameSettings.MaxSensitivity;
            _fieldOfView.lowValue = GameSettings.MinFieldOfView;
            _fieldOfView.highValue = GameSettings.MaxFieldOfView;
            _mode.choices = _modeNames;
            _mode.SetEnabled(!Application.isEditor);
            _size.SetEnabled(!Application.isEditor);
            _vSync.SetEnabled(!Application.isEditor);

            _sensitivity.RegisterValueChangedCallback(change => GameSettings.Sensitivity = change.newValue);
            _invertY.RegisterValueChangedCallback(change => GameSettings.InvertY = change.newValue);
            _fieldOfView.RegisterValueChangedCallback(change => GameSettings.FieldOfView = Mathf.Round(change.newValue));
            _volume.RegisterValueChangedCallback(change => GameSettings.Volume = change.newValue);
            _vSync.RegisterValueChangedCallback(change => GameSettings.VSync = change.newValue);
            _mode.RegisterValueChangedCallback(_ => ApplyWindow());
            _size.RegisterValueChangedCallback(_ => ApplyWindow());
        }

        /// <summary>
        /// Shows the screen with the settings as they are.
        /// </summary>
        public override void Open()
        {
            _sensitivity.SetValueWithoutNotify(GameSettings.Sensitivity);
            _invertY.SetValueWithoutNotify(GameSettings.InvertY);
            _fieldOfView.SetValueWithoutNotify(GameSettings.FieldOfView);
            _volume.SetValueWithoutNotify(GameSettings.Volume);
            _vSync.SetValueWithoutNotify(GameSettings.VSync);
            _mode.SetValueWithoutNotify(_modeNames[Display.fullScreenMode == FullScreenMode.Windowed ? 1 : 0]);
            ListSizes();
            base.Open();
        }

        /// <summary>
        /// Writes the settings to disk and goes back.
        /// </summary>
        public override void Close()
        {
            PlayerPrefs.Save();
            base.Close();
        }

        /// <summary>
        /// Keeps the figures next to the sliders right.
        /// </summary>
        private void Update()
        {
            if (!IsShown)
                return;
            _sensitivityText.text = $"{GameSettings.Sensitivity:F2}";
            _fieldOfViewText.text = $"{GameSettings.FieldOfView:F0}\u00B0";
            _volumeText.text = $"{GameSettings.Volume * 100f:F0}%";
        }

        /// <summary>
        /// Lists every size the screen supports once, largest first, and the current one if it
        /// isn't among them.
        /// </summary>
        private void ListSizes()
        {
            Vector2Int current = new(Display.width, Display.height);
            _sizes.Clear();
            _sizes.Add(current);
            foreach (Resolution resolution in Display.resolutions)
            {
                Vector2Int size = new(resolution.width, resolution.height);
                if (!_sizes.Contains(size))
                    _sizes.Add(size);
            }
            _sizes.Sort((a, b) => a.x != b.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
            _size.choices = _sizes.ConvertAll(NameOf);
            _size.SetValueWithoutNotify(NameOf(current));
        }

        /// <summary>
        /// Gives the window the chosen mode and size.
        /// </summary>
        private void ApplyWindow()
        {
            if (_mode.index < 0 || _size.index < 0)
                return;
            Vector2Int size = _sizes[_size.index];
            Display.SetResolution(size.x, size.y, _modes[_mode.index]);
        }

        /// <summary>
        /// How a size is written in the list.
        /// </summary>
        private static string NameOf(Vector2Int size)
        {
            return $"{size.x} x {size.y}";
        }
    }
}
