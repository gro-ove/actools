using System;
using System.Collections;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Builds a settings page as rows of label + control, bound two-way to CM’s settings objects. CM saves those objects
    /// itself (AC’s ini files a moment after a change, CM’s own values immediately), so pages need no Save button.
    /// </summary>
    public class SettingsForm : UserControl {
        private readonly StackPanel _panel = new StackPanel { Spacing = 4, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        private Grid _grid;

        public SettingsForm() {
            Content = new ScrollViewer { Content = _panel, Padding = new Thickness(0, 0, 16, 16) };
        }

        private static Binding Bind(object source, string path, BindingMode mode = BindingMode.TwoWay, IValueConverter converter = null) {
            return new Binding(path) { Source = source, Mode = mode, Converter = converter };
        }

        public SettingsForm Section(string title, string note = null) {
            var heading = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, _panel.Children.Count == 0 ? 0 : 22, 0, 4) };
            _panel.Children.Add(heading);
            if (note != null) Note(note);
            _grid = new Grid { ColumnDefinitions = new ColumnDefinitions("260,*"), RowSpacing = 8 };
            _panel.Children.Add(_grid);
            return this;
        }

        public SettingsForm Note(string text) {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.65, Margin = new Thickness(0, 0, 0, 6) };
            _panel.Children.Add(block);
            _grid = null;
            return this;
        }

        private T Row<T>(string label, T control, string hint = null, object visibilitySource = null, string visibilityPath = null) where T : Control {
            if (_grid == null) Section("");
            var row = _grid.RowDefinitions.Count;
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 0) };
            text.Classes.Add("dim");
            if (hint != null) ToolTip.SetTip(text, hint);
            Grid.SetRow(text, row);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            if (visibilitySource != null) {
                text.Bind(IsEnabledProperty, Bind(visibilitySource, visibilityPath, BindingMode.OneWay));
                control.Bind(IsEnabledProperty, Bind(visibilitySource, visibilityPath, BindingMode.OneWay));
            }
            AccessibleNames.Label(control, label, hint);
            _grid.Children.Add(text);
            _grid.Children.Add(control);
            return control;
        }

        public SettingsForm Toggle(string label, object source, string path, string hint = null, object enabledSource = null, string enabledPath = null) {
            var box = new ToggleSwitch { OnContent = "", OffContent = "", Padding = new Thickness(0) };
            box.Bind(ToggleButton.IsCheckedProperty, Bind(source, path));
            Row(label, box, hint, enabledSource, enabledPath);
            return this;
        }

        public SettingsForm Slider(string label, object source, string path, double min, double max, double step = 1, string format = "0",
                string unit = null, object enabledSource = null, string enabledPath = null) {
            var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 10, TickFrequency = step,
                IsSnapToTickEnabled = true, Width = 320, VerticalAlignment = VerticalAlignment.Center };
            slider.Bind(RangeBase.ValueProperty, Bind(source, path));
            var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 70, Margin = new Thickness(12, 0, 0, 0) };
            value.Bind(TextBlock.TextProperty, Bind(source, path, BindingMode.OneWay,
                    new FuncValueConverter<object, string>(x => Convert.ToDouble(x ?? 0d, CultureInfo.InvariantCulture).ToString(format, CultureInfo.InvariantCulture) + unit)));
            Row(label, new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, value } }, null, enabledSource, enabledPath);
            return this;
        }

        /// <summary>A choice from a list; items show their DisplayName (CM’s SettingEntry, ResolutionEntry…) or ToString().</summary>
        public SettingsForm Combo(string label, object source, string itemsPath, string selectedPath, string hint = null,
                object enabledSource = null, string enabledPath = null, string displayPath = "DisplayName") {
            var combo = new ComboBox { MinWidth = 240, HorizontalAlignment = HorizontalAlignment.Left };
            combo.Bind(ItemsControl.ItemsSourceProperty, Bind(source, itemsPath, BindingMode.OneWay));
            combo.Bind(SelectingItemsControl.SelectedItemProperty, Bind(source, selectedPath));
            if (displayPath != null) {
                combo.ItemTemplate = new FuncDataTemplate<object>((item, _) => {
                    var t = new TextBlock();
                    t.Bind(TextBlock.TextProperty, new Binding(displayPath) { FallbackValue = item?.ToString() });
                    return t;
                });
            }
            Row(label, combo, hint, enabledSource, enabledPath);
            return this;
        }

        public SettingsForm Text(string label, object source, string path, string watermark = null, bool multiline = false, double width = 320) {
            var box = new TextBox { PlaceholderText = watermark, Width = width, HorizontalAlignment = HorizontalAlignment.Left,
                AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, MinHeight = multiline ? 80 : 0 };
            box.Bind(TextBox.TextProperty, Bind(source, path));
            Row(label, box);
            return this;
        }

        public SettingsForm Value(string label, string text) {
            Row(label, new SelectableTextBlock { Text = text ?? "not found", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            return this;
        }

        /// <summary>A colour (CM’s System.Windows.Media.Color stand-in) as “#RRGGBB” with a swatch.</summary>
        public SettingsForm ColorPick(string label, object source, string path) {
            var box = new TextBox { Width = 110, PlaceholderText = "#RRGGBB" };
            box.Bind(TextBox.TextProperty, new Binding(path) {
                Source = source, Mode = BindingMode.TwoWay, Converter = new HexColorConverter(), UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
            });
            var swatch = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center };
            void Update() => swatch.Background = Color.TryParse(box.Text ?? "", out var c) ? new SolidColorBrush(c) : null;
            box.PropertyChanged += (s, e) => {
                if (e.Property == TextBox.TextProperty) Update();
            };
            Update();
            Row(label, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { swatch, box } });
            return this;
        }

        private sealed class HexColorConverter : IValueConverter {
            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) {
                return value is System.Windows.Media.Color c ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : null;
            }

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) {
                return value is string s && Color.TryParse(s.Trim(), out var c)
                        ? System.Windows.Media.Color.FromRgb(c.R, c.G, c.B) : (object)BindingOperations.DoNothing;
            }
        }

        public SettingsForm Custom(string label, Control control) {
            Row(label, control);
            return this;
        }
    }
}
