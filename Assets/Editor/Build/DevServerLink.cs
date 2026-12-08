using System;
using System.Diagnostics;
using System.IO;
using Debug = UnityEngine.Debug;

namespace DevBuild
{
    /// <summary>
    /// Talks to Scripts/dev-server.sh through files in Library/DevBuild:
    ///   supervisor.alive  touched by the script about every half second while it runs
    ///   server.request    written by the editor: "restart" or "ensure", then the exe path
    /// </summary>
    public static class DevServerLink
    {
        static string AliveFile => Path.Combine(BuildConfig.SignalDir, "supervisor.alive");
        static string RequestFile => Path.Combine(BuildConfig.SignalDir, "server.request");

        public static bool SupervisorRunning =>
            File.Exists(AliveFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(AliveFile) < TimeSpan.FromSeconds(5);

        /// <summary>
        /// Asks dev-server.sh to run the server. "ensure" starts it only if it isn't already
        /// running this exe; "restart" always starts it fresh.
        /// </summary>
        public static void RequestServer(string exe, bool restart)
        {
            if (!SupervisorRunning)
            {
                Debug.LogWarning("[Build] Scripts/dev-server.sh isn't running, so the dev server won't start. Run it in a terminal.");
                return;
            }
            BuildEvents.WriteAtomic(RequestFile, (restart ? "restart" : "ensure") + "\n" + Path.GetFullPath(exe) + "\n");
        }

        /// <summary>Kills any process running the current dev server exe and waits for it to exit.</summary>
        public static void StopServer()
        {
            var exe = Path.GetFullPath(BuildConfig.DevServerExe);
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            {
                try
                {
                    // Only the dev build: a release server you're testing by hand keeps running.
                    if (!string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
                        continue;
                    BuildEvents.Info($"Stopping the dev server (PID {process.Id}) so it can be rebuilt.");
                    process.Kill();
                    if (!process.WaitForExit(10000))
                        BuildEvents.Warn($"Dev server PID {process.Id} didn't exit within 10s; the build may fail to replace its exe.");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Build] Couldn't stop process {process.Id}: {e.Message}");
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
    }
}
