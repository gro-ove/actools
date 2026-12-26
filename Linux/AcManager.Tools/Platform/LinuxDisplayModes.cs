using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using AcManager.Tools.Helpers.AcSettings;
using FirstFloor.ModernUI.Helpers;
using Newtonsoft.Json.Linq;

namespace AcManager.Tools.Platform {
    /// <summary>
    /// Display modes for AC’s video settings, replacing EnumDisplaySettings and acVideoModes.dll. Asks KDE first
    /// (kscreen-doctor knows real refresh rates on Wayland), then xrandr (XWayland reports only approximate modes).
    /// </summary>
    public static class LinuxDisplayModes {
        private static IReadOnlyList<VideoSettings.ResolutionEntry> _cached;

        public static IReadOnlyList<VideoSettings.ResolutionEntry> Get() {
            if (_cached != null) return _cached;

            var modes = TryKScreen() ?? TryXrandr() ?? new List<(int W, int H, double Hz)> { (1920, 1080, 60d) };
            _cached = modes.Distinct()
                    .OrderByDescending(x => x.W * x.H).ThenByDescending(x => x.Hz)
                    .Select((x, i) => new VideoSettings.ResolutionEntry(i + 1, x.W, x.H, x.Hz))
                    .ToList();
            Logging.Write($"Display modes: {_cached.Count}, best: {_cached.FirstOrDefault()?.DisplayName}");
            return _cached;
        }

        private static string Run(string program, string arguments) {
            try {
                using (var process = Process.Start(new ProcessStartInfo(program, arguments) {
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
                })) {
                    if (process == null) return null;
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(5000);
                    return process.ExitCode == 0 ? output : null;
                }
            } catch (Exception) {
                return null; // Not installed
            }
        }

        private static List<(int W, int H, double Hz)> TryKScreen() {
            var json = Run("kscreen-doctor", "-j");
            if (json == null) return null;
            try {
                // Primary output is the one with priority 1.
                var output = JObject.Parse(json)["outputs"]?.OfType<JObject>()
                        .Where(x => (bool?)x["connected"] == true && (bool?)x["enabled"] == true)
                        .OrderBy(x => (int?)x["priority"] ?? int.MaxValue).FirstOrDefault();
                var result = output?["modes"]?.OfType<JObject>().Select(x => (
                        W: (int)x["size"]["width"], H: (int)x["size"]["height"],
                        Hz: Math.Round((double)x["refreshRate"], 2))).ToList();
                return result?.Count > 0 ? result : null;
            } catch (Exception e) {
                Logging.Warning(e);
                return null;
            }
        }

        private static List<(int W, int H, double Hz)> TryXrandr() {
            var text = Run("xrandr", "--query");
            if (text == null) return null;
            var result = new List<(int, int, double)>();
            var inPrimary = false;
            foreach (var line in text.Split('\n')) {
                if (!line.StartsWith(" ")) {
                    inPrimary = line.Contains(" connected primary") || (result.Count == 0 && line.Contains(" connected"));
                    continue;
                }
                if (!inPrimary) continue;
                var m = Regex.Match(line, @"^\s+(\d+)x(\d+)\S*\s+(.*)$");
                if (!m.Success) continue;
                foreach (Match rate in Regex.Matches(m.Groups[3].Value, @"(\d+(?:\.\d+)?)")) {
                    result.Add((int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
                            Math.Round(double.Parse(rate.Value, CultureInfo.InvariantCulture), 2)));
                }
            }
            return result.Count > 0 ? result : null;
        }
    }
}
