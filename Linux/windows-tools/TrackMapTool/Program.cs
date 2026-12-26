using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AcTools.AiFile;
using AcTools.Kn5File;
using AcTools.Render.Kn5SpecificSpecial;

namespace TrackMapTool {
    /// <summary>
    /// Track maps with CM’s own renderer, without CM’s window: writes map.png and map.ini as CM’s “Update map” does.
    /// Run under Proton by the Linux app (DirectX through DXVK). Linux port only; not part of CM on Windows.
    ///
    ///   TrackMapTool.exe ai &lt;fast_lane.ai&gt; &lt;output folder&gt; [lane width, default 10]
    ///   TrackMapTool.exe kn5 &lt;track.kn5&gt; &lt;output folder&gt; [mesh name regex, default CM’s \d+(ROAD|ASPHALT)]
    ///   TrackMapTool.exe models &lt;models.ini&gt; &lt;output folder&gt; [mesh name regex] (tracks made of several kn5 files)
    ///   TrackMapTool.exe outline &lt;map.png&gt; &lt;output folder&gt; [options, see Outline()]
    ///   TrackMapTool.exe shadows &lt;car’s main kn5&gt; &lt;output folder&gt; [options, see Shadows()] (ambient shadows: CM’s
    ///     body_shadow.png and tyre_N_shadow.png, written to the output folder; the app puts them into the car)
    ///
    /// From an AI lane, the pit lane (pit_lane.ai next to it) is drawn too when it’s there.
    /// </summary>
    internal static class Program {
        private class RegexFilter : ITrackMapRendererFilter {
            private readonly Regex _regex;

            public RegexFilter(string pattern) {
                _regex = new Regex(pattern, RegexOptions.IgnoreCase);
            }

            public bool Filter(string name) => name != null && _regex.IsMatch(name);
        }

        [STAThread]
        private static int Main(string[] args) {
            if (args.Length < 3) {
                Console.Error.WriteLine("Usage: TrackMapTool.exe ai <fast_lane.ai> <output folder> [lane width]\n"
                        + "       TrackMapTool.exe kn5 <track.kn5> <output folder> [mesh name regex]\n"
                        + "       TrackMapTool.exe models <models.ini> <output folder> [mesh name regex]\n"
                        + "       TrackMapTool.exe outline <map.png> <output folder> [rotation=…;scale=…;…]\n"
                        + "       TrackMapTool.exe shadows <car.kn5> <output folder> [diffusion=…;brightness=…;iterations=…;…]");
                return 2;
            }

            var output = args[2];
            try {
                Directory.CreateDirectory(output);
                return Run(args[0], args[1], output, args.Length > 3 ? args[3] : null);
            } catch (Exception e) {
                // Proton doesn’t pass a console program’s output through reliably: errors also go next to the result.
                Console.Error.WriteLine(e.ToString());
                try {
                    File.WriteAllText(Path.Combine(output, "TrackMapTool.log"), e.ToString());
                } catch (Exception) {
                    // Nowhere to write.
                }
                return 1;
            }
        }

        // Separate, so failing to load the renderer’s libraries is caught and logged above.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static int Run(string mode, string source, string output, string extra) {
            if (mode == "outline") return Outline(source, output, extra);
            if (mode == "shadows") return Shadows(source, output, extra);

            TrackMapRenderer renderer;
            if (mode == "ai") {
                AiSpline pits = null;
                var pitsFile = Path.Combine(Path.GetDirectoryName(source) ?? "", "pit_lane.ai");
                if (File.Exists(pitsFile)) {
                    try {
                        pits = AiSpline.FromFile(pitsFile);
                    } catch (Exception e) {
                        Console.Error.WriteLine("Pit lane skipped: " + e.Message);
                    }
                }
                renderer = new TrackMapRenderer(AiSpline.FromFile(source), pits, null);
                if (extra != null && float.TryParse(extra, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var width)) {
                    renderer.AiLaneWidth = width;
                }
            } else if (mode == "kn5" || mode == "models") {
                renderer = mode == "kn5" ? new TrackMapRenderer(Kn5.FromFile(source))
                        : new TrackMapRenderer(TrackComplexModelDescription.CreateLoaded(source));
                renderer.SetFilter(new RegexFilter(extra ?? @"\d+(ROAD|ASPHALT)"));
            } else {
                Console.Error.WriteLine("Unknown source: " + mode);
                return 2;
            }

            using (renderer) {
                var png = Path.Combine(output, "map.png");
                var ini = Path.Combine(output, "map.ini");
                renderer.Shot(png);
                renderer.SaveInformation(ini);
                Console.WriteLine("Saved " + png);
                Console.WriteLine("Saved " + ini);
            }
            return 0;
        }

        /// <summary>
        /// outline.png from map.png as CM’s “Update outline” saves it without its window: CM’s default settings, which
        /// options in the last argument change (“rotation=1.57 (radians, as the renderer takes it);scale=0.82;offsetx=0;offsety=0;width=0.5;ai=1;
        /// extra=Z:\…\map.png|Z:\…\map.png” for other layouts drawn dimmed behind).
        /// </summary>
        private static int Outline(string map, string output, string options) {
            var values = (options ?? "").Split(';').Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2)
                    .ToDictionary(x => x[0].Trim().ToLowerInvariant(), x => x[1].Trim());
            float Get(string key, float fallback) => values.TryGetValue(key, out var v) && float.TryParse(v,
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
            var extra = values.TryGetValue("extra", out var e) ? e.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];
            var maps = new[] { map }.Concat(extra).ToArray();
            using (var renderer = new TrackOutlineRenderer(maps, map, null) { LoadPreview = false }) {
                renderer.Initialize();
                renderer.Width = AcTools.CommonAcConsts.TrackOutlineWidth;
                renderer.Height = AcTools.CommonAcConsts.TrackOutlineHeight;
                // CM’s defaults (TrackOutlineRendererTools: per-track and global settings).
                renderer.SetActiveMaps(extra);
                renderer.Rotation = Get("rotation", 0f);
                renderer.Scale = Get("scale", 0.82f);
                renderer.OffsetX = Get("offsetx", 0f);
                renderer.OffsetY = Get("offsety", 0f);
                renderer.ExtraWidth = Get("width", 0.5f);
                renderer.UseAiLanes = Get("ai", 0f) != 0f && renderer.IsAiLanesModeAvailable;
                renderer.ShadowDistance = 1f;
                renderer.ShadowOpacity = 0.75f;
                renderer.DimmedOpacity = 0.5f;
                renderer.DimmedWidthMultipler = 1f;
                var png = Path.Combine(output, "outline.png");
                renderer.Shot(png);
                Console.WriteLine("Saved " + png);
            }
            return 0;
        }
        /// <summary>
        /// CM’s ambient shadows (Custom Showroom’s tool and the cars list’s “Update ambient shadows”): options as CM’s
        /// AmbientShadowParams, diffusion and brightness in percent.
        /// </summary>
        private static int Shadows(string kn5, string output, string options) {
            var values = (options ?? "").Split(';').Select(x => x.Split(new[] { '=' }, 2)).Where(x => x.Length == 2)
                    .ToDictionary(x => x[0].Trim().ToLowerInvariant(), x => x[1].Trim());
            float Get(string key, float fallback) => values.TryGetValue(key, out var v) && float.TryParse(v,
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
            bool GetBool(string key, bool fallback) => values.TryGetValue(key, out var v) ? v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) : fallback;
            using (var renderer = new AmbientShadowRenderer(kn5, Path.GetDirectoryName(kn5)) {
                DiffusionLevel = Get("diffusion", 60f) / 100f,
                SkyBrightnessLevel = Get("brightness", 200f) / 100f,
                Iterations = (int)Get("iterations", 3000f),
                HideWheels = GetBool("hidewheels", false),
                Fade = GetBool("fade", true),
                CorrectLighting = GetBool("correctlighting", true),
                PoissonSampling = GetBool("poisson", true),
                ExtraBlur = GetBool("extrablur", false),
                UpDelta = Get("updelta", 0.05f),
                BodyMultiplier = Get("body", 0.75f),
                WheelMultiplier = Get("wheel", 0.35f),
            }) {
                renderer.Initialize();
                renderer.Shot(output, null, System.Threading.CancellationToken.None);
                Console.WriteLine("Saved shadows to " + output);
            }
            return 0;
        }
    }
}