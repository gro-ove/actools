using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using AcManager.Tools.Helpers;
using AcManager.Tools.Objects;
using AcTools;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using FirstFloor.ModernUI.Helpers;
using ImageMagick;
using JetBrains.Annotations;
using Path = System.IO.Path;

namespace AcManager.Avalonia.Platform {
    /// <summary>One of CM’s livery pieces: a XAML file in CM’s data (Livery/Shapes, Styles or Numbers).</summary>
    public sealed class LiveryResource {
        public string Id { get; }
        public string DisplayName { get; }

        [CanBeNull]
        public string Filename { get; }

        private LiveryResource(string id, string displayName, string filename) {
            Id = id;
            DisplayName = displayName;
            Filename = filename;
        }

        public override string ToString() => DisplayName;

        public static IReadOnlyList<LiveryResource> List(string category, bool prependNone = false) {
            IEnumerable<LiveryResource> list;
            try {
                list = FilesStorage.Instance.GetContentFilesFiltered("*.xaml", ContentCategory.Livery, category)
                        .Select(x => new LiveryResource(Path.GetFileNameWithoutExtension(x.Filename),
                                AcStringValues.NameFromId(Path.GetFileNameWithoutExtension(x.Filename)), x.Filename)).ToList();
            } catch (Exception e) {
                Logging.Warning(e);
                list = new LiveryResource[0];
            }
            return (prependNone ? list.Prepend(new LiveryResource("", "None", null)) : list).ToList();
        }
    }

    /// <summary>What a livery piece’s bindings refer to (CM’s LiveryIconEditor properties).</summary>
    public sealed class LiveryValues {
        public Color Color = Colors.White, SecondaryColor = Colors.Black, TertiaryColor = Colors.Black, TextColor = Colors.White;
        public string Value = "0";
        [CanBeNull] public LiveryResource Shape, Numbers;
    }

    /// <summary>
    /// CM’s livery icons (each skin’s 64×64 livery.png): a style drawn over a shape and a number. CM loads the pieces with
    /// WPF’s XamlReader; Avalonia can’t read WPF XAML, so this builds the elements CM’s pieces use (Grid, Rectangle,
    /// Path, Ellipse, Image, TextBlock, CM’s OutlinedTextBlock, DropShadowEffect) with their bindings: Color,
    /// SecondaryColor, TertiaryColor, TextColor, Value, and Shape/Number (the other pieces, drawn in place).
    /// </summary>
    public static class LiveryIcons {
        public static int Width => CommonAcConsts.LiveryWidth;
        public static int Height => CommonAcConsts.LiveryHeight;

        /// <summary>A piece’s “Colors=2” / “CustomShape:True;Colors:2” tag.</summary>
        public static (int Colors, bool CustomShape) ReadProperties([CanBeNull] LiveryResource resource) {
            int colors = 3;
            var custom = false;
            try {
                if (resource?.Filename == null) return (colors, false);
                var tag = XDocument.Load(resource.Filename).Root?.Attribute("Tag")?.Value;
                foreach (var s in (tag ?? "").Split(';')) {
                    var pair = s.Split(new[] { '=', ':' }, 2);
                    if (pair.Length != 2) continue;
                    switch (pair[0].Trim().ToLowerInvariant()) {
                        case "colors":
                            colors = FlexibleParser.ParseInt(pair[1], 3);
                            break;
                        case "customshape":
                            custom = string.Equals(pair[1].Trim(), "true", StringComparison.OrdinalIgnoreCase);
                            break;
                    }
                }
            } catch (Exception e) {
                Logging.Warning(e);
            }
            return (colors, custom);
        }

        /// <summary>The whole icon for a style; null if the style can’t be read.</summary>
        [CanBeNull]
        public static Control Build([NotNull] LiveryResource style, [NotNull] LiveryValues values) {
            var control = Load(style, values, 0);
            if (control == null) return null;
            control.Width = Width;
            control.Height = Height;
            return control;
        }

        /// <summary>Renders the icon to PNG bytes (64×64, as CM saves it).</summary>
        [CanBeNull]
        public static byte[] Render([NotNull] LiveryResource style, [NotNull] LiveryValues values) {
            var control = Build(style, values);
            if (control == null) return null;
            var size = new Size(Width, Height);
            control.Measure(size);
            control.Arrange(new Rect(size));
            using (var bitmap = new RenderTargetBitmap(new PixelSize(Width, Height), new Vector(96, 96))) {
                bitmap.Render(control);
                using (var stream = new MemoryStream()) {
                    bitmap.Save(stream);
                    return stream.ToArray();
                }
            }
        }

        /// <summary>Saves the icon as the skin’s livery.png; the old one goes to the bin.</summary>
        public static void Save([NotNull] CarSkinObject skin, [NotNull] byte[] png) {
            if (File.Exists(skin.LiveryImage)) FileUtils.Recycle(skin.LiveryImage);
            File.WriteAllBytes(skin.LiveryImage, png);
        }

        #region XAML subset
        [CanBeNull]
        private static Control Load([CanBeNull] LiveryResource resource, LiveryValues values, int depth) {
            if (resource?.Filename == null || depth > 3 || !File.Exists(resource.Filename)) return null;
            try {
                var root = XDocument.Load(resource.Filename).Root;
                return root == null ? null : Element(root, values, Path.GetDirectoryName(resource.Filename) ?? "", depth);
            } catch (Exception e) {
                Logging.Warning($"Can’t read {resource.Filename}: {e.Message}");
                return null;
            }
        }

        [CanBeNull]
        private static Control Element(XElement e, LiveryValues values, string folder, int depth) {
            Control control;
            switch (e.Name.LocalName) {
                case "Grid":
                    var grid = new Grid();
                    foreach (var child in e.Elements().Where(x => !x.Name.LocalName.Contains('.'))) {
                        var c = Element(child, values, folder, depth);
                        if (c != null) grid.Children.Add(c);
                    }
                    control = grid;
                    break;
                case "Rectangle":
                case "Ellipse":
                    // {Binding Shape} / {Binding Number}: CM fills with a VisualBrush of that piece; drawing it here looks the same.
                    var binding = BindingName(e.Attribute("Fill")?.Value);
                    if (binding == "Base") {
                        // CM’s BaseObject: the shape with the number over it.
                        var baseGrid = new Grid { Width = Width, Height = Height };
                        var shapePiece = Load(values.Shape, values, depth + 1);
                        var numbersPiece = Load(values.Numbers, values, depth + 1);
                        foreach (var p in new[] { shapePiece, numbersPiece }.Where(x => x != null)) {
                            p.Width = Width;
                            p.Height = Height;
                            baseGrid.Children.Add(p);
                        }
                        control = new Border { Child = baseGrid, ClipToBounds = true };
                        break;
                    }
                    if (binding == "Shape" || binding == "Number") {
                        var piece = Load(binding == "Shape" ? values.Shape : values.Numbers, values, depth + 1);
                        if (piece == null) return null;
                        piece.Width = Width;
                        piece.Height = Height;
                        control = new Border { Child = piece, ClipToBounds = true };
                        break;
                    }
                    Shape shape = e.Name.LocalName == "Rectangle" ? new Rectangle() : (Shape)new Ellipse();
                    shape.Fill = Brush(e.Attribute("Fill")?.Value, values);
                    shape.Stroke = Brush(e.Attribute("Stroke")?.Value, values);
                    shape.StrokeThickness = Num(e, "StrokeThickness", 0);
                    control = shape;
                    break;
                case "Path":
                    var path = new global::Avalonia.Controls.Shapes.Path { Fill = Brush(e.Attribute("Fill")?.Value, values) };
                    var data = e.Attribute("Data")?.Value;
                    if (data != null) path.Data = Geometry.Parse(data);
                    path.Stroke = Brush(e.Attribute("Stroke")?.Value, values);
                    path.StrokeThickness = Num(e, "StrokeThickness", 0);
                    control = path;
                    break;
                case "Image":
                    var source = e.Attribute("Source")?.Value;
                    var file = source == null ? null : Path.Combine(folder, source);
                    if (file == null || !File.Exists(file)) return null;
                    control = new Image { Source = new Bitmap(file), Stretch = Stretch.Fill };
                    break;
                case "TextBlock":
                case "OutlinedTextBlock":
                    control = Text(e, values);
                    break;
                default:
                    Logging.Warning("Livery element not supported: " + e.Name.LocalName);
                    return null;
            }

            Common(e, control);
            var effect = e.Elements().FirstOrDefault(x => x.Name.LocalName.EndsWith(".Effect"))?.Elements().FirstOrDefault();
            if (effect?.Name.LocalName == "DropShadowEffect") {
                var depthPx = Num(effect, "ShadowDepth", 5);
                var direction = Num(effect, "Direction", 315) * Math.PI / 180;
                control.Effect = new DropShadowEffect {
                    BlurRadius = Num(effect, "BlurRadius", 5),
                    Color = ParseColor(effect.Attribute("Color")?.Value) ?? Colors.Black,
                    Opacity = Num(effect, "Opacity", 1),
                    OffsetX = depthPx * Math.Cos(direction),
                    OffsetY = -depthPx * Math.Sin(direction)
                };
            }
            return control;
        }

        private static Control Text(XElement e, LiveryValues values) {
            var text = Value(e.Attribute("Text")?.Value, values) ?? "";
            var fill = e.Attribute("Fill") != null ? Brush(e.Attribute("Fill")?.Value, values)
                    : e.Attribute("Foreground") != null ? Brush(e.Attribute("Foreground")?.Value, values) : new SolidColorBrush(values.TextColor);
            TextBlock Block(IBrush brush) {
                var block = new TextBlock {
                    Text = text, Foreground = brush, FontSize = Num(e, "FontSize", 12), TextWrapping = TextWrapping.NoWrap,
                    TextAlignment = Enum.TryParse<global::Avalonia.Media.TextAlignment>(e.Attribute("TextAlignment")?.Value, out var a) ? a : global::Avalonia.Media.TextAlignment.Left,
                    HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
                };
                var family = e.Attribute("FontFamily")?.Value;
                if (!string.IsNullOrEmpty(family)) {
                    // CM’s own fonts are WPF resources (“/FirstFloor.ModernUI;component/Fonts/#Segoe Condensed”): the name
                    // after “#”, then a similar installed font.
                    if (family.Contains('#')) family = family.Substring(family.LastIndexOf('#') + 1);
                    var similar = family.IndexOf("Condensed", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "Fira Sans Condensed, DejaVu Sans Condensed, Liberation Sans Narrow, Noto Sans" : "Inter, Noto Sans, DejaVu Sans";
                    block.FontFamily = new FontFamily(family + ", " + similar);
                }
                if (Enum.TryParse<global::Avalonia.Media.FontWeight>(e.Attribute("FontWeight")?.Value, true, out var w)) block.FontWeight = w;
                return block;
            }

            if (e.Name.LocalName != "OutlinedTextBlock") return Block(fill);

            // CM’s OutlinedTextBlock: the text with a stroke round it; here, the stroke colour drawn shifted all round.
            var stroke = Brush(e.Attribute("Stroke")?.Value, values) ?? Brushes.Black;
            var thickness = Num(e, "StrokeThickness", 1);
            var grid = new Grid();
            foreach (var (dx, dy) in new[] { (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1) }) {
                var outline = Block(stroke);
                outline.RenderTransform = new TranslateTransform(dx * thickness, dy * thickness);
                grid.Children.Add(outline);
            }
            grid.Children.Add(Block(fill));
            return grid;
        }

        private static void Common(XElement e, Control control) {
            if (double.TryParse(e.Attribute("Width")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var w)) control.Width = w;
            if (double.TryParse(e.Attribute("Height")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var h)) control.Height = h;
            if (Enum.TryParse<HorizontalAlignment>(e.Attribute("HorizontalAlignment")?.Value, out var ha)) control.HorizontalAlignment = ha;
            if (Enum.TryParse<VerticalAlignment>(e.Attribute("VerticalAlignment")?.Value, out var va)) control.VerticalAlignment = va;
            if (e.Attribute("Opacity") != null) control.Opacity = Num(e, "Opacity", 1);
            var margin = e.Attribute("Margin")?.Value;
            if (margin != null) {
                try {
                    control.Margin = Thickness.Parse(margin);
                } catch (Exception) {
                    // Ignored, as a bad margin.
                }
            }
        }

        [CanBeNull]
        private static string BindingName([CanBeNull] string value) {
            if (value == null || !value.StartsWith("{Binding")) return null;
            return value.Substring(8).Trim(' ', '}').Split(',')[0].Trim();
        }

        [CanBeNull]
        private static string Value([CanBeNull] string value, LiveryValues values) {
            var binding = BindingName(value);
            return binding == null ? value : binding == "Value" ? values.Value : "";
        }

        [CanBeNull]
        private static IBrush Brush([CanBeNull] string value, LiveryValues values) {
            if (string.IsNullOrEmpty(value)) return null;
            switch (BindingName(value)) {
                case null:
                    var color = ParseColor(value);
                    return color.HasValue ? new SolidColorBrush(color.Value) : null;
                case "Color":
                    return new SolidColorBrush(values.Color);
                case "SecondaryColor":
                    return new SolidColorBrush(values.SecondaryColor);
                case "TertiaryColor":
                    return new SolidColorBrush(values.TertiaryColor);
                case "TextColor":
                    return new SolidColorBrush(values.TextColor);
                default:
                    return null;
            }
        }

        /// <summary>WPF colours: names, #RGB, #RRGGBB, #AARRGGBB (Avalonia reads the same forms).</summary>
        public static Color? ParseColor([CanBeNull] string value) => value != null && Color.TryParse(value.Trim(), out var c) ? c : (Color?)null;

        private static double Num(XElement e, string name, double fallback)
            => double.TryParse(e.Attribute(name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        #endregion

        #region Colours from the paint shop
        private static readonly Dictionary<string, (DateTime Time, List<AcManager.PaintShop.PaintableItem> Items)> PaintableCache
                = new Dictionary<string, (DateTime, List<AcManager.PaintShop.PaintableItem>)>();

        /// <summary>
        /// CM’s guess of a skin’s colours (LiveryIconEditor.GuessColorsAsync): first the paint shop’s rules say which texture
        /// holds the paint (and which hold extra livery colours), and the skin’s own copies of them are averaged; if the
        /// car has no rules, or the skin doesn’t replace the paint texture (a fully custom skin), colours come from its
        /// preview. Unlike CM, no “.png” copy of the texture is left in the skin’s folder.
        /// </summary>
        public static async System.Threading.Tasks.Task<Color[]> GuessColorsAsync([NotNull] CarSkinObject skin) {
            try {
                var result = await GuessColorsFromTexturesAsync(skin);
                if (result != null) return result;
            } catch (Exception e) {
                Logging.Warning("Can’t guess colours with the paint shop: " + e.Message);
            }
            return await System.Threading.Tasks.Task.Run(() => GuessColors(skin));
        }

        private static async System.Threading.Tasks.Task<Color[]> GuessColorsFromTexturesAsync(CarSkinObject skin) {
            var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(skin.CarId);
            if (car == null) return null;
            var kn5Filename = AcPaths.GetMainCarFilename(car.Location, car.AcdData, false);
            if (kn5Filename == null || !File.Exists(kn5Filename)) return null;

            List<AcManager.PaintShop.PaintableItem> paintable;
            lock (PaintableCache) {
                paintable = PaintableCache.TryGetValue(car.Id, out var cached) && DateTime.Now - cached.Time < TimeSpan.FromMinutes(1) ? cached.Items : null;
            }
            if (paintable == null) {
                var materialsKn5 = await System.Threading.Tasks.Task.Run(() => AcTools.Kn5File.Kn5.FromFile(kn5Filename,
                        AcTools.Kn5File.SkippingTextureLoader.Instance, nodeLoader: AcTools.Kn5File.SkippingNodeLoader.Instance));
                paintable = (await AcManager.PaintShop.PaintShop.GetPaintableItemsAsync(skin.CarId, materialsKn5, default))?.ToList();
                if (paintable == null) return null;
                lock (PaintableCache) {
                    PaintableCache[car.Id] = (DateTime.Now, paintable);
                }
            }

            var carPaint = paintable.OfType<AcManager.PaintShop.CarPaint>().FirstOrDefault();
            if (carPaint?.GuessColorsFromPreviews != false) return null;
            var texture = carPaint.DetailsTexture?.TextureName;
            if (texture == null || !File.Exists(Path.Combine(skin.Location, texture))) return null;

            return await System.Threading.Tasks.Task.Run(() => {
                AcTools.Kn5File.IKn5 texturesKn5 = null;
                Color GetColor(string textureName) {
                    if (textureName == null) return Colors.White;
                    byte[] bytes;
                    var filename = Path.Combine(skin.Location, textureName);
                    if (File.Exists(filename)) {
                        bytes = File.ReadAllBytes(filename);
                    } else {
                        texturesKn5 = texturesKn5 ?? AcTools.Kn5File.Kn5.FromFile(kn5Filename,
                                materialLoader: AcTools.Kn5File.SkippingMaterialLoader.Instance, nodeLoader: AcTools.Kn5File.SkippingNodeLoader.Instance);
                        bytes = texturesKn5.TexturesData.GetValueOrDefault(textureName);
                    }
                    if (bytes == null) return Colors.White;
                    var c = ImageUtils.GetTextureColor(bytes);
                    return Color.FromRgb(c.R, c.G, c.B);
                }

                var result = new[] { GetColor(texture), Colors.Black, Colors.Black };
                foreach (var item in paintable.OfType<AcManager.PaintShop.ColoredItem>().Where(x => x.LiveryColorIds?.Length > 0).OrderBy(x => x.LiveryPriority)) {
                    for (var i = 0; i < item.LiveryColorIds.Length; i++) {
                        var slotTexture = item.GetAffectedTextures().ElementAtOrDefault(item.LiveryColorIds[i]);
                        if (i > 2 || slotTexture == null) continue;
                        result[i] = GetColor(slotTexture);
                    }
                }
                return result;
            });
        }
        #endregion

        #region Colours from the preview
        /// <summary>
        /// CM’s fallback guess of a skin’s colours (ImageUtils.GetBaseColors on its preview.jpg): the centre of the picture
        /// grouped into hues, weighted towards the middle and saturated colours, strongest first. Ported to Magick.NET, as
        /// System.Drawing doesn’t run on Linux. GuessColorsAsync() tries the paint shop’s textures first, as CM does.
        /// </summary>
        public static Color[] GuessColors([NotNull] CarSkinObject skin) {
            var result = new[] { Colors.White, Colors.Black, Colors.Black };
            try {
                if (!File.Exists(skin.PreviewImage)) return result;
                const int size = 200, padding = 40;
                const double threshold = 0.2;
                using (var image = new MagickImage(skin.PreviewImage)) {
                    image.Resize(new MagickGeometry(size, size) { IgnoreAspectRatio = true });
                    var colors = new List<ColorEntry>(50);
                    using (var pixels = image.GetPixels()) {
                        for (var y = padding; y < size - padding; y++) {
                            for (var x = padding; x < size - padding; x++) {
                                var p = pixels.GetPixel(x, y).ToColor();
                                if (p == null) continue;
                                var (h, s, b) = Hsl(p.R, p.G, p.B);
                                var w = Math.Max(0, Math.Min(1, 1.2 - Math.Abs((double)x / size - 0.5) - Math.Abs((double)y / size - 0.5)));
                                if (b < 0.1) continue;
                                w += s;
                                var found = false;
                                for (var i = 0; i < colors.Count && !found; i++) {
                                    var en = colors[i];
                                    if (en.Distance(h, s, b) > threshold) continue;
                                    en.Add(h, s, b, w);
                                    for (var j = i + 1; j < colors.Count; j++) {
                                        var em = colors[j];
                                        if (em.Distance(en.H, en.S, en.B) > threshold) continue;
                                        en.Add(em.H, em.S, em.B, em.Weight);
                                        colors.RemoveAt(j--);
                                    }
                                    found = true;
                                }
                                if (!found) colors.Add(new ColorEntry(h, s, b, w));
                            }
                        }
                    }
                    if (colors.Count == 0) return result;
                    var sorted = colors.OrderBy(x => -x.Weight).ToList();
                    var list = sorted.Where(x => x.Weight > sorted[0].Weight * 0.1).Select(x => x.Tune()).ToList();
                    for (var i = 0; i < 3 && i < list.Count; i++) result[i] = list[i];
                }
            } catch (Exception e) {
                Logging.Warning("Can’t guess colors: " + e);
            }
            return result;
        }

        /// <summary>System.Drawing’s GetHue/GetSaturation/GetBrightness (HSL), which CM’s guess uses.</summary>
        private static (double H, double S, double B) Hsl(byte r8, byte g8, byte b8) {
            double r = r8 / 255d, g = g8 / 255d, b = b8 / 255d;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            var l = (max + min) / 2;
            double h = 0, s = 0;
            if (max != min) {
                var d = max - min;
                s = l <= 0.5 ? d / (max + min) : d / (2 - max - min);
                if (r == max) h = (g - b) / d;
                else if (g == max) h = 2 + (b - r) / d;
                else h = 4 + (r - g) / d;
                h *= 60;
                if (h < 0) h += 360;
            }
            return (h, s, l);
        }

        /// <summary>CM’s ImageUtils.ColorEntry (internal there).</summary>
        private sealed class ColorEntry {
            public double H, S, B, Bmax, Weight;

            public ColorEntry(double h, double s, double b, double w) {
                H = h;
                S = s;
                B = b;
                Bmax = b;
                Weight = w;
            }

            public double Distance(double h, double s, double b) {
                var hd = Math.Abs(H - h);
                if (hd > 180) hd = 360 - hd;
                return hd / 360.0 * 3.2 + Math.Abs(S - s) * 0.3 + Math.Abs(B - b) * 0.3;
            }

            public void Add(double h, double s, double b, double w) {
                if (Equals(w, 0d)) return;
                if (h - H >= 180) h -= 360;
                else if (H - h >= 180) H -= 360;
                H = (H * Weight + h * w) / (Weight + w);
                if (H < 0) H += 360;
                else if (H >= 360) H -= 360;
                S = (S * Weight + s * w) / (Weight + w);
                B = (B * Weight + b * w) / (Weight + w);
                Bmax = Math.Max(Bmax, b);
                Weight += w;
            }

            public Color Tune() {
                var (r, g, b) = Hsv(H, Math.Sin(S * Math.PI / 2), (B * 2.0 + Bmax) / 3.0);
                return Color.FromRgb((byte)Math.Max(0, Math.Min(255, (int)(r * 1.30))), (byte)Math.Max(0, Math.Min(255, (int)(g * 1.11))),
                        (byte)Math.Max(0, Math.Min(255, (int)b)));
            }

            private static (int R, int G, int B) Hsv(double hue, double sat, double bri) {
                while (hue < 0) hue += 360;
                while (hue >= 360) hue -= 360;
                double r, g, b;
                if (bri <= 0) {
                    r = g = b = 0;
                } else if (sat <= 0) {
                    r = g = b = bri;
                } else {
                    var hf = hue / 60.0;
                    var i = (int)Math.Floor(hf);
                    var f = hf - i;
                    var pv = bri * (1 - sat);
                    var qv = bri * (1 - sat * f);
                    var tv = bri * (1 - sat * (1 - f));
                    switch (i) {
                        case 0: r = bri; g = tv; b = pv; break;
                        case 1: r = qv; g = bri; b = pv; break;
                        case 2: r = pv; g = bri; b = tv; break;
                        case 3: r = pv; g = qv; b = bri; break;
                        case 4: r = tv; g = pv; b = bri; break;
                        default: r = bri; g = pv; b = qv; break;
                    }
                }
                return ((int)(r * 255), (int)(g * 255), (int)(b * 255));
            }
        }
        #endregion
    }
}
