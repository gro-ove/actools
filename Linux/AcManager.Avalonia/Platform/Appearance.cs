using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s appearance settings for the Linux app: theme (dark, light or the desktop’s), accent colour, interface scale
    /// (which also scales text) and a background image. Kept in CM’s values storage under “Linux.Appearance.*”; applied
    /// at startup and as soon as they change.
    /// </summary>
    public sealed class Appearance : NotifyPropertyChanged {
        public static Appearance Instance { get; } = new Appearance();

        public const string DefaultAccent = "#E0A030";

        /// <summary>CM’s accent presets on Windows, more or less.</summary>
        public static readonly Tuple<string, string>[] AccentPresets = {
            Tuple.Create("Orange (CM)", "#E0A030"),
            Tuple.Create("Red", "#E51400"),
            Tuple.Create("Crimson", "#A20025"),
            Tuple.Create("Magenta", "#D80073"),
            Tuple.Create("Purple", "#A200FF"),
            Tuple.Create("Violet", "#6A00FF"),
            Tuple.Create("Blue", "#1BA1E2"),
            Tuple.Create("Cobalt", "#0050EF"),
            Tuple.Create("Teal", "#00ABA9"),
            Tuple.Create("Emerald", "#008A00"),
            Tuple.Create("Lime", "#8CBF26"),
            Tuple.Create("Amber", "#F0A30A"),
            Tuple.Create("Brown", "#A05000"),
            Tuple.Create("Steel", "#647687"),
        };

        public string[] Themes { get; } = { "Dark", "Light", "System" };

        private Appearance() {
            _theme = ValuesStorage.Get("Linux.Appearance.Theme", "Dark");
            _accent = ValuesStorage.Get("Linux.Appearance.Accent", DefaultAccent);
            _scale = ValuesStorage.Get("Linux.Appearance.Scale", 100d);
            _backgroundImage = ValuesStorage.Get<string>("Linux.Appearance.Background");
            _backgroundOpacity = ValuesStorage.Get("Linux.Appearance.BackgroundOpacity", 20d);
        }

        private string _theme;

        public string Theme {
            get => _theme;
            set {
                if (Apply(value, ref _theme)) {
                    ValuesStorage.Set("Linux.Appearance.Theme", value);
                    ApplyTheme();
                }
            }
        }

        private string _accent;

        /// <summary>“#RRGGBB”.</summary>
        public string Accent {
            get => _accent;
            set {
                if (!TryParse(value, out _)) return;
                if (Apply(value, ref _accent)) {
                    ValuesStorage.Set("Linux.Appearance.Accent", value);
                    ApplyAccent();
                }
            }
        }

        private double _scale;

        /// <summary>Interface scale, percent (text, controls and spacing together).</summary>
        public double Scale {
            get => _scale;
            set {
                value = Math.Max(70, Math.Min(200, Math.Round(value / 5) * 5));
                if (Apply(value, ref _scale)) {
                    ValuesStorage.Set("Linux.Appearance.Scale", value);
                    ScaleChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public event EventHandler ScaleChanged;
        public event EventHandler BackgroundChanged;

        private string _backgroundImage;

        /// <summary>An image shown behind everything (empty for none).</summary>
        public string BackgroundImage {
            get => _backgroundImage;
            set {
                if (string.IsNullOrWhiteSpace(value)) value = null;
                if (Apply(value, ref _backgroundImage)) {
                    ValuesStorage.Set("Linux.Appearance.Background", value);
                    BackgroundChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        private double _backgroundOpacity;

        public double BackgroundOpacity {
            get => _backgroundOpacity;
            set {
                value = Math.Max(0, Math.Min(100, Math.Round(value)));
                if (Apply(value, ref _backgroundOpacity)) {
                    ValuesStorage.Set("Linux.Appearance.BackgroundOpacity", value);
                    BackgroundChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>Applies everything: called once at startup.</summary>
        public void ApplyAll() {
            // Screenshots and checks may ask for a look without saving it.
            var theme = Environment.GetEnvironmentVariable("ACTOOLS_THEME");
            if (!string.IsNullOrEmpty(theme)) _theme = theme;
            var accent = Environment.GetEnvironmentVariable("ACTOOLS_ACCENT");
            if (!string.IsNullOrEmpty(accent) && TryParse(accent, out _)) _accent = accent;
            if (double.TryParse(Environment.GetEnvironmentVariable("ACTOOLS_SCALE"), out var scale)) _scale = scale;
            var background = Environment.GetEnvironmentVariable("ACTOOLS_BACKGROUND");
            if (!string.IsNullOrEmpty(background)) _backgroundImage = background;
            ApplyTheme();
            ApplyAccent();
        }

        private void ApplyTheme() {
            var app = Application.Current;
            if (app == null) return;
            app.RequestedThemeVariant = _theme == "Light" ? ThemeVariant.Light : _theme == "System" ? ThemeVariant.Default : ThemeVariant.Dark;
        }

        private void ApplyAccent() {
            var app = Application.Current;
            if (app == null || !TryParse(_accent, out var color)) return;
            // Fluent’s accent shades, the way Windows derives them.
            app.Resources["SystemAccentColor"] = color;
            app.Resources["SystemAccentColorDark1"] = Shade(color, -0.15);
            app.Resources["SystemAccentColorDark2"] = Shade(color, -0.3);
            app.Resources["SystemAccentColorDark3"] = Shade(color, -0.45);
            app.Resources["SystemAccentColorLight1"] = Shade(color, 0.15);
            app.Resources["SystemAccentColorLight2"] = Shade(color, 0.3);
            app.Resources["SystemAccentColorLight3"] = Shade(color, 0.45);
        }

        public static bool TryParse(string value, out Color color) {
            color = default;
            return !string.IsNullOrWhiteSpace(value) && Color.TryParse(value.Trim(), out color);
        }

        private static Color Shade(Color c, double amount) {
            byte Mix(byte v) => (byte)Math.Round(amount < 0 ? v * (1 + amount) : v + (255 - v) * amount);
            return Color.FromArgb(c.A, Mix(c.R), Mix(c.G), Mix(c.B));
        }

        /// <summary>The current accent as a brush (for code-built controls).</summary>
        public static IBrush AccentBrush => new SolidColorBrush(TryParse(Instance._accent, out var c) ? c : Color.Parse(DefaultAccent));

        /// <summary>A theme resource brush (CmDimTextBrush, CmDialogBrush…) as it is now.</summary>
        public static IBrush Brush(string key) {
            return Application.Current?.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) == true ? value as IBrush : null;
        }

        /// <summary>Keeps a property bound to a theme resource, following theme and accent changes.</summary>
        public static void Bind(Control control, AvaloniaProperty property, string key) {
            control.Bind(property, control.GetResourceObservable(key, x => x is Color c ? new SolidColorBrush(c) : x));
        }

        /// <summary>The background image as a brush, or null.</summary>
        public IBrush CreateBackgroundBrush() {
            if (_backgroundImage == null || !File.Exists(_backgroundImage)) return null;
            try {
                return new ImageBrush(new Bitmap(_backgroundImage)) { Stretch = Stretch.UniformToFill, Opacity = _backgroundOpacity / 100d };
            } catch (Exception e) {
                Logging.Warning(e);
                return null;
            }
        }
    }
}
