using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace DevBuild
{
    /// <summary>
    /// Appends progress lines to Logs/build-events.log, which Scripts/dev-server.sh and
    /// Scripts/release.sh follow and print. Each line is "kind&lt;TAB&gt;message".
    /// Kinds: info, warn, error, build-start, build-ok, build-fail.
    /// </summary>
    public static class BuildEvents
    {
        static readonly UTF8Encoding k_Utf8 = new UTF8Encoding(false);

        public static void Info(string message) => Write("info", message, LogType.Log);
        public static void Warn(string message) => Write("warn", message, LogType.Warning);
        public static void Error(string message) => Write("error", message, LogType.Error);
        public static void BuildStart(string message) => Write("build-start", message, LogType.Log);
        public static void BuildOk(string message) => Write("build-ok", message, LogType.Log);
        public static void BuildFail(string message) => Write("build-fail", message, LogType.Error);

        static void Write(string kind, string message, LogType logType)
        {
            Debug.unityLogger.Log(logType, "[Build] " + message);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BuildConfig.EventsLog));
                // One line per event: newlines in the message would split it.
                var line = kind + "\t" + message.Replace("\r", "").Replace("\n", " | ") + "\n";
                File.AppendAllText(BuildConfig.EventsLog, line, k_Utf8);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Build] Couldn't write " + BuildConfig.EventsLog + ": " + e.Message);
            }
        }

        /// <summary>Writes a file in one step, so a script polling for it never reads half of it.</summary>
        public static void WriteAtomic(string path, string contents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, contents.Replace("\r", ""), k_Utf8);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tmp, path);
        }
    }
}
