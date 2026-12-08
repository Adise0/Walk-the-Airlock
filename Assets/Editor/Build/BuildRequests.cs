using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DevBuild
{
    /// <summary>
    /// Lets Scripts/release.sh run a release through this editor when it has the project open
    /// (batch mode can't open a project that's already open).
    ///   release.request  written by the script: options, one per line ("no-bump", "force")
    ///   release.result   written here: "succeeded" or "failed", then a message
    /// The editor deletes the request when it picks it up.
    /// </summary>
    [InitializeOnLoad]
    static class BuildRequests
    {
        static string RequestFile => Path.Combine(BuildConfig.SignalDir, "release.request");
        static string ResultFile => Path.Combine(BuildConfig.SignalDir, "release.result");

        static double s_NextPoll;

        static BuildRequests()
        {
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < s_NextPoll)
                return;
            s_NextPoll = EditorApplication.timeSinceStartup + 1.0;

            if (!File.Exists(RequestFile))
                return;
            // Wait for a quiet moment; release.sh tells the user if this takes too long.
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || Builder.IsBuilding)
                return;

            string[] options;
            try
            {
                options = File.ReadAllLines(RequestFile).Select(l => l.Trim()).ToArray();
                File.Delete(RequestFile);
            }
            catch (IOException)
            {
                return; // Still being written; try again next poll.
            }

            var bump = !options.Contains("no-bump");
            var force = options.Contains("force");
            EditorApplication.delayCall += () => RunRelease(bump, force);
        }

        static void RunRelease(bool bump, bool force)
        {
            bool ok;
            string message;
            try
            {
                ok = Builder.Release(bump, force, out message);
            }
            catch (Exception e)
            {
                ok = false;
                message = "Release threw: " + e.Message;
                Debug.LogException(e);
            }
            BuildEvents.WriteAtomic(ResultFile, (ok ? "succeeded" : "failed") + "\n" + message + "\n");
        }
    }
}
