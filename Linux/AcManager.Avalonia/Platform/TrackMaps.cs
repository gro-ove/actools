using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Tools.Objects;
using AcTools.Platform;
using AcTools.Utils;
using JetBrains.Annotations;

namespace AcManager.Avalonia.Platform {
    public enum TrackMapSource {
        /// <summary>The layout’s AI lane (ai/fast_lane.ai), with the pit lane when it’s there: CM’s “Update map (AI lane)”.</summary>
        AiLane,

        /// <summary>The track’s model: road meshes picked by a name filter, CM’s “Update map”.</summary>
        Model
    }

    /// <summary>
    /// Track maps (map.png + data/map.ini) and outlines (ui/outline.png) with CM’s own renderers, through the port’s
    /// TrackMapTool (built with CM’s Windows tools and run under Proton). Everything is rendered into a work folder
    /// first; saving moves the track’s current files to the bin and copies the new ones in, as CM does.
    /// </summary>
    public static class TrackMaps {
        /// <summary>CM’s default for picking road meshes when the track has no surfaces to go by.</summary>
        public const string DefaultFilter = @"\d+(ROAD|ASPHALT)";

        [CanBeNull]
        public static string FindExecutable() => WindowsTools.Find("TrackMapTool", "TrackMapTool.exe", "ACTOOLS_TRACK_MAP_TOOL");

        [CanBeNull]
        public static string WhyUnavailable() => WindowsTools.WhyUnavailable(FindExecutable(), "The track map tool");

        public static bool HasAiLane(TrackObjectBase track) => File.Exists(track.AiLaneFastFilename);

        /// <summary>models.ini (several kn5 files) or the track’s main kn5, as CM picks it.</summary>
        [CanBeNull]
        public static string GetModel(TrackObjectBase track) {
            if (File.Exists(track.ModelsFilename)) return track.ModelsFilename;
            var kn5 = Path.Combine(track.MainTrackObject.Location, track.MainTrackObject.Id + ".kn5");
            return File.Exists(kn5) ? kn5 : null;
        }

        /// <summary>
        /// CM’s starting filter for the model: the surfaces (the track’s data/surfaces.ini, then AC’s system/data/surfaces.ini)
        /// that are valid track with grip over 90% and aren’t kerbs, as mesh name patterns (“1ROAD”, “ROAD12”…); without any,
        /// <see cref="DefaultFilter"/>. Same logic as CM’s TrackMapRendererTools.
        /// </summary>
        public static string GetDefaultFilter(TrackObjectBase track) {
            try {
                var files = new List<string> { Path.Combine(track.DataDirectory, "surfaces.ini") };
                var root = AcManager.Tools.Managers.AcRootDirectory.Instance.Value;
                if (root != null) files.Add(Path.Combine(root, "system", "data", "surfaces.ini"));
                var keys = new List<string>();
                foreach (var file in files.Where(File.Exists)) {
                    foreach (var section in new AcTools.DataFile.IniFile(file).GetSections("SURFACE")) {
                        var key = section.GetNonEmpty("KEY");
                        if (key == null || keys.Contains(key)) continue;
                        if (section.GetBool("IS_VALID_TRACK", false) && section.GetDouble("FRICTION", 0.8) > 0.9
                                && !string.Equals(section.GetNonEmpty("WAV"), "kerb.wav", StringComparison.OrdinalIgnoreCase)) {
                            keys.Add(key);
                        }
                    }
                }
                if (keys.Count == 0) return DefaultFilter;
                string Group(IEnumerable<string> list) {
                    var joined = string.Join("|", list.Select(System.Text.RegularExpressions.Regex.Escape));
                    return joined.Contains('|') ? $"({joined})" : joined;
                }
                var digit = Group(keys.Where(x => char.IsDigit(x[0])));
                var digitless = Group(keys.Where(x => !char.IsDigit(x[0])));
                return string.Join("|", new[] {
                    string.IsNullOrEmpty(digit) ? null : $@"\d*{digit}",
                    string.IsNullOrEmpty(digitless) ? null : $@"\d+{digitless}"
                }.Where(x => x != null));
            } catch (Exception) {
                return DefaultFilter;
            }
        }

        public static string CreateWorkFolder() {
            var folder = Path.Combine(Path.GetTempPath(), "cm-track-map-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            return folder;
        }

        /// <summary>
        /// Renders work/map.png and work/data/map.ini (laid out as in a track, so an outline can be made from it).
        /// </summary>
        public static async Task RenderMapAsync(TrackObjectBase track, TrackMapSource source, double laneWidth, [CanBeNull] string filter,
                string workFolder, CancellationToken cancellation) {
            var why = WhyUnavailable();
            if (why != null) throw new InvalidOperationException(why);
            var env = ProtonEnvironment.Instance;
            var args = new List<string>();
            if (source == TrackMapSource.AiLane) {
                if (!HasAiLane(track)) throw new InvalidOperationException("This layout has no AI lane (ai/fast_lane.ai)");
                args.AddRange(new[] { "ai", env.ToWindowsPath(track.AiLaneFastFilename), env.ToWindowsPath(workFolder),
                        laneWidth.ToString(CultureInfo.InvariantCulture) });
            } else {
                var model = GetModel(track) ?? throw new InvalidOperationException("The track’s model wasn’t found");
                args.AddRange(new[] { model.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) ? "models" : "kn5", env.ToWindowsPath(model),
                        env.ToWindowsPath(workFolder), string.IsNullOrWhiteSpace(filter) ? DefaultFilter : filter });
            }
            await WindowsTools.RunAsync(FindExecutable(), args, cancellation).ConfigureAwait(false);
            var ini = Path.Combine(workFolder, "map.ini");
            if (!File.Exists(Path.Combine(workFolder, "map.png")) || !File.Exists(ini)) throw new InvalidOperationException("The map wasn’t saved");
            Directory.CreateDirectory(Path.Combine(workFolder, "data"));
            File.Move(ini, Path.Combine(workFolder, "data", "map.ini"), true);
        }

        public class OutlineOptions {
            /// <summary>Degrees (the renderer takes radians, as CM’s slider converts).</summary>
            public double Rotation;

            public double Scale = 0.82, OffsetX, OffsetY, ExtraWidth = 0.5;

            public override string ToString() => string.Format(CultureInfo.InvariantCulture,
                    "rotation={0};scale={1};offsetx={2};offsety={3};width={4}", Rotation * Math.PI / 180d, Scale, OffsetX, OffsetY, ExtraWidth);
        }

        /// <summary>
        /// Renders work/outline.png from a map.png (with data/map.ini next to it: the track’s own or a new one in the work folder).
        /// </summary>
        public static async Task RenderOutlineAsync(string mapPng, OutlineOptions options, string workFolder, CancellationToken cancellation) {
            var why = WhyUnavailable();
            if (why != null) throw new InvalidOperationException(why);
            var env = ProtonEnvironment.Instance;
            var outline = Path.Combine(workFolder, "outline.png");
            if (File.Exists(outline)) File.Delete(outline);
            await WindowsTools.RunAsync(FindExecutable(), new[] { "outline", env.ToWindowsPath(mapPng), env.ToWindowsPath(workFolder), options.ToString() },
                    cancellation).ConfigureAwait(false);
            if (!File.Exists(outline)) throw new InvalidOperationException("The outline wasn’t saved");
        }

        /// <summary>The track’s map.png and data/map.ini go to the bin; the new ones from the work folder replace them.</summary>
        public static void SaveMap(TrackObjectBase track, string workFolder) {
            var ini = Path.Combine(track.DataDirectory, "map.ini");
            FileUtils.Recycle(track.MapImage, ini);
            Directory.CreateDirectory(track.DataDirectory);
            File.Copy(Path.Combine(workFolder, "map.png"), track.MapImage, true);
            File.Copy(Path.Combine(workFolder, "data", "map.ini"), ini, true);
        }

        public static void SaveOutline(TrackObjectBase track, string workFolder) {
            FileUtils.Recycle(track.OutlineImage);
            Directory.CreateDirectory(Path.GetDirectoryName(track.OutlineImage) ?? "");
            File.Copy(Path.Combine(workFolder, "outline.png"), track.OutlineImage, true);
        }
    }
}
