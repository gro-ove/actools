using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using JetBrains.Annotations;

namespace AcTools.Platform {
    /// <summary>
    /// Finds Windows programs running under Wine/Proton. Process.GetProcessesByName("acs") doesn’t work for them:
    /// Wine processes show up in /proc as “acs.exe” (truncated to 15 characters), with the Windows path in argv[0].
    /// </summary>
    public static class WineProcesses {
        /// <param name="exeName">For example “acs.exe” or “acs” (case-insensitive).</param>
        [NotNull]
        public static Process[] GetByName([NotNull] string exeName) {
            var wanted = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exeName : exeName + ".exe";
            var result = new List<Process>();

            foreach (var dir in SafeGetDirectories("/proc")) {
                if (!int.TryParse(Path.GetFileName(dir), out var pid)) continue;
                if (!Matches(dir, wanted)) continue;
                try {
                    result.Add(Process.GetProcessById(pid));
                } catch (ArgumentException) {
                    // Exited in the meantime.
                }
            }

            return result.ToArray();
        }

        [CanBeNull]
        public static Process FirstByName([NotNull] string exeName) {
            return GetByName(exeName).FirstOrDefault();
        }

        public static bool IsRunning([NotNull] string exeName) {
            return GetByName(exeName).Length > 0;
        }

        private static bool Matches(string procDir, string wanted) {
            try {
                var cmdline = File.ReadAllText(Path.Combine(procDir, "cmdline"));
                var argv0 = cmdline.Split('\0')[0];
                var name = argv0.Substring(Math.Max(argv0.LastIndexOf('\\'), argv0.LastIndexOf('/')) + 1);
                if (string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) return true;

                var comm = File.ReadAllText(Path.Combine(procDir, "comm")).TrimEnd('\n');
                return comm.Length > 0 && string.Equals(comm, wanted.Length > 15 ? wanted.Substring(0, 15) : wanted,
                        StringComparison.OrdinalIgnoreCase) && argv0.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            } catch (Exception) {
                return false;
            }
        }

        private static IEnumerable<string> SafeGetDirectories(string path) {
            try {
                return Directory.GetDirectories(path);
            } catch (Exception) {
                return Array.Empty<string>();
            }
        }
    }
}
