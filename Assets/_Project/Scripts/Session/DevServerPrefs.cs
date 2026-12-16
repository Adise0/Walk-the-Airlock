#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace WTA.Session
{
    /// <summary>
    /// Editor-only: the "Build Before Play" switch of the dev-server tooling (Tools > Dev Server).
    /// Lives in game code, not under Assets/Editor, so both the tooling (DevBuild.DevServerPlayHook)
    /// and <see cref="SessionBootstrap"/> can read it: game code can't see editor-folder code, but
    /// editor-folder code can see game code. When on, a dev-server build is the server and the main
    /// editor joins it; when off, the main editor is the server.
    /// </summary>
    public static class DevServerPrefs
    {
        /// <summary>
        /// EditorPrefs key, per project folder. Multiplayer Play Mode clones run from another
        /// folder and so read a different value; only the main editor should use this.
        /// </summary>
        private static readonly string BuildBeforePlayKey = "DevBuild.BuildBeforePlay:" + Application.dataPath;

        /// <summary>
        /// True when pressing Play builds and starts the dev server first.
        /// </summary>
        public static bool BuildBeforePlay
        {
            get => EditorPrefs.GetBool(BuildBeforePlayKey, true);
            set => EditorPrefs.SetBool(BuildBeforePlayKey, value);
        }
    }
}
#endif
