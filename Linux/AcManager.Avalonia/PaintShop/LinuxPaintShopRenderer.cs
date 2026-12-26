using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using AcTools;
using AcTools.Kn5File;
using AcTools.Render.Base;
using AcTools.Render.Base.Sprites;
using AcTools.Render.Kn5SpecificForward;
using AcTools.Render.Utils;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using ImageMagick;
using ImageMagick.Drawing;
using JetBrains.Annotations;
using Size = System.Drawing.Size;

namespace AcManager.Avalonia.PaintShop {
    /// <summary>
    /// CM’s paint shop renderer (AcTools.Render’s ToolsKn5ObjectRenderer.Paintshop.cs and the SpecialPaintShop.fx shader),
    /// redone on the CPU: the same steps, sizes, channel mapping, masks and DDS formats, with the shader’s maths per
    /// pixel. Without DirectX there’s no 3D car, so overridden textures are kept here for the editor to show flat.
    /// </summary>
    public sealed class LinuxPaintShopRenderer : BaseRenderer, IPaintShopRenderer {
        public static int OptionPaintShopRandomSize = 512;
        public static int OptionMaxTintSize = 1024;
        public static int OptionMaxMapSize = 1024;
        public static int OptionMaxPatternSize = 4096;

        /// <summary>Previews are rendered at most this big (saving always renders at full size, as CM does).</summary>
        public static int OptionPreviewLimit = 1024;

        [NotNull]
        private readonly IKn5 _kn5;

        [NotNull]
        private readonly IReadOnlyList<IKn5> _extraKn5;

        private readonly object _sync = new object();
        private readonly Dictionary<string, PsImage> _overrides = new Dictionary<string, PsImage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PsImage> _cache = new Dictionary<string, PsImage>();
        private readonly Dictionary<string, PsImage> _saved = new Dictionary<string, PsImage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PsImage> _frozen = new Dictionary<string, PsImage>(StringComparer.OrdinalIgnoreCase);
        private bool _skinActive = true, _saving;

        /// <param name="kn5">The car’s main model.</param>
        /// <param name="extraKn5">Models whose textures the car also shows (the driver), looked up after the car’s.</param>
        /// <param name="skinDirectory">The skin whose textures override the model’s while the current skin is active.</param>
        public LinuxPaintShopRenderer([NotNull] IKn5 kn5, [CanBeNull] IEnumerable<IKn5> extraKn5, [CanBeNull] string skinDirectory) {
            _kn5 = kn5;
            _extraKn5 = extraKn5?.ToList() ?? new List<IKn5>();
            SkinDirectory = skinDirectory;
        }

        [CanBeNull]
        public string SkinDirectory { get; set; }

        public event EventHandler<string> TextureChanged;

        public IReadOnlyList<string> GetOverriddenTextures() {
            lock (_sync) {
                return _overrides.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        [CanBeNull]
        public PsImage GetOverride(string textureName) {
            lock (_sync) {
                return _overrides.TryGetValue(textureName, out var v) ? v : null;
            }
        }

        public bool HasTexture(string textureName) {
            return _kn5.TexturesData.ContainsKey(textureName) || _extraKn5.Any(x => x.TexturesData.ContainsKey(textureName));
        }

        #region Textures
        [CanBeNull]
        private PsImage Decode(string key, Func<byte[]> bytes) {
            lock (_sync) {
                if (key != null && _cache.TryGetValue(key, out var cached)) return cached;
            }
            PsImage result;
            try {
                var data = bytes();
                result = data == null ? null : PsImage.FromBytes(data);
            } catch (Exception e) {
                AcToolsLogging.Write("Can’t decode texture: " + key + ": " + e.Message);
                result = null;
            }
            if (key != null) {
                lock (_sync) {
                    _cache[key] = result;
                }
            }
            return result;
        }

        /// <summary>The texture the car shows now (CM’s RenderableTexture.Resource): paint shop override, then the skin’s file
        /// (unless the current skin is off, as when saving as a new skin), then the model’s.</summary>
        [CanBeNull]
        private PsImage GetCurrent([NotNull] string textureName) {
            lock (_sync) {
                if (_saving) {
                    // While saving: what was saved so far at full size, then the skin’s textures as they were before.
                    if (_saved.TryGetValue(textureName, out var saved)) return saved;
                    if (_skinActive && _frozen.TryGetValue(textureName, out var frozen)) return frozen;
                } else if (_overrides.TryGetValue(textureName, out var o)) {
                    return o;
                }
            }
            if (_skinActive && SkinDirectory != null && !_saving) {
                var file = new FileInfo(Path.Combine(SkinDirectory, textureName));
                if (file.Exists) {
                    var r = Decode($"skin:{file.FullName}:{file.LastWriteTimeUtc.Ticks}", () => File.ReadAllBytes(file.FullName));
                    if (r != null) return r;
                }
            }
            foreach (var kn5 in new[] { _kn5 }.Concat(_extraKn5)) {
                if (kn5.TexturesData.TryGetValue(textureName, out var data)) {
                    return Decode("kn5:" + textureName, () => data);
                }
            }
            return null;
        }

        private static Vector4 ToVector(System.Drawing.Color c) => new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);

        [CanBeNull]
        private PsImage GetImage([NotNull] PaintShopSource source, int maxSize) {
            if (source.TextureRef != null) {
                var current = GetCurrent(source.TextureRef.TextureName);
                if (current == null) AcToolsLogging.Write("Failed to find: " + source.TextureRef);
                return current;
            }

            if (!source.UseInput) {
                if (source.Color != null) return PsImage.Filled(4, 4, ToVector(source.Color.Value));
                if (source.ColorRef != null) return PsImage.Filled(4, 4, ToVector(source.ColorRef.GetValue() ?? System.Drawing.Color.Black));
            }

            string key = null;
            if (!source.DoNotCache && !source.UseInput) {
                if (source.Data != null) key = "data:" + source.Data.GetHashCode();
                else if (source.Name != null) key = "kn5:" + source.Name;
            }

            var image = Decode(key, () => {
                if (source.UseInput) return null;
                if (source.Data != null) return source.Data;
                if (source.Name != null && _kn5.TexturesData.TryGetValue(source.Name, out var data)) return data;
                AcToolsLogging.Write("Can’t get bytes: " + source);
                return null;
            });
            if (image == null) return null;

            // As CM does, anything bigger than the limit becomes a square of the limit’s size.
            if (image.Width > maxSize || image.Height > maxSize) {
                var resizedKey = key == null ? null : key + ":" + maxSize;
                return Decode(resizedKey, null) ?? CacheResized(resizedKey, image.Resized(maxSize, maxSize));
            }
            return image;
        }

        private PsImage CacheResized(string key, PsImage image) {
            if (key != null) {
                lock (_sync) {
                    _cache[key] = image;
                }
            }
            return image;
        }

        private static PsChannels GetChannels(PaintShopSource s) => new PsChannels {
            Map = new Vector4(Index(s.RedFrom), Index(s.GreenFrom), Index(s.BlueFrom), Index(s.AlphaFrom)),
            Add = new Vector4(s.RedAdjustment.Add, s.GreenAdjustment.Add, s.BlueAdjustment.Add, s.AlphaAdjustment.Add),
            Multiply = new Vector4(s.RedAdjustment.Multiply, s.GreenAdjustment.Multiply, s.BlueAdjustment.Multiply, s.AlphaAdjustment.Multiply)
        };

        private static PsChannels GetChannels(PaintShopDestination s) => new PsChannels {
            Map = new Vector4(Index(s.RedFrom), Index(s.GreenFrom), Index(s.BlueFrom), Index(s.AlphaFrom)),
            Add = new Vector4(s.RedAdjustment.Add, s.GreenAdjustment.Add, s.BlueAdjustment.Add, s.AlphaAdjustment.Add),
            Multiply = new Vector4(s.RedAdjustment.Multiply, s.GreenAdjustment.Multiply, s.BlueAdjustment.Multiply, s.AlphaAdjustment.Multiply)
        };

        private static float Index(PaintShopSourceChannel channel) {
            switch (channel) {
                case PaintShopSourceChannel.Red:
                    return 0f;
                case PaintShopSourceChannel.Green:
                    return 1f;
                case PaintShopSourceChannel.Blue:
                    return 2f;
                case PaintShopSourceChannel.Alpha:
                    return 3f;
                case PaintShopSourceChannel.One:
                    return -1f;
                default:
                    if (channel != PaintShopSourceChannel.Zero) AcToolsLogging.Write("Invalid value for channel: " + channel);
                    return -2f;
            }
        }

        private static float Luminance(Vector4 c) => Math.Clamp(c.X * 0.299f + c.Y * 0.587f + c.Z * 0.114f, 0f, 1f);

        private static PsImage Desaturate(PsImage s) => PsImage.Render(s.Width, s.Height, (u, v) => {
            var i = s.Sample(u, v);
            var l = Luminance(i);
            return new Vector4(l, l, l, i.W);
        }, true);

        private static PsImage DesaturateMax(PsImage s) => PsImage.Render(s.Width, s.Height, (u, v) => {
            var i = s.Sample(u, v);
            var m = Math.Max(i.X, Math.Max(i.Y, i.Z));
            return new Vector4(m, m, m, i.W);
        }, true);

        private static PsImage NormalizeMax(PsImage s) {
            var max = 0f;
            for (var i = 0; i < s.Data.Length; i += 4) {
                max = Math.Max(max, Math.Max(s.Data[i], Math.Max(s.Data[i + 1], s.Data[i + 2])));
            }
            return PsImage.Render(s.Width, s.Height, (u, v) => {
                var i = s.Sample(u, v);
                return new Vector4(i.X / (max + 0.0001f), i.Y / (max + 0.0001f), i.Z / (max + 0.0001f), i.W);
            }, true);
        }

        private static Size MaxArea(Size? a, Size? b) {
            if (!a.HasValue) return b ?? default;
            return b.HasValue && b.Value.Width * b.Value.Height > a.Value.Width * a.Value.Height ? b.Value : a.Value;
        }

        /// <summary>CM’s GetOriginal(): a source ready to sample, or null if the texture isn’t there.</summary>
        [CanBeNull]
        private PsSource GetOriginal([NotNull] PaintShopSource source, int maxSize) {
            try {
                PsImage image;
                if (source.DefinedByChannels) {
                    var red = source.RedChannelSource == null ? null : GetOriginal(source.RedChannelSource, maxSize);
                    var green = source.GreenChannelSource == null ? null : GetOriginal(source.GreenChannelSource, maxSize);
                    var blue = source.BlueChannelSource == null ? null : GetOriginal(source.BlueChannelSource, maxSize);
                    var alpha = source.AlphaChannelSource == null ? null : GetOriginal(source.AlphaChannelSource, maxSize);
                    Size? Of(PsSource s) => s == null ? (Size?)null : new Size(s.Width, s.Height);
                    var size = MaxArea(Of(red), MaxArea(Of(green), MaxArea(Of(blue), Of(alpha))));
                    if (size.Width == 0) size = new Size(16, 16);
                    if (size.Width > maxSize || size.Height > maxSize) size = new Size(maxSize, maxSize);
                    image = PsImage.Render(size.Width, size.Height, (u, v) => new Vector4(
                            red.Get(u, v).X, green.Get(u, v).Y, blue.Get(u, v).Z, alpha.Get(u, v).W), true);
                } else {
                    image = GetImage(source, maxSize);
                }

                if (image == null) return null;
                if (source.DesaturateMax) image = DesaturateMax(image);
                if (source.Desaturate) image = Desaturate(image);
                if (source.NormalizeMax) image = NormalizeMax(image);
                return new PsSource(image, GetChannels(source));
            } catch (Exception e) {
                AcToolsLogging.NonFatalErrorNotify("Can’t load texture", null, e);
                return null;
            }
        }
        #endregion

        #region Drawing
        /// <summary>CM’s TransparentBlendState: colour blended by source alpha, alpha is the maximum of both.</summary>
        private static Vector4 BlendOver(Vector4 dst, Vector4 src) {
            var a = src.W;
            return new Vector4(src.X * a + dst.X * (1 - a), src.Y * a + dst.Y * (1 - a), src.Z * a + dst.Z * (1 - a), Math.Max(a, dst.W));
        }

        private static Vector4 ProperBlending(Vector4 background, Vector4 foreground) {
            var a = foreground.W + background.W * (1 - foreground.W);
            var rgb = (new Vector3(foreground.X, foreground.Y, foreground.Z) * foreground.W
                    + new Vector3(background.X, background.Y, background.Z) * background.W * (1 - foreground.W)) / (a + 0.00001f);
            return Vector4.Clamp(new Vector4(rgb, a), Vector4.Zero, Vector4.One);
        }

        private static Vector4 SimpleBlending(Vector4 background, Vector4 foreground) {
            var a = foreground.W;
            return new Vector4(foreground.X * a + background.X * (1 - a), foreground.Y * a + background.Y * (1 - a),
                    foreground.Z * a + background.Z * (1 - a), a + background.W * (1 - a));
        }

        private static readonly Vector4 PieceBorder = new Vector4(1f, 1f, 1f, 0f);

        /// <summary>A flag or a decal (the shader’s Piece technique): centred at its position, its width given, its height
        /// from the texture’s aspect, rotated by its angle, tinted by the colour.</summary>
        private static void DrawPiece(PsImage target, PaintShopPatternFlag p, PsSource source, double multiplier, Vector4 color) {
            if (source == null) {
                AcToolsLogging.Write("Source not found: " + p);
                return;
            }

            var posX = (float)(p.Left * multiplier);
            var posY = (float)(p.Top * multiplier);
            var width = (float)(p.Size * multiplier);
            if (width <= 0f) return;
            var aspect = (float)p.AspectMultiplier * source.Height / source.Width;
            var angle = (float)(p.Angle * Math.PI / 180d);
            var c = MathF.Cos(angle);
            var s = MathF.Sin(angle);

            // Only the pixels the piece can reach.
            var radius = width * MathF.Max(1f, aspect) * 0.75f + 2f;
            var x0 = Math.Max(0, (int)(posX - radius));
            var x1 = Math.Min(target.Width - 1, (int)(posX + radius));
            var y0 = Math.Max(0, (int)(posY - radius));
            var y1 = Math.Min(target.Height - 1, (int)(posY + radius));
            if (x0 > x1 || y0 > y1) return;

            Parallel.For(y0, y1 + 1, y => {
                for (var x = x0; x <= x1; x++) {
                    var dx = (x + 0.5f - posX) / width;
                    var dy = (y + 0.5f - posY) / width;
                    var u = dx * c - dy * s + 0.5f;
                    var v = (dx * s + dy * c) / aspect + 0.5f;
                    var value = source.Channels.Apply(source.Image.SampleBorder(u, v, PieceBorder)) * color;
                    if (value.W <= 0f) continue;
                    target[x, y] = BlendOver(target[x, y], value);
                }
            });
        }

        private static readonly Dictionary<string, string> FontFiles = new Dictionary<string, string>();

        private static string FcWeight(int weight) => weight <= 150 ? "thin" : weight <= 250 ? "extralight" : weight <= 350 ? "light"
                : weight <= 450 ? "regular" : weight <= 550 ? "medium" : weight <= 650 ? "semibold" : weight <= 750 ? "bold"
                        : weight <= 850 ? "extrabold" : "black";

        private static string FcWidth(int stretch) {
            switch (stretch) {
                case 1:
                    return "ultracondensed";
                case 2:
                    return "extracondensed";
                case 3:
                    return "condensed";
                case 4:
                    return "semicondensed";
                case 6:
                    return "semiexpanded";
                case 7:
                    return "expanded";
                case 8:
                    return "extraexpanded";
                case 9:
                    return "ultraexpanded";
                default:
                    return "normal";
            }
        }

        /// <summary>The font file for a number or label: its own file if the rules came with one, otherwise what fontconfig
        /// picks for the family, weight, style and stretch (DirectWrite does the same with installed fonts on Windows).</summary>
        [CanBeNull]
        private static string GetFontFile(PaintShopPatternNumber p) {
            var own = p.Font.Filename;
            if (own != null && File.Exists(own)) return own;
            var pattern = $"{p.Font.FamilyName}:weight={FcWeight((int)p.Weight)}:slant={(p.Style == SlimDX.DirectWrite.FontStyle.Italic ? "italic" : p.Style == SlimDX.DirectWrite.FontStyle.Oblique ? "oblique" : "roman")}:width={FcWidth((int)p.Stretch)}";
            lock (FontFiles) {
                if (FontFiles.TryGetValue(pattern, out var known)) return known;
                string result = null;
                try {
                    using (var process = Process.Start(new ProcessStartInfo("fc-match", $"-f \"%{{file}}\" \"{pattern}\"") {
                        RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
                    })) {
                        result = process?.StandardOutput.ReadToEnd().Trim();
                        process?.WaitForExit(5000);
                    }
                } catch (Exception e) {
                    AcToolsLogging.Write(e);
                }
                if (string.IsNullOrEmpty(result) || !File.Exists(result)) result = null;
                FontFiles[pattern] = result;
                return result;
            }
        }

        /// <summary>A number or label (CM’s TextBlockRenderer.DrawString): aligned to its position as asked, rotated around
        /// it (positive angles turn counter-clockwise, as in CM), in the font’s size.</summary>
        private static void DrawText(PsImage target, Vector4 colorVector, PaintShopPatternNumber p, string text, double multiplier) {
            if (string.IsNullOrWhiteSpace(text)) return;
            var size = p.Size * multiplier;
            if (size <= 0.5) return;

            using (var layer = new MagickImage(MagickColors.Transparent, (uint)target.Width, (uint)target.Height)) {
                var font = GetFontFile(p);
                if (font != null) layer.Settings.Font = font;
                layer.Settings.FontPointsize = size;
                layer.Settings.TextKerning = p.KerningAdjustment * multiplier;
                layer.Settings.TextAntiAlias = true;
                layer.Settings.FontWeight = (ImageMagick.FontWeight)Math.Clamp((int)p.Weight, 100, 950);
                var metrics = layer.FontTypeMetrics(text);
                if (metrics == null) return;

                var w = metrics.TextWidth;
                var h = metrics.Ascent - metrics.Descent;
                var align = p.GetTextAlignment();
                var ax = align.HasFlag(AcTools.Render.Base.Sprites.TextAlignment.Left) ? 0d : align.HasFlag(AcTools.Render.Base.Sprites.TextAlignment.HorizontalCenter) ? w / 2 : w;
                var ay = align.HasFlag(AcTools.Render.Base.Sprites.TextAlignment.Top) ? 0d : align.HasFlag(AcTools.Render.Base.Sprites.TextAlignment.VerticalCenter) ? h / 2 : h;

                var drawables = new Drawables()
                        .FillColor(MagickColors.White)
                        .Translation(p.Left * multiplier, p.Top * multiplier)
                        .Rotation(-p.Angle)
                        .Text(-ax, -ay + metrics.Ascent, text);
                if (font != null) drawables = drawables.Font(font);
                drawables.FontPointSize(size).TextKerning(p.KerningAdjustment * multiplier).Draw(layer);

                var glyphs = PsImage.FromMagick(layer);
                Parallel.For(0, target.Height, y => {
                    for (var x = 0; x < target.Width; x++) {
                        var coverage = glyphs[x, y].W;
                        if (coverage <= 0f) continue;
                        target[x, y] = BlendOver(target[x, y], new Vector4(colorVector.X, colorVector.Y, colorVector.Z, colorVector.W * coverage));
                    }
                });
            }
        }

        private static readonly Dictionary<string, PsImage> Flags = new Dictionary<string, PsImage>();

        [CanBeNull]
        private static PsSource GetFlag(string filename) {
            lock (Flags) {
                if (!Flags.TryGetValue(filename, out var image)) {
                    try {
                        image = PsImage.FromFile(filename);
                    } catch (Exception e) {
                        AcToolsLogging.Write(e);
                        image = null;
                    }
                    Flags[filename] = image;
                }
                return image == null ? null : new PsSource(image, PsChannels.Default);
            }
        }

        private static float Noise(int x, int y, int channel) {
            // Stands in for CM’s random texture (gNoiseMap, 512×512, sampled once per pixel).
            unchecked {
                var h = (uint)((x & 511) * 73856093) ^ (uint)((y & 511) * 19349663) ^ (uint)(channel * 83492791);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xffff) / 65535f;
            }
        }
        #endregion

        #region Actions
        private delegate PsImage Draw(int width, int height, bool hdr);

        private sealed class Action {
            public PaintShopDestination Destination;
            public Draw Draw;
            public Size Size;
            public int? MaxPreviewSize;
        }

        /// <summary>CM’s PaintShopActionPreparation.GetAction(): the sources and the drawing for one override.</summary>
        private Action Prepare([NotNull] PaintShopOverrideBase value) {
            var format = value.Destination.PreferredFormat;
            Size? size = value.Destination.ForceSize;
            var maxPreviewSize = 1024;

            PsSource Get(PaintShopSource source) {
                if (source == null) return null;
                var result = source.UseInput
                        ? GetOriginal(new PaintShopSource(value.Destination.TextureName) { DoNotCache = true }.SetFrom(source), maxPreviewSize)
                        : GetOriginal(source, maxPreviewSize);
                if (result != null && !size.HasValue) {
                    size = new Size(result.Width, result.Height);
                }
                return result;
            }

            Draw draw;
            switch (value) {
                case PaintShopOverrideWithTexture p: {
                    var original = Get(p.Source);
                    draw = (w, h, hdr) => PsImage.Render(w, h, (u, v) => original.Get(u, v), !hdr);
                    break;
                }
                case PaintShopOverrideWithColor p: {
                    maxPreviewSize = p.Size;
                    var color = ToVector(p.Color);
                    var flakes = (float)p.Flakes;
                    draw = (w, h, hdr) => {
                        if (flakes <= 0f) return PsImage.Filled(w, h, color);
                        var r = new PsImage(w, h);
                        for (var y = 0; y < h; y++) {
                            for (var x = 0; x < w; x++) {
                                var n = new Vector4(Noise(x, y, 0), Noise(x, y, 1), Noise(x, y, 2), Noise(x, y, 3));
                                var random = 1f - Math.Clamp(Luminance(n) * 3f, 0f, 1f);
                                random = random < 0.57f ? MathF.Pow(random / 0.57f, 1.2f) : 1f;
                                var alpha = Math.Clamp(color.W - flakes + Math.Clamp(random + (n.W - 0.5f) * 0.02f, 0f, 1f) * flakes, 0f, 1f);
                                r[x, y] = new Vector4(color.X, color.Y, color.Z, alpha);
                            }
                        }
                        return r;
                    };
                    break;
                }
                case PaintShopOverridePattern p: {
                    maxPreviewSize = OptionMaxPatternSize;
                    var ao = Get(p.Ao);
                    var pattern = Get(p.Pattern);
                    var overlay = Get(p.Overlay);
                    var underlay = Get(p.Underlay);
                    Size? Of(PsSource s) => s == null ? (Size?)null : new Size(s.Width, s.Height);
                    var full = p.Destination.ForceSize ?? MaxArea(Of(ao), MaxArea(Of(pattern), MaxArea(Of(overlay), Of(underlay))));
                    if (full.Width == 0) full = new Size(maxPreviewSize, maxPreviewSize);
                    var multiplier = 1d;
                    if (full.Width > OptionMaxPatternSize || full.Height > OptionMaxPatternSize) {
                        multiplier = (double)OptionMaxPatternSize / Math.Max(full.Width, full.Height);
                        full = new Size((int)(multiplier * full.Width), (int)(multiplier * full.Height));
                    }
                    size = full;

                    var hasDetails = p.Flags?.Count > 0 && p.SkinFlagFilename != null || p.Numbers?.Count > 0 && p.SkinNumber.HasValue
                            || p.Labels?.Count > 0 || p.Decals?.Count > 0;
                    var decalSources = p.Decals?.Select(x => x == null ? null : Get(x.Source)).ToList();
                    size = full;

                    draw = (w, h, hdr) => {
                        // Flags, decals, numbers and labels go into a layer first (CM’s preparation step), at this size.
                        PsImage details = null;
                        if (hasDetails) {
                            details = new PsImage(w, h);
                            var k = multiplier * w / full.Width;
                            var colors = p.Colors;
                            if (p.Flags != null && p.SkinFlagFilename != null) {
                                var flag = GetFlag(p.SkinFlagFilename);
                                foreach (var f in p.Flags.NonNull()) DrawPiece(details, f, flag, k, Vector4.One);
                            }
                            if (p.Decals != null) {
                                for (var i = 0; i < p.Decals.Count; i++) {
                                    var d = p.Decals[i];
                                    if (d != null) DrawPiece(details, d, decalSources?[i], k, ToVector(d.ColorRef.GetValue(colors)));
                                }
                            }
                            if (p.Numbers != null && p.SkinNumber.HasValue) {
                                foreach (var n in p.Numbers.NonNull()) {
                                    DrawText(details, ToVector(n.ColorRef.GetValue(colors)), n, p.SkinNumber.Value.ToInvariantString(), k);
                                }
                            }
                            if (p.Labels != null && p.SkinLabels != null) {
                                foreach (var l in p.Labels.NonNull()) {
                                    if (p.SkinLabels.TryGetValue(l.Role, out var text) && !string.IsNullOrWhiteSpace(text)) {
                                        DrawText(details, ToVector(l.ColorRef.GetValue(colors)), l, text, k);
                                    }
                                }
                            }
                        }

                        var background = ToVector(p.BackgroundColorHint);
                        var palette = p.Colors?.Length > 0 ? p.Colors.Take(10).Select(ToVector).ToArray() : null;
                        Vector4 PaletteColor(int i) => palette != null && i < palette.Length ? palette[i] : Vector4.Zero;
                        return PsImage.Render(w, h, (u, v) => {
                            var patternColor = pattern.Get(u, v);
                            if (palette != null) {
                                var rgb = PaletteColor(0) * Math.Clamp(patternColor.X, 0f, 1f) + PaletteColor(1) * Math.Clamp(patternColor.Y, 0f, 1f)
                                        + PaletteColor(2) * Math.Clamp(patternColor.Z, 0f, 1f);
                                patternColor = new Vector4(rgb.X, rgb.Y, rgb.Z, patternColor.W);
                            }

                            // The shader’s PatternCombine().
                            var aoV = ao.Get(u, v);
                            var aoRgb = new Vector4(aoV.X, aoV.Y, aoV.Z, 1f);
                            var overlayV = overlay.Get(u, v);
                            var underlayV = underlay.Get(u, v);
                            var detailsV = details?.Sample(u, v) ?? Vector4.Zero;
                            if (!p.OverlayWithoutAo) overlayV *= aoRgb;
                            if (!p.UnderlayWithoutAo) underlayV *= aoRgb;
                            detailsV *= aoRgb;
                            var result = new Vector4(patternColor.X * aoV.X, patternColor.Y * aoV.Y, patternColor.Z * aoV.Z, patternColor.W);
                            result = ProperBlending(result, overlayV);
                            result = ProperBlending(result, detailsV);
                            result = ProperBlending(underlayV, result);
                            var a = Math.Clamp(underlayV.W + patternColor.W + overlayV.W + detailsV.W, 0f, 1f);
                            return new Vector4(
                                    result.X * a + background.X * aoV.X * (1f - a),
                                    result.Y * a + background.Y * aoV.Y * (1f - a),
                                    result.Z * a + background.Z * aoV.Z * (1f - a),
                                    Math.Clamp(underlayV.W + overlayV.W + detailsV.W, 0f, 1f));
                        }, !hdr);
                    };
                    break;
                }
                case PaintShopOverrideMaps p: {
                    maxPreviewSize = OptionMaxMapSize;
                    var original = Get(p.Source);
                    var mask = Get(p.Mask);
                    if (format.IsAuto()) {
                        format = Math.Max(size?.Width ?? 0, size?.Height ?? 0) >= 1024 ||
                                p.Reflection.CloseToFullRange() && p.Gloss.CloseToFullRange() && p.Specular.CloseToFullRange()
                                ? PreferredDdsFormat.DXT1 : PreferredDdsFormat.NoCompression;
                    }
                    var add = new Vector3(p.Specular.Add, p.Gloss.Add, p.Reflection.Add);
                    var mul = new Vector3(p.Specular.Multiply, p.Gloss.Multiply, p.Reflection.Multiply);
                    draw = (w, h, hdr) => PsImage.Render(w, h, (u, v) => {
                        var b = original.Get(u, v);
                        var m = Vector3.Clamp(add + new Vector3(b.X, b.Y, b.Z) * mul, Vector3.Zero, Vector3.One);
                        var modified = new Vector4(m, 1f);
                        return mask != null ? Vector4.Lerp(b, modified, mask.Get(u, v).X) : modified;
                    }, !hdr);
                    break;
                }
                case PaintShopOverrideTint p: {
                    maxPreviewSize = OptionMaxTintSize;
                    var original = Get(p.Source);
                    var mask = Get(p.Mask);
                    var overlay = Get(p.Overlay);
                    var colors = p.Colors;
                    var main = colors != null ? new Vector4(colors[0].R / 255f, colors[0].G / 255f, colors[0].B / 255f, 0f) : Vector4.Zero;
                    var extra = new Vector4[10];
                    for (var i = 0; i < 10; i++) {
                        extra[i] = colors != null && i < Math.Min(colors.Length - 1, 10) ? ToVector(colors[i + 1]) : Vector4.One;
                    }
                    var alphaAdd = p.Alpha.Add;
                    var alphaMul = p.Alpha.Multiply;
                    draw = (w, h, hdr) => PsImage.Render(w, h, (u, v) => {
                        var b = original.Get(u, v);
                        var alpha = Math.Clamp(alphaAdd + b.W * alphaMul, 0f, 1f);
                        Vector4 result;
                        if (mask != null) {
                            var m = mask.Get(u, v);
                            result = b * (new Vector4(1f - m.X) + main * m.X)
                                    * (new Vector4(1f - m.Y) + extra[0] * m.Y)
                                    * (new Vector4(1f - m.Z) + extra[1] * m.Z)
                                    * (new Vector4(1f - m.W) + extra[2] * m.W);
                        } else {
                            result = b * main;
                        }
                        return SimpleBlending(new Vector4(result.X, result.Y, result.Z, alpha), overlay.Get(u, v));
                    }, !hdr);
                    break;
                }
                default:
                    throw new NotSupportedException($"Not supported: {value.GetType().Name}");
            }

            return new Action {
                Destination = new PaintShopDestination(value.Destination.TextureName, format, value.Destination.OutputMask,
                        value.Destination.ForceSize).InheritExtendedPropertiesFrom(value.Destination),
                Draw = draw,
                Size = size ?? new Size(maxPreviewSize, maxPreviewSize),
                MaxPreviewSize = maxPreviewSize
            };
        }

        /// <summary>CM’s MaskTexture(): the output mask and the destination’s channel changes, over what the car shows now.</summary>
        private PsImage Mask([NotNull] PaintShopDestination destination, [NotNull] PsImage source, bool hdr) {
            var underlay = GetCurrent(destination.TextureName);
            var size = new Size(Math.Max(underlay?.Width ?? 1, source.Width), Math.Max(underlay?.Height ?? 1, source.Height));
            var maskSource = destination.OutputMask;
            var mask = maskSource == null ? null : maskSource.UseInput
                    ? GetOriginal(new PaintShopSource(destination.TextureName) { DoNotCache = true }.SetFrom(maskSource), Math.Max(size.Width, size.Height))
                    : GetOriginal(maskSource, Math.Max(size.Width, size.Height));
            var channels = GetChannels(destination);
            return PsImage.Render(size.Width, size.Height, (u, v) => {
                var overlay = channels.Apply(source.Sample(u, v));
                if (mask == null) return overlay;
                if (mask.Get(u, v).X >= 0.5f) return overlay;
                return underlay?.Sample(u, v) ?? Vector4.Zero;
            }, !hdr);
        }

        private PsImage Render(Action a, Size s, bool hdr) {
            var image = a.Draw(Math.Max(1, s.Width), Math.Max(1, s.Height), hdr);
            var d = a.Destination;
            if (d.OutputMask != null || d.AnyChannelAdjusted || d.AnyChannelMapped) {
                image = Mask(d, image, hdr);
            }
            return image;
        }
        #endregion

        #region Saving
        /// <summary>
        /// Call before saving: reads the skin’s current files for these textures, so that they can be replaced (or put in
        /// the bin) while masked rules still draw over them, and makes masked rules draw over full-size results instead of
        /// the previews.
        /// </summary>
        public void BeginSave([NotNull] IEnumerable<string> textureNames) {
            lock (_sync) {
                _saved.Clear();
                _frozen.Clear();
            }
            if (_skinActive && SkinDirectory != null) {
                foreach (var name in textureNames.Distinct(StringComparer.OrdinalIgnoreCase)) {
                    var file = Path.Combine(SkinDirectory, name);
                    if (!File.Exists(file)) continue;
                    var image = Decode(null, () => File.ReadAllBytes(file));
                    if (image != null) {
                        lock (_sync) {
                            _frozen[name] = image;
                        }
                    }
                }
            }
            lock (_sync) {
                _saving = true;
            }
        }

        public void EndSave() {
            lock (_sync) {
                _saving = false;
                _saved.Clear();
                _frozen.Clear();
                foreach (var key in _cache.Keys.Where(x => x.StartsWith("skin:")).ToList()) {
                    _cache.Remove(key);
                }
            }
        }
        #endregion

        #region IPaintShopRenderer
        public bool Override(PaintShopOverrideBase value) {
            var a = Prepare(value);
            var s = a.Size;
            foreach (var m in new[] { a.MaxPreviewSize ?? int.MaxValue, OptionPreviewLimit }) {
                if (s.Width > m) s = new Size(m, Math.Max(1, s.Height * m / s.Width));
                if (s.Height > m) s = new Size(Math.Max(1, s.Width * m / s.Height), m);
            }
            var image = Render(a, s, a.Destination.PreferredFormat.IsHdr());
            lock (_sync) {
                _overrides[a.Destination.TextureName] = image;
            }
            TextureChanged?.Invoke(this, a.Destination.TextureName);
            return HasTexture(a.Destination.TextureName);
        }

        public bool Reset(string textureName) {
            bool removed;
            lock (_sync) {
                removed = _overrides.Remove(textureName);
            }
            if (removed) TextureChanged?.Invoke(this, textureName);
            return true;
        }

        public Task SaveAsync(string location, PaintShopOverrideBase value) {
            return Task.Run(() => {
                var a = Prepare(value);
                var format = a.Destination.PreferredFormat;
                var image = Render(a, a.Size, format.IsHdr());
                if (format.IsHdr() && format == PreferredDdsFormat.AutoHDR && !image.AnyOutOfRange()) {
                    image = Render(a, a.Size, false);
                    format = PreferredDdsFormat.AutoTransparency;
                }
                DdsWriter.Save(Path.Combine(location, a.Destination.TextureName), image, format);
                lock (_sync) {
                    if (_saving) _saved[a.Destination.TextureName] = image;
                }
            });
        }

        public void SetCurrentSkinActive(bool active) {
            _skinActive = active;
        }
        #endregion
    }
}
