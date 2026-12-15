using System.Linq;
using Unity.Multiplayer.PlayMode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevBuild
{
    /// <summary>
    /// When you press Play: if the dev server is fresh and no scene is modified, asks
    /// Scripts/dev-server.sh to start it and lets Play continue. Otherwise it cancels Play, prompts
    /// to save modified scenes, rebuilds the server if needed and (re)starts it, then asks you to
    /// press Play again: entering Play from code would leave Multiplayer Play Mode clones behind.
    /// Toggle with Tools > Dev Server > Build Before Play.
    /// Only the main editor runs it. Multiplayer Play Mode clones also load this class, but they
    /// keep their own copy of the toggle (stored per data path, and theirs differs), which would
    /// default to on and make every clone try to build the server too.
    /// </summary>
    [InitializeOnLoad]
    public static class DevServerPlayHook
    {
        const string k_MenuRoot = "Tools/Dev Server/";
        const string k_ToggleMenu = k_MenuRoot + "Build Before Play";

        // Set once the server is prepared, so the next Play press goes straight through even if
        // scenes are still modified (the user chose "Don't Save").
        static bool s_Prepared;

        static DevServerPlayHook()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>
        /// The Build Before Play switch. Stored in WTA.Session.DevServerPrefs so the game's
        /// session start-up can also read it (to join the dev server instead of being the server).
        /// </summary>
        public static bool Enabled
        {
            get => WTA.Session.DevServerPrefs.BuildBeforePlay;
            set => WTA.Session.DevServerPrefs.BuildBeforePlay = value;
        }

        [MenuItem(k_ToggleMenu, priority = 0)]
        static void Toggle() => Enabled = !Enabled;

        [MenuItem(k_ToggleMenu, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(k_ToggleMenu, Enabled);
            return true;
        }

        [MenuItem(k_MenuRoot + "Rebuild Now", priority = 1)]
        static void RebuildNow()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Build] Exit Play mode before rebuilding the dev server.");
                return;
            }
            if (!SaveScenesIfUserWants())
                return;
            if (Builder.BuildDevServer("rebuild requested"))
                DevServerLink.RequestServer(BuildConfig.DevServerExe, restart: true);
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (!CurrentPlayer.IsMainEditor)
                return;
            if (change != PlayModeStateChange.ExitingEditMode || !Enabled)
                return;
            if (s_Prepared)
            {
                s_Prepared = false;
                return;
            }

            if (!AnySceneDirty() && !DevServerState.IsStale(out _))
            {
                DevServerLink.RequestServer(BuildConfig.DevServerExe, restart: false);
                return;
            }

            // Dialogs and builds can't run while Play mode is starting: cancel, prepare, re-enter.
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += PrepareThenPlay;
        }

        static void PrepareThenPlay()
        {
            if (!SaveScenesIfUserWants())
            {
                Debug.Log("[Build] Play cancelled.");
                return;
            }

            if (DevServerState.IsStale(out var reason))
            {
                if (!Builder.BuildDevServer(reason))
                {
                    Debug.LogError("[Build] The dev server build failed, so Play mode was not entered. Fix the errors and press Play again.");
                    return;
                }
                DevServerLink.RequestServer(BuildConfig.DevServerExe, restart: true);
            }
            else
            {
                DevServerLink.RequestServer(BuildConfig.DevServerExe, restart: false);
            }

            // Entering Play from code only starts the main editor: Multiplayer Play Mode clones
            // follow a Play press, not isPlaying. So ask for the press instead.
            s_Prepared = true;
            Debug.Log("[Build] Dev server ready. Press Play again to start the main editor and every clone.");
        }

        static bool AnySceneDirty()
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Builds use the scenes saved on disk, so offer to save first. Returns false if the
        /// user cancelled. "Don't Save" builds without the unsaved changes.
        /// </summary>
        static bool SaveScenesIfUserWants()
        {
            var dirtyBefore = Enumerable.Range(0, SceneManager.sceneCount)
                .Select(SceneManager.GetSceneAt)
                .Where(s => s.isDirty)
                .ToList();
            if (dirtyBefore.Count == 0)
                return true;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;

            // Don't rely on the import callback having run yet: a saved scene means a stale server.
            if (dirtyBefore.Any(s => s.IsValid() && !s.isDirty))
                DevServerState.MarkChanged();
            return true;
        }
    }
}
