using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.CustomShowroom;
using AcManager.Tools.Objects;
using AcTools.Platform;
using AcTools.Utils;
using JetBrains.Annotations;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s ambient shadows (body_shadow.png, tyre_0…3_shadow.png) with CM’s own renderer, through the port’s TrackMapTool
    /// under Proton, and CM’s saved settings (AmbientShadowParams, shared with Custom Showroom’s tool on Windows). The
    /// tool renders into a work folder; the car’s current files go to the bin, as CM does, and the new ones are copied in.
    /// </summary>
    public static class AmbientShadows {
        public static readonly string[] FileNames = { "body_shadow.png", "tyre_0_shadow.png", "tyre_1_shadow.png", "tyre_2_shadow.png", "tyre_3_shadow.png" };

        public static string WhyUnavailable() => TrackMaps.WhyUnavailable();

        private static string Options(AmbientShadowParams p) {
            string B(bool v) => v ? "1" : "0";
            return string.Format(CultureInfo.InvariantCulture,
                    "diffusion={0};brightness={1};iterations={2};hidewheels={3};fade={4};correctlighting={5};poisson={6};extrablur={7};updelta={8};body={9};wheel={10}",
                    p.Diffusion, p.Brightness, p.Iterations, B(p.HideWheels), B(p.Fade), B(p.CorrectLighting), B(p.PoissonSampling),
                    B(p.ExtraBlur), p.UpDelta, p.BodyMultiplier, p.WheelMultiplier);
        }

        /// <summary>Renders and saves the car’s ambient shadows with CM’s last used settings.</summary>
        public static async Task UpdateAsync([NotNull] CarObject car, CancellationToken cancellation) {
            var why = WhyUnavailable();
            if (why != null) throw new InvalidOperationException(why);
            var kn5 = AcPaths.GetMainCarFilename(car.Location, car.AcdData, false);
            if (kn5 == null || !File.Exists(kn5)) throw new InvalidOperationException("The car’s model wasn’t found");

            var work = TrackMaps.CreateWorkFolder();
            try {
                var env = ProtonEnvironment.Instance;
                string output;
                try {
                    output = await WindowsTools.RunAsync(TrackMaps.FindExecutable(),
                            new[] { "shadows", env.ToWindowsPath(kn5), env.ToWindowsPath(work), Options(new AmbientShadowParams()) },
                            cancellation).ConfigureAwait(false);
                } catch (InvalidOperationException e) when (File.Exists(Path.Combine(work, "TrackMapTool.log"))) {
                    // Proton doesn’t pass the tool’s output through reliably; it writes its error next to the result.
                    throw new InvalidOperationException(File.ReadAllText(Path.Combine(work, "TrackMapTool.log")), e);
                }
                var made = FileNames.Where(x => File.Exists(Path.Combine(work, x))).ToList();
                if (!made.Contains("body_shadow.png")) {
                    var log = Path.Combine(work, "TrackMapTool.log");
                    throw new InvalidOperationException("The shadows weren’t saved" + (File.Exists(log) ? ": " + File.ReadAllText(log) : ": " + output));
                }

                var replaced = made.Select(x => Path.Combine(car.Location, x)).Where(File.Exists).ToArray();
                if (replaced.Length > 0) FileUtils.Recycle(replaced);
                foreach (var name in made) {
                    File.Copy(Path.Combine(work, name), Path.Combine(car.Location, name), true);
                }
            } finally {
                FileUtils.TryToDelete(work);
            }
        }
    }
}
