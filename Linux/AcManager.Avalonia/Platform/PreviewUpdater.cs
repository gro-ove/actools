using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Presets;
using AcTools.Platform;
using JetBrains.Annotations;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// Car previews with CM’s own renderer: CustomPreviewUpdater.exe (built from this repository by
    /// packaging/build-showroom.sh, run in AC’s Proton prefix like Custom Showroom) shoots every skin of a car with one
    /// of CM’s “Custom Previews” presets (the built-in ones from CM’s data, or presets saved in CM on Windows) and
    /// writes the skins’ preview.jpg.
    /// </summary>
    public static class PreviewUpdater {
        private const string ExeName = "CustomPreviewUpdater.exe";

        public static readonly PresetsCategory Category = new PresetsCategory("Custom Previews");

        [CanBeNull]
        public static string FindExecutable() => WindowsTools.Find("CustomPreviewUpdater", ExeName, "ACTOOLS_PREVIEW_UPDATER");

        [CanBeNull]
        public static string WhyUnavailable() => WindowsTools.WhyUnavailable(FindExecutable(), "The previews tool");

        /// <summary>CM’s Custom Previews presets: built-in (from CM’s data) and saved ones.</summary>
        public static IReadOnlyList<ISavedPresetEntry> GetPresets() {
            try {
                return PresetsManager.Instance.GetSavedPresets(Category).OrderBy(x => x.IsBuiltIn ? 1 : 0).ThenBy(x => x.DisplayName).ToList();
            } catch (Exception) {
                return new ISavedPresetEntry[0];
            }
        }

        /// <summary>
        /// Shoots new previews for every skin of the car. The preset is written to a temporary file for the tool (built-in
        /// presets have no file of their own). Returns the tool’s output, for errors.
        /// </summary>
        public static Task<string> UpdateAsync([NotNull] string carId, [NotNull] ISavedPresetEntry preset, CancellationToken cancellation)
                => UpdateAsync(new[] { carId }, preset, cancellation);

        /// <summary>Several cars in one run of the tool (one Proton start). Car IDs are matched exactly.</summary>
        public static async Task<string> UpdateAsync([NotNull] IReadOnlyList<string> carIds, [NotNull] ISavedPresetEntry preset, CancellationToken cancellation) {
            var why = WhyUnavailable();
            if (why != null) throw new InvalidOperationException(why);
            var env = ProtonEnvironment.Instance;
            var acRoot = AcRootDirectory.Instance.Value ?? throw new InvalidOperationException("AC’s folder isn’t set");
            var presetFile = Path.Combine(Path.GetTempPath(), $"cm-preview-preset-{Guid.NewGuid():N}.cmpreset");
            File.WriteAllBytes(presetFile, preset.ReadBinaryData());
            try {
                return await WindowsTools.RunAsync(FindExecutable(),
                        new[] { "--root", env.ToWindowsPath(acRoot), "--preset", env.ToWindowsPath(presetFile), "--verbose" }.Concat(carIds),
                        cancellation).ConfigureAwait(false);
            } finally {
                try {
                    File.Delete(presetFile);
                } catch (Exception) {
                    // Temporary file.
                }
            }
        }
    }
}
