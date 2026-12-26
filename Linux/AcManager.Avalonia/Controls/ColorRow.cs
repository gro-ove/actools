using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Controls {
    /// <summary>A colour field: a caption, hex text and a swatch with a palette (livery icons, paint shop).</summary>
    internal sealed class ColorRow : StackPanel {
        internal static readonly Color[] Palette = {
            Colors.White, Color.Parse("#C0C0C0"), Color.Parse("#606060"), Colors.Black, Color.Parse("#D32F2F"), Color.Parse("#F57C00"),
            Color.Parse("#FBC02D"), Color.Parse("#388E3C"), Color.Parse("#00897B"), Color.Parse("#0288D1"), Color.Parse("#1A237E"),
            Color.Parse("#7B1FA2"), Color.Parse("#C2185B"), Color.Parse("#795548"), Color.Parse("#B0BEC5"), Color.Parse("#FFD700")
        };

        private readonly TextBox _box = new TextBox { Width = 100 };
        private readonly Button _swatch = new Button { Width = 32, Height = 28, Padding = new Thickness(0) };
        private readonly Action _changed;
        private Color _color = Colors.White;

        public ColorRow(string caption, Action changed, double captionWidth = 110) {
            _changed = changed;
            Orientation = Orientation.Horizontal;
            Spacing = 8;
            AutomationProperties.SetName(_box, caption + ", hex");
            AutomationProperties.SetName(_swatch, caption + ": pick from palette");
            var palette = new WrapPanel { Width = 8 * 30 };
            foreach (var c in Palette) {
                var b = new Button { Width = 26, Height = 26, Margin = new Thickness(2), Padding = new Thickness(0), Background = new SolidColorBrush(c) };
                AutomationProperties.SetName(b, $"#{c.R:X2}{c.G:X2}{c.B:X2}");
                b.Click += (s, e) => {
                    Color = c;
                    _swatch.Flyout?.Hide();
                };
                palette.Children.Add(b);
            }
            _swatch.Flyout = new Flyout { Content = palette };
            _box.LostFocus += (s, e) => Apply();
            _box.KeyDown += (s, e) => {
                if (e.Key == Key.Enter) Apply();
            };
            if (!string.IsNullOrEmpty(caption)) {
                Children.Add(new TextBlock { Text = caption, Width = captionWidth, VerticalAlignment = VerticalAlignment.Center });
            }
            Children.Add(_box);
            Children.Add(_swatch);
            Show();
        }

        public Color Color {
            get => _color;
            set {
                _color = value;
                Show();
                _changed();
            }
        }

        /// <summary>Sets the colour without calling back (for loading values).</summary>
        public void SetQuietly(Color value) {
            _color = value;
            Show();
        }

        private void Apply() {
            if (Color.TryParse((_box.Text ?? "").Trim(), out var c) && c != _color) Color = c;
            else Show();
        }

        private void Show() {
            _box.Text = $"#{_color.R:X2}{_color.G:X2}{_color.B:X2}";
            _swatch.Background = new SolidColorBrush(_color);
        }
    }
}
