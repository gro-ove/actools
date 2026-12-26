using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using ImageMagick;
using JetBrains.Annotations;
using MoonSharp.Interpreter;

namespace AcManager.Tools.Objects {
    /// <summary>
    /// The texture a car’s textures script draws on (Lua <c>Texture{ width, height, background, scale }</c>), with CM’s
    /// commands: Text, Image, TrackMap, WeatherIcon and Save. CM lays these out as WPF elements in a grid cell; this
    /// draws the same layout with Magick.NET:
    /// <list type="bullet">
    /// <item>x/y/width/height give each element a slot as CM’s margins do (width or height 0: up to the texture’s edge;
    /// right/bottom alignment counts x/y from that edge), and the element is aligned in its slot;</item>
    /// <item>text has its natural size (system fonts through fontconfig, or CM’s bitmap fonts: font.png + font.txt);
    /// images and the track outline are fitted to the slot by <c>stretch</c>;</item>
    /// <item>scaleX/scaleY/rotate transform the element before it’s placed (WPF’s LayoutTransform);</item>
    /// <item>effects: OverlayColor, Grayscale, Invert, InvertKeepColors.</item>
    /// </list>
    /// Coordinates are in texture units; <c>scale</c> multiplies the saved resolution, as CM’s DPI does.
    /// </summary>
    public sealed class CmTexturesScriptCanvas {
        /// <summary>WPF’s Stretch, under the same names and values.</summary>
        public enum StretchMode {
            None = 0,
            Fill = 1,
            Uniform = 2,
            UniformToFill = 3
        }

        [CanBeNull]
        private readonly ExtraDataProvider _data;

        [NotNull]
        private readonly CarObject.RaceTexturesContext _texturesContext;

        [NotNull]
        private readonly Action<string, byte[]> _saveCallback;

        private readonly double _width, _height, _scale;
        private readonly MagickImage _canvas;

        public CmTexturesScriptCanvas(Table v, [CanBeNull] ExtraDataProvider data, [NotNull] CarObject.RaceTexturesContext texturesContext,
                [NotNull] Action<string, byte[]> saveCallback) {
            _data = data;
            _texturesContext = texturesContext;
            _saveCallback = saveCallback;
            _scale = Num(v, "scale", 1d);
            _width = Num(v, "width", 256d);
            _height = Num(v, "height", 256d);
            _canvas = new MagickImage(GetColor(v, "background", MagickColors.Transparent), Px(_width), Px(_height));
        }

        [UsedImplicitly]
        public bool Text(Table v) {
            var text = GetText(v);
            if (text == null) return false;
            var color = GetColor(v, "color", MagickColors.White);
            var font = v[@"font"]?.ToString();
            var fontSize = Num(v, "fontSize", 30d);

            MagickImage element = null;
            if (!string.IsNullOrWhiteSpace(font)) {
                var fontPng = _data?.Get(font + ".png");
                var fontTxt = _data?.Get(font + ".txt");
                if (fontPng != null && fontTxt != null) {
                    element = BitmapFontText(text, fontPng, fontTxt, fontSize, Num(v, "spacing", 0d), color);
                    if (element == null) return true;
                }
            }

            if (element == null) {
                if (Num(v, "bb", 0d) != 0d) text = Regex.Replace(text, @"\[/?\w+(=[^\]]*)?\]", "");
                element = SystemFontText(text, font, fontSize, (int)Num(v, "fontWeight", 400d), Num(v, "fontItalic", 0d) != 0d, color);
            }

            using (element) {
                Place(element, v, false);
            }
            return true;
        }

        [UsedImplicitly]
        public bool Image(Table v) {
            var data = _data?.Get(GetText(v, "name") ?? "");
            if (data == null) {
                Logging.Warning($"Image not found: {GetText(v, "name")}");
                return false;
            }
            using (var image = new MagickImage(data)) {
                ApplyEffect(image, v[@"effect"]?.ToString());
                Place(image, v, true);
            }
            return true;
        }

        [UsedImplicitly]
        public bool TrackMap(Table v) {
            var filename = _texturesContext.Track?.OutlineImage;
            if (filename == null || !File.Exists(filename)) {
                Logging.Warning("Outline image not available");
                return false;
            }
            using (var image = new MagickImage(filename)) {
                if (Num(v, "cropTransparent", 1d) != 0d) {
                    image.BackgroundColor = MagickColors.Transparent;
                    image.Trim();
                    image.ResetPage();
                }
                ApplyEffect(image, v[@"effect"]?.ToString());
                Place(image, v, true);
            }
            return true;
        }

        [UsedImplicitly]
        public bool WeatherIcon(Table v) {
            var icons = _data?.GetKeys(GetText(v, "icons") ?? "").ToList();
            if (icons == null || icons.Count == 0) {
                Logging.Warning($"Icons not found: {GetText(v, "icons")}");
                return false;
            }
            if (_texturesContext.Weather == null) return false;

            var weatherType = _texturesContext.Weather.Type;
            if (weatherType == WeatherType.None) weatherType = WeatherObject.TryToDetectWeatherTypeById(_texturesContext.Weather.Id);
            var available = icons.Select(x => new {
                Type = Enum.TryParse<WeatherType>(Regex.Replace(x, @"^.*/|\.\w+$|\W", ""), true, out var type) ? type : WeatherType.None,
                FileName = x
            }).ToList();
            var closest = weatherType.FindClosestWeather(available.Select(x => x.Type));
            if (closest == null || closest == WeatherType.None) {
                Logging.Warning($"Closest icon not found: {GetText(v, "icons")}");
                return false;
            }
            var data = _data?.Get(available.FirstOrDefault(x => x.Type == closest)?.FileName ?? string.Empty);
            if (data == null) return false;
            using (var image = new MagickImage(data)) {
                ApplyEffect(image, v[@"effect"]?.ToString());
                Place(image, v, true);
            }
            return true;
        }

        [UsedImplicitly]
        public void Save(string name) {
            using (var copy = (MagickImage)_canvas.Clone()) {
                copy.Format = MagickFormat.Png32;
                _saveCallback.Invoke(name, copy.ToByteArray(MagickFormat.Png32));
            }
        }

        #region Drawing
        private uint Px(double units) => (uint)Math.Max(1, Math.Round(units * _scale));

        /// <summary>CM’s bitmap fonts: font.png holds characters 32–126 in a row, font.txt each one’s start (0–1).</summary>
        [CanBeNull]
        private MagickImage BitmapFontText(string text, byte[] png, byte[] txt, double fontSize, double spacing, MagickColor color) {
            List<double> starts;
            try {
                starts = txt.ToUtf8String().Split('\n').Select(line => FlexibleParser.TryParseDouble(line) ?? 0d).ToList();
            } catch (Exception e) {
                Logging.Warning("Font damaged: " + e);
                return null;
            }

            using (var font = new MagickImage(png)) {
                var glyphs = new List<MagickImage>();
                try {
                    foreach (var c in text) {
                        var i = c < 32 || c > 126 ? 0 : c - 32;
                        if (i >= starts.Count) return null;
                        var x = starts[i];
                        var w = (i + 1 == starts.Count ? 1d : starts[i + 1]) - x;
                        if (x + w <= 0d || x >= 1d) return null; // as CM: an unknown character stops the text
                        if (x < 0) {
                            w += x;
                            x = 0d;
                        }
                        w = Math.Min(w, 1d - x);
                        var glyph = (MagickImage)font.Clone();
                        glyph.Crop(new MagickGeometry((int)(x * font.Width), 0, (uint)Math.Max(1, w * font.Width), font.Height));
                        glyph.ResetPage();
                        var height = Px(fontSize);
                        glyph.Resize(new MagickGeometry((uint)Math.Max(1, Math.Round((double)height * glyph.Width / glyph.Height)), height) { IgnoreAspectRatio = true });
                        glyphs.Add(glyph);
                    }
                    if (glyphs.Count == 0) return null;

                    var gap = (int)Math.Round(spacing * _scale);
                    var total = glyphs.Sum(x => (int)x.Width) + gap * (glyphs.Count - 1);
                    var result = new MagickImage(MagickColors.Transparent, (uint)Math.Max(1, total), Px(fontSize));
                    var left = 0;
                    foreach (var glyph in glyphs) {
                        result.Composite(glyph, left, 0, CompositeOperator.Over);
                        left += (int)glyph.Width + gap;
                    }
                    MaskByRed(result, color);
                    return result;
                } finally {
                    foreach (var glyph in glyphs) glyph.Dispose();
                }
            }
        }

        /// <summary>CM’s AsTransparencyMask: the colour, with the (premultiplied) red channel as opacity.</summary>
        private static void MaskByRed(MagickImage image, MagickColor color) {
            image.HasAlpha = true;
            using (var pixels = image.GetPixels()) {
                var channels = (int)image.ChannelCount;
                var values = pixels.ToArray() ?? new byte[0];
                for (var i = 0; i + 3 < values.Length; i += channels) {
                    var opacity = values[i] * values[i + 3] / 255 * color.A / 255;
                    values[i] = color.R;
                    values[i + 1] = color.G;
                    values[i + 2] = color.B;
                    values[i + 3] = (byte)opacity;
                }
                pixels.SetPixels(values);
            }
        }

        private MagickImage SystemFontText(string text, [CanBeNull] string font, double fontSize, int weight, bool italic, MagickColor color) {
            // “Arial Bold” and the like: fontconfig wants the family and the weight apart.
            var family = font ?? "Segoe UI";
            var bold = Regex.Match(family, @"\s+(Bold|Black|Heavy|Semibold|Light)$", RegexOptions.IgnoreCase);
            if (bold.Success) {
                family = family.Substring(0, bold.Index);
                var word = bold.Groups[1].Value.ToLowerInvariant();
                weight = Math.Max(weight, word == "light" ? 300 : word == "semibold" ? 600 : word == "bold" ? 700 : 900);
            }
            var settings = new MagickReadSettings {
                Font = FindFontFile(family, weight, italic),
                FontPointsize = fontSize * _scale,
                FontWeight = (ImageMagick.FontWeight)Math.Max(100, Math.Min(900, (int)Math.Round(weight / 100d) * 100)),
                FontStyle = italic ? FontStyleType.Italic : FontStyleType.Normal,
                FillColor = color,
                BackgroundColor = MagickColors.Transparent,
                Density = new Density(72)
            };
            var image = new MagickImage("label:" + text.Replace("%", "%%").Replace("\\", "\\\\"), settings);
            image.ResetPage();
            return image;
        }

        private static readonly Dictionary<string, string> FontFiles = new Dictionary<string, string>();

        /// <summary>
        /// The font file fontconfig picks for a family (its own substitute when the family isn’t installed: Arial becomes
        /// Liberation Sans and so on, as on the desktop). WPF falls back to its default font in that case.
        /// </summary>
        [CanBeNull]
        private static string FindFontFile(string family, int weight, bool italic) {
            // fontconfig’s weight scale: 80 regular, 100 medium, 180 semibold, 200 bold, 210 black.
            var fcWeight = weight >= 800 ? 210 : weight >= 700 ? 200 : weight >= 600 ? 180 : weight >= 500 ? 100 : weight >= 350 ? 80 : 50;
            var pattern = $"{family.Replace(":", "").Replace("-", "\\-")}:weight={fcWeight}{(italic ? ":slant=100" : "")}";
            lock (FontFiles) {
                if (FontFiles.TryGetValue(pattern, out var cached)) return cached;
                string file = null;
                try {
                    var info = new System.Diagnostics.ProcessStartInfo("fc-match") {
                        RedirectStandardOutput = true, UseShellExecute = false, ArgumentList = { "-f", "%{file}", pattern }
                    };
                    using (var process = System.Diagnostics.Process.Start(info)) {
                        file = process?.StandardOutput.ReadToEnd().Trim();
                        process?.WaitForExit(5000);
                    }
                    if (string.IsNullOrEmpty(file) || !File.Exists(file)) file = null;
                } catch (Exception e) {
                    Logging.Warning("fc-match failed: " + e.Message);
                }
                return FontFiles[pattern] = file;
            }
        }

        private static void ApplyEffect(MagickImage image, [CanBeNull] string effect) {
            if (string.IsNullOrWhiteSpace(effect)) return;
            image.HasAlpha = true;
            if (effect.StartsWith("Color:", StringComparison.OrdinalIgnoreCase)) {
                var color = ParseColor(effect.Substring(6)) ?? MagickColors.White;
                image.Evaluate(Channels.Red, EvaluateOperator.Set, Quantum.Max * color.R / 255d);
                image.Evaluate(Channels.Green, EvaluateOperator.Set, Quantum.Max * color.G / 255d);
                image.Evaluate(Channels.Blue, EvaluateOperator.Set, Quantum.Max * color.B / 255d);
            } else if (effect.Equals("Grayscale", StringComparison.OrdinalIgnoreCase)) {
                image.Grayscale();
            } else if (effect.Equals("Invert", StringComparison.OrdinalIgnoreCase)) {
                image.Negate(Channels.RGB);
            } else if (effect.Equals("InvertKeepColors", StringComparison.OrdinalIgnoreCase)) {
                image.Negate(Channels.RGB);
                image.Modulate(new Percentage(100), new Percentage(100), new Percentage(0));
            }
        }

        /// <summary>Puts an element (already at the saved resolution) in its slot, as CM’s margins and alignment do.</summary>
        private void Place(MagickImage element, Table v, bool fitToSlot) {
            var left = Num(v, "x", 0d);
            var top = Num(v, "y", 0d);
            var width = Num(v, "width", 0d);
            var height = Num(v, "height", 0d);
            var rotate = Num(v, "rotate", 0d);
            var scaleX = Num(v, "scaleX", 1d);
            var scaleY = Num(v, "scaleY", 1d);
            var ha = (HorizontalAlignment)(int)Num(v, "horizontalAlignment", (int)HorizontalAlignment.Left);
            var va = (VerticalAlignment)(int)Num(v, "verticalAlignment", (int)VerticalAlignment.Top);

            // Slot, from CM’s margins (in texture units).
            var mLeft = ha == HorizontalAlignment.Right ? (width <= 0d ? 0 : _width - width + left) : left;
            var mRight = ha == HorizontalAlignment.Right ? -left : width <= 0d ? 0 : _width - width - left;
            var mTop = va == VerticalAlignment.Bottom ? (height <= 0d ? 0 : _height - height + top) : top;
            var mBottom = va == VerticalAlignment.Bottom ? -top : height <= 0d ? 0 : _height - height - top;
            var slotW = _width - mLeft - mRight;
            var slotH = _height - mTop - mBottom;

            if (fitToSlot) {
                var stretch = (StretchMode)(int)Num(v, "stretch", (int)StretchMode.Uniform);
                if (!Fit(element, stretch, slotW / scaleX * _scale, slotH / scaleY * _scale)) return;
            }

            if (Math.Abs(scaleX - 1d) > 0.0001 || Math.Abs(scaleY - 1d) > 0.0001) {
                element.Resize(new MagickGeometry((uint)Math.Max(1, Math.Round(element.Width * scaleX)),
                        (uint)Math.Max(1, Math.Round(element.Height * scaleY))) { IgnoreAspectRatio = true });
            }
            if (Math.Abs(rotate) > 0.0001) {
                element.BackgroundColor = MagickColors.Transparent;
                element.Rotate(rotate);
                element.ResetPage();
            }

            var w = element.Width / _scale;
            var h = element.Height / _scale;
            var x = ha == HorizontalAlignment.Right ? mLeft + slotW - w : ha == HorizontalAlignment.Center ? mLeft + (slotW - w) / 2 : mLeft;
            var y = va == VerticalAlignment.Bottom ? mTop + slotH - h : va == VerticalAlignment.Center ? mTop + (slotH - h) / 2 : mTop;
            _canvas.Composite(element, (int)Math.Round(x * _scale), (int)Math.Round(y * _scale), CompositeOperator.Over);
        }

        /// <summary>WPF Image sizing in a slot (pixels). False if there’s no room.</summary>
        private static bool Fit(MagickImage image, StretchMode stretch, double slotW, double slotH) {
            if (stretch == StretchMode.None) return true;
            if (slotW < 1 || slotH < 1) return false;
            var ratio = (double)image.Width / image.Height;
            switch (stretch) {
                case StretchMode.Fill:
                    image.Resize(new MagickGeometry((uint)Math.Round(slotW), (uint)Math.Round(slotH)) { IgnoreAspectRatio = true });
                    break;
                case StretchMode.Uniform:
                    var w = Math.Min(slotW, slotH * ratio);
                    image.Resize(new MagickGeometry((uint)Math.Max(1, Math.Round(w)), (uint)Math.Max(1, Math.Round(w / ratio))) { IgnoreAspectRatio = true });
                    break;
                case StretchMode.UniformToFill:
                    var cw = Math.Max(slotW, slotH * ratio);
                    image.Resize(new MagickGeometry((uint)Math.Max(1, Math.Round(cw)), (uint)Math.Max(1, Math.Round(cw / ratio))) { IgnoreAspectRatio = true });
                    image.Crop(new MagickGeometry(0, 0, (uint)Math.Round(slotW), (uint)Math.Round(slotH)));
                    image.ResetPage();
                    break;
            }
            return true;
        }
        #endregion

        #region Values
        private static double Num(Table v, string key, double fallback) {
            var value = v?[key];
            switch (value) {
                case double d:
                    return d;
                case string s:
                    return FlexibleParser.TryParseDouble(s) ?? fallback;
                case bool b:
                    return b ? 1d : 0d;
                default:
                    return value == null ? fallback : Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>CM’s colours: #RGB, #RRGGBB, #AARRGGBB (WPF order) or a name.</summary>
        [CanBeNull]
        private static MagickColor ParseColor([CanBeNull] string value) {
            if (string.IsNullOrWhiteSpace(value)) return null;
            value = value.Trim();
            try {
                if (value.StartsWith("#") && value.Length == 9) value = "#" + value.Substring(3) + value.Substring(1, 2);
                return new MagickColor(value);
            } catch (Exception) {
                return null;
            }
        }

        private static MagickColor GetColor(Table v, string key, MagickColor fallback) => ParseColor(v?[key]?.ToString()) ?? fallback;

        [CanBeNull]
        private string GetText(Table v, string key = "text") {
            var s = v?[key]?.ToString();
            return s == null ? null : Regex.Replace(s, @"\{([A-Z]\w+)\}", m => {
                switch (m.Groups[1].Value) {
                    case "Temperature":
                        return _texturesContext.Temperature?.ToInvariantString();
                    case "Wind":
                        return _texturesContext.Wind?.ToInvariantString();
                    case "WindDirection":
                        return _texturesContext.WindDirection?.ToInvariantString();
                    case "WindDirectionShort":
                        return _texturesContext.WindDirection?.ToDisplayWindDirection();
                    case "TrackName":
                        return _texturesContext.Track?.MainTrackObject.DisplayNameWithoutCount;
                    default:
                        return m.Value;
                }
            });
        }
        #endregion
    }
}
