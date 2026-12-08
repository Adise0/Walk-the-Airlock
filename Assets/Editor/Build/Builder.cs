using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevBuild
{
    /// <summary>Dev server builds, release builds and the version bump.</summary>
    public static class Builder
    {
        /// <summary>True while a player build runs, so asset changes it causes aren't counted as edits.</summary>
        public static bool IsBuilding { get; private set; }

        /// <summary>Builds the development server to Builds/x.y.z/dev/Name-server.</summary>
        public static bool BuildDevServer(string reason)
        {
            var version = BuildConfig.Version;
            if (!BuildConfig.IsValidVersion(version))
            {
                BuildEvents.BuildFail($"Version '{version}' isn't in x.y.z form. Fix it in Project Settings > Player.");
                return false;
            }
            if (BuildConfig.IsReleased(version))
                BuildEvents.Warn($"{version} already has a release build. Dev builds go to {version}/dev, but you may want to bump the version.");

            // The running server locks its exe, so it has to stop before the build can replace it.
            DevServerLink.StopServer();

            var started = DateTime.UtcNow;
            var exe = BuildConfig.DevServerExe;
            if (!Build($"dev server {version} ({reason})", BuildConfig.ServerProfilePath, exe, BuildOptions.Development))
                return false;

            DevServerState.RecordBuild(exe, started);
            return true;
        }

        /// <summary>
        /// Clean-builds the release server and client for the current version, then bumps the
        /// patch version unless <paramref name="bump"/> is false.
        /// </summary>
        public static bool Release(bool bump, bool force, out string message)
        {
            var error = ReleaseCore(bump, force, out var summary);
            message = error ?? summary;
            return error == null;
        }

        // Returns null on success, or the error message.
        static string ReleaseCore(bool bump, bool force, out string summary)
        {
            summary = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return Error("Exit Play mode before releasing.");

            var version = BuildConfig.Version;
            if (!BuildConfig.IsValidVersion(version))
                return Error($"Version '{version}' isn't in x.y.z form. Fix it in Project Settings > Player.");

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return Error("Release cancelled: open scenes weren't saved.");

            var serverDir = BuildConfig.ReleaseServerDir(version);
            var clientDir = BuildConfig.ReleaseClientDir(version);
            if (BuildConfig.IsReleased(version))
            {
                if (!force)
                    return Error($"{version} is already released (Builds/{version}). Bump the version, or pass --force to rebuild it.");
                BuildEvents.Warn($"--force: deleting the existing {version} release builds.");
                DeleteDir(serverDir);
                DeleteDir(clientDir);
            }

            BuildEvents.Info($"Releasing {BuildConfig.Name} {version}" + (bump ? ", then bumping the patch version." : ", keeping the version."));

            string failedAt = null;
            if (!Build($"release server {version}", BuildConfig.ServerProfilePath, BuildConfig.ServerExe(serverDir), BuildOptions.CleanBuildCache))
                failedAt = "server";
            else if (!Build($"release client {version}", BuildConfig.ClientProfilePath, BuildConfig.ClientExe(clientDir), BuildOptions.CleanBuildCache))
                failedAt = "client";
            if (failedAt != null)
            {
                // A release is a pair: drop the partial output so a retry isn't blocked by it.
                DeleteDir(serverDir);
                DeleteDir(clientDir);
                return Error($"Release {version} failed at the {failedAt} build; partial output removed. The version was not bumped.");
            }

            summary = $"Released {version}: {BuildConfig.Relative(serverDir)} and {BuildConfig.Relative(clientDir)}.";
            if (bump)
            {
                BuildConfig.TryNextPatch(version, out var next);
                PlayerSettings.bundleVersion = next;
                AssetDatabase.SaveAssets();
                summary += $" Version is now {next}.";
            }
            BuildEvents.Info(summary);
            return null;
        }

        static string Error(string message)
        {
            BuildEvents.Error(message);
            return message;
        }

        /// <summary>Entry point for batch mode: -executeMethod DevBuild.Builder.ReleaseFromCommandLine [-noBump] [-force]</summary>
        public static void ReleaseFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            var bump = !args.Contains("-noBump");
            var force = args.Contains("-force");
            var code = 1;
            try
            {
                code = Release(bump, force, out _) ? 0 : 1;
            }
            catch (Exception e)
            {
                BuildEvents.Error("Release threw: " + e);
            }
            EditorApplication.Exit(code);
        }

        static bool Build(string label, string profilePath, string exePath, BuildOptions options)
        {
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(profilePath);
            if (profile == null)
            {
                BuildEvents.BuildFail($"No build profile at {profilePath}. Create it in File > Build Profiles (see README).");
                return false;
            }

            BuildEvents.BuildStart($"Building {label} -> {BuildConfig.Relative(exePath)}");
            Directory.CreateDirectory(Path.GetDirectoryName(exePath));

            BuildReport report;
            IsBuilding = true;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                {
                    buildProfile = profile,
                    locationPathName = exePath,
                    options = options,
                });
            }
            catch (Exception e)
            {
                BuildEvents.BuildFail($"Building {label} threw: {e.Message}");
                return false;
            }
            finally
            {
                IsBuilding = false;
            }

            var summary = report.summary;
            var seconds = summary.totalTime.TotalSeconds;
            if (summary.result == BuildResult.Succeeded)
            {
                BuildEvents.BuildOk($"Built {label} in {seconds:0.0}s ({summary.totalSize / (1024f * 1024f):0.0} MB).");
                return true;
            }

            var errors = report.steps
                .SelectMany(s => s.messages)
                .Where(m => m.type == LogType.Error || m.type == LogType.Exception)
                .Select(m => m.content.Trim())
                .Distinct()
                .Take(5)
                .ToList();
            var detail = errors.Count > 0 ? ": " + string.Join(" | ", errors) : ". See the Unity console for details.";
            BuildEvents.BuildFail($"Building {label} {summary.result.ToString().ToLowerInvariant()} after {seconds:0.0}s{detail}");
            return false;
        }

        static void DeleteDir(string dir)
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }

        const string k_ReleaseMenu = "Tools/Build/";

        [MenuItem(k_ReleaseMenu + "Release (bump patch)", priority = 100)]
        static void ReleaseMenuBump() => ReleaseFromMenu(true);

        [MenuItem(k_ReleaseMenu + "Release (keep version)", priority = 101)]
        static void ReleaseMenuKeep() => ReleaseFromMenu(false);

        static void ReleaseFromMenu(bool bump)
        {
            var ok = Release(bump, false, out var message);
            EditorUtility.DisplayDialog(ok ? "Release succeeded" : "Release failed", message, "OK");
        }
    }
}
