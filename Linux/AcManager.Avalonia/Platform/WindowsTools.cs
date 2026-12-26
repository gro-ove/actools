using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AcTools.Platform;
using JetBrains.Annotations;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s Windows render tools (Custom Showroom, CustomPreviewUpdater, the port’s TrackMapTool), built by
    /// packaging/build-showroom.sh and run in AC’s Proton prefix.
    /// </summary>
    public static class WindowsTools {
        /// <summary>
        /// The environment variable first, then windows-tools/&lt;folder&gt; next to the app (releases), then
        /// dist/windows-tools/&lt;folder&gt; in the source tree (running from a build).
        /// </summary>
        [CanBeNull]
        public static string Find([NotNull] string folder, [NotNull] string exeName, [CanBeNull] string environmentVariable) {
            var overridden = environmentVariable == null ? null : Environment.GetEnvironmentVariable(environmentVariable);
            if (!string.IsNullOrWhiteSpace(overridden)) return File.Exists(overridden) ? overridden : null;
            var next = Path.Combine(AppContext.BaseDirectory, "windows-tools", folder, exeName);
            if (File.Exists(next)) return next;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) {
                var candidate = Path.Combine(dir.FullName, "dist", "windows-tools", folder, exeName);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        /// <summary>The 32-bit .NET Framework 4 (the tools are 32-bit, as CM is) in AC’s prefix.</summary>
        public static bool HasNetFramework() {
            var prefix = ProtonEnvironment.Instance.PrefixPath;
            return prefix != null && File.Exists(Path.Combine(prefix, "drive_c", "windows", "Microsoft.NET", "Framework", "v4.0.30319", "clr.dll"));
        }

        /// <summary>Null when the tool can run; otherwise what’s missing, for the user.</summary>
        [CanBeNull]
        public static string WhyUnavailable([CanBeNull] string executable, [NotNull] string toolName) {
            if (executable == null) {
                return $"{toolName} isn’t built. Run Linux/packaging/build-showroom.sh (it needs .NET Framework 4.8 in AC’s prefix).";
            }
            if (!HasNetFramework()) {
                return $"AC’s Proton prefix has no .NET Framework 4.8, which {toolName} runs on. Install it with "
                        + "“protontricks 244210 dotnet48” (GE-Proton installs it by itself when AC starts).";
            }
            return null;
        }

        /// <summary>
        /// Runs a tool through Proton and waits for it; arguments go as they are (use ToWindowsPath for paths). Throws
        /// with the tool’s output when it fails. Returns its output.
        /// </summary>
        public static async Task<string> RunAsync([NotNull] string executable, IEnumerable<string> arguments, CancellationToken cancellation) {
            var info = new ProtonStarter(ProtonEnvironment.Instance).CreateStartInfo(executable);
            info.WorkingDirectory = Path.GetDirectoryName(executable);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            foreach (var arg in arguments) info.ArgumentList.Add(arg);
            using (var process = Process.Start(info) ?? throw new InvalidOperationException("Can’t start " + Path.GetFileName(executable))) {
                var output = new StringBuilder();
                void Add(string line) {
                    if (line == null || line.StartsWith("ProtonFixes") || line.Contains(":fixme:")) return;
                    lock (output) output.AppendLine(line);
                }
                process.OutputDataReceived += (s, e) => Add(e.Data);
                process.ErrorDataReceived += (s, e) => Add(e.Data);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                using (cancellation.Register(() => {
                    try {
                        process.Kill(true);
                    } catch (Exception) {
                        // Already gone.
                    }
                })) {
                    await process.WaitForExitAsync(cancellation).ConfigureAwait(false);
                }
                if (process.ExitCode != 0) {
                    throw new InvalidOperationException($"{Path.GetFileName(executable)} stopped with code {process.ExitCode}:\n{output}");
                }
                return output.ToString();
            }
        }
    }
}
