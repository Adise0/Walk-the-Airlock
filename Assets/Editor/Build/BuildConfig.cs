using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DevBuild
{
    /// <summary>
    /// Names, paths and version rules for every build. Builds land in:
    ///   Builds/x.y.z/dev/Name-server   dev server (rebuilt on Play when stale)
    ///   Builds/x.y.z/Name-server       release server
    ///   Builds/x.y.z/Name-client       release client
    /// </summary>
    public static class BuildConfig
    {
        // Build profiles (File > Build Profiles). Server: "Windows Server". Client: "Windows".
        public const string ServerProfilePath = "Assets/Settings/Build Profiles/Server.asset";
        public const string ClientProfilePath = "Assets/Settings/Build Profiles/Client.asset";

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string BuildsRoot => Path.Combine(ProjectRoot, "Builds");

        /// <summary>Folder for files shared with the Scripts/*.sh tools.</summary>
        public static string SignalDir => Path.Combine(ProjectRoot, "Library", "DevBuild");

        /// <summary>Progress lines the shell scripts print to the terminal.</summary>
        public static string EventsLog => Path.Combine(ProjectRoot, "Logs", "build-events.log");

        /// <summary>Product name with whitespace and characters invalid in file names removed.</summary>
        public static string Name
        {
            get
            {
                var invalid = Path.GetInvalidFileNameChars();
                var name = new string(PlayerSettings.productName.Where(c => !char.IsWhiteSpace(c) && !invalid.Contains(c)).ToArray());
                return string.IsNullOrEmpty(name) ? "Game" : name;
            }
        }

        public static string Version => PlayerSettings.bundleVersion.Trim();

        public static string DevServerDir(string version) => Path.Combine(BuildsRoot, version, "dev", Name + "-server");
        public static string ReleaseServerDir(string version) => Path.Combine(BuildsRoot, version, Name + "-server");
        public static string ReleaseClientDir(string version) => Path.Combine(BuildsRoot, version, Name + "-client");

        public static string ServerExe(string dir) => Path.Combine(dir, Name + "-server.exe");
        public static string ClientExe(string dir) => Path.Combine(dir, Name + ".exe");

        public static string DevServerExe => ServerExe(DevServerDir(Version));

        /// <summary>Whether a release pair already exists for this version.</summary>
        public static bool IsReleased(string version) =>
            Directory.Exists(ReleaseServerDir(version)) || Directory.Exists(ReleaseClientDir(version));

        static readonly Regex k_Semver = new Regex(@"^(\d+)\.(\d+)\.(\d+)$");

        public static bool TryNextPatch(string version, out string next)
        {
            var m = k_Semver.Match(version);
            if (!m.Success)
            {
                next = null;
                return false;
            }
            next = $"{m.Groups[1].Value}.{m.Groups[2].Value}.{int.Parse(m.Groups[3].Value) + 1}";
            return true;
        }

        public static bool IsValidVersion(string version) => k_Semver.IsMatch(version);

        /// <summary>Path relative to the project root, with forward slashes, for log messages.</summary>
        public static string Relative(string path)
        {
            var root = ProjectRoot.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            var rel = full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : full;
            return rel.Replace('\\', '/');
        }
    }
}
