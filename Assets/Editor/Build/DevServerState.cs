using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DevBuild
{
    /// <summary>
    /// Tracks whether the dev server build is older than the project. Stored in
    /// Library/DevBuild/state.json so it survives editor restarts.
    /// </summary>
    public static class DevServerState
    {
        [Serializable]
        class Data
        {
            public long lastChangeTicks;
            public long builtStartTicks;
            public string builtExe;
        }

        static string StatePath => Path.Combine(BuildConfig.SignalDir, "state.json");

        static Data Load()
        {
            try
            {
                if (File.Exists(StatePath))
                    return JsonUtility.FromJson<Data>(File.ReadAllText(StatePath)) ?? new Data();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Build] Couldn't read " + StatePath + ", treating the dev server as stale: " + e.Message);
            }
            return new Data();
        }

        static void Save(Data data)
        {
            Directory.CreateDirectory(BuildConfig.SignalDir);
            File.WriteAllText(StatePath, JsonUtility.ToJson(data, true));
        }

        public static void MarkChanged()
        {
            var data = Load();
            data.lastChangeTicks = DateTime.UtcNow.Ticks;
            Save(data);
        }

        /// <summary>Records a successful build that started at <paramref name="startedUtc"/>.</summary>
        public static void RecordBuild(string exe, DateTime startedUtc)
        {
            var data = Load();
            data.builtStartTicks = startedUtc.Ticks;
            data.builtExe = Path.GetFullPath(exe);
            Save(data);
        }

        public static bool IsStale(out string reason)
        {
            var exe = Path.GetFullPath(BuildConfig.DevServerExe);
            if (!File.Exists(exe))
            {
                reason = $"no dev server build for {BuildConfig.Version}";
                return true;
            }

            var data = Load();
            if (!string.Equals(data.builtExe, exe, StringComparison.OrdinalIgnoreCase))
            {
                reason = "the existing build wasn't made by this editor";
                return true;
            }
            if (data.lastChangeTicks > data.builtStartTicks)
            {
                reason = "assets changed";
                return true;
            }

            // Project settings and packages don't go through the asset import pipeline.
            var built = new DateTime(data.builtStartTicks, DateTimeKind.Utc);
            var root = BuildConfig.ProjectRoot;
            foreach (var file in Directory.GetFiles(Path.Combine(root, "ProjectSettings"), "*.asset"))
            {
                if (File.GetLastWriteTimeUtc(file) > built)
                {
                    reason = "project settings changed";
                    return true;
                }
            }
            foreach (var file in new[] { "manifest.json", "packages-lock.json" })
            {
                var path = Path.Combine(root, "Packages", file);
                if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > built)
                {
                    reason = "packages changed";
                    return true;
                }
            }

            reason = null;
            return false;
        }
    }

    /// <summary>Marks the dev server stale whenever an asset is imported, deleted or moved.</summary>
    class DevServerChangeTracker : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (Builder.IsBuilding)
                return;
            if (imported.Length + deleted.Length + moved.Length == 0)
                return;
            DevServerState.MarkChanged();
        }
    }
}
