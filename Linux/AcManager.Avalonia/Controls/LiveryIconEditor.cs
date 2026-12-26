using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AcManager.Avalonia.Platform;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s livery icon editor for a skin: a style over a shape (up to three colours) and the skin’s number, from CM’s
    /// livery pieces; saves livery.png for this skin, or for every skin of the car (each with its own colours and number).
    /// </summary>
    public sealed class LiveryIconEditor : DockPanel {
        private const string KeyStyle = "__LiveryIconEditor.style", KeyShape = "__LiveryIconEditor.shape", KeyNumbers = "__LiveryIconEditor.numbers";

        private readonly CarSkinObject _skin;
        private readonly IReadOnlyList<LiveryResource> _styles = LiveryResource.List("Styles");
        private readonly IReadOnlyList<LiveryResource> _shapes = LiveryResource.List("Shapes");
        private readonly IReadOnlyList<LiveryResource> _numbers = LiveryResource.List("Numbers", true);
        private readonly ComboBox _style = new ComboBox { MinWidth = 200 }, _shape = new ComboBox { MinWidth = 200 }, _numbersBox = new ComboBox { MinWidth = 200 };
        private readonly TextBox _number = new TextBox { Width = 80 };
        private readonly ColorRow _color1, _color2, _color3, _textColor;
        private readonly Border _preview = new Border { Width = LiveryIcons.Width, Height = LiveryIcons.Height, ClipToBounds = true };
        private readonly Image _current = new Image { Width = 128, Height = 128 };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private bool _loading = true;

        public LiveryIconEditor(CarSkinObject skin, Action close) {
            _skin = skin;
            _color1 = new ColorRow("Colour", Update);
            _color2 = new ColorRow("Second colour", Update);
            _color3 = new ColorRow("Third colour", Update);
            _textColor = new ColorRow("Number colour", Update);

            var top = new StackPanel {
                Children = {
                    new TextBlock { Text = "Livery icon: " + skin.DisplayName, FontSize = 20, FontWeight = FontWeight.SemiBold },
                    Hint("The small icon AC and CM show for a skin (livery.png), made from CM’s livery styles and shapes. "
                            + "Colours start from the skin’s paint (with the car’s paint shop rules) or its preview, as in CM.")
                }
            };
            SetDock(top, Dock.Top);
            Children.Add(top);

            var save = new Button { Content = "Save", Classes = { "accent" } };
            save.Click += (s, e) => SaveCurrent();
            var saveAll = new Button { Content = "Save for all skins…" };
            ToolTip.SetTip(saveAll, "Same style and shape for every skin of this car, each with its own colours (from its preview) and number");
            saveAll.Click += async (s, e) => await SaveAll();
            var closeButton = new Button { Content = "Close" };
            closeButton.Click += (s, e) => close();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { save, saveAll, closeButton } };
            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            SetDock(buttons, Dock.Right);
            bottom.Children.Add(buttons);
            bottom.Children.Add(_status);
            SetDock(bottom, Dock.Bottom);
            Children.Add(bottom);

            // Left: the new icon, large, and the current one.
            var previews = new StackPanel {
                Spacing = 8, Margin = new Thickness(0, 0, 24, 0),
                Children = {
                    Dim("New"),
                    new Border { Background = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30)), Padding = new Thickness(8),
                            Child = new Viewbox { Width = 256, Height = 256, Child = _preview } },
                    Dim("Current"), _current
                }
            };
            AutomationProperties.SetName(_preview, "New livery icon");
            AutomationProperties.SetName(_current, "Current livery icon");
            SetDock(previews, Dock.Left);
            Children.Add(previews);

            _style.ItemsSource = _styles;
            _shape.ItemsSource = _shapes;
            _numbersBox.ItemsSource = _numbers;
            AutomationProperties.SetName(_style, "Style");
            AutomationProperties.SetName(_shape, "Shape");
            AutomationProperties.SetName(_numbersBox, "Number style");
            AutomationProperties.SetName(_number, "Number");
            var guess = new Button { Content = "Guess colours" };
            ToolTip.SetTip(guess, "From the skin’s preview, as CM does");
            guess.Click += (s, e) => GuessColors();
            var random = new Button { Content = "Random shape" };
            random.Click += (s, e) => _shape.SelectedIndex = new Random().Next(_shapes.Count);

            var form = new StackPanel {
                Spacing = 8,
                Children = {
                    Row("Style", _style), Row("Shape", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _shape, random } }),
                    _color1, _color2, _color3, Row("", guess),
                    Row("Number style", _numbersBox), Row("Number", _number), _textColor
                }
            };
            Children.Add(new ScrollViewer { Content = form });

            _style.SelectionChanged += (s, e) => Update();
            _shape.SelectionChanged += (s, e) => Update();
            _numbersBox.SelectionChanged += (s, e) => Update();
            _number.TextChanged += (s, e) => Update();

            // CM’s starting point: the last style and shape, the skin’s number (no number style when it has none).
            _style.SelectedItem = _styles.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(KeyStyle)) ?? _styles.FirstOrDefault();
            _shape.SelectedItem = _shapes.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(KeyShape)) ?? _shapes.FirstOrDefault();
            var noNumber = string.IsNullOrWhiteSpace(skin.SkinNumber) || skin.SkinNumber == "0" || skin.SkinNumberFromId;
            _numbersBox.SelectedItem = noNumber ? _numbers.FirstOrDefault()
                    : _numbers.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(KeyNumbers) && x.Filename != null) ?? _numbers.ElementAtOrDefault(1);
            _number.Text = string.IsNullOrWhiteSpace(skin.SkinNumber) ? "0" : skin.SkinNumber;
            _textColor.Color = Colors.White;
            ShowCurrent();
            if (_styles.Count == 0) {
                _status.Text = "CM’s livery pieces weren’t found (they come with CM’s data).";
            }
            GuessColors();
            _loading = false;
            Update();
        }

        internal async void GuessColors() {
            var skin = _skin;
            var colors = await LiveryIcons.GuessColorsAsync(skin);
            if (skin != _skin) return;
            _loading = true;
            _color1.Color = colors[0];
            _color2.Color = colors[1];
            _color3.Color = colors[2];
            _loading = false;
            Update();
        }

        internal void Choose(string style, string shape) {
            _style.SelectedItem = _styles.FirstOrDefault(x => x.Id == style) ?? _style.SelectedItem;
            _shape.SelectedItem = _shapes.FirstOrDefault(x => x.Id == shape) ?? _shape.SelectedItem;
        }

        private LiveryValues Values(CarSkinObject skin = null, Color[] colors = null) => new LiveryValues {
            Color = colors?[0] ?? _color1.Color, SecondaryColor = colors?[1] ?? _color2.Color, TertiaryColor = colors?[2] ?? _color3.Color,
            TextColor = _textColor.Color, Shape = _shape.SelectedItem as LiveryResource, Numbers = _numbersBox.SelectedItem as LiveryResource,
            Value = skin == null ? (string.IsNullOrWhiteSpace(_number.Text) ? "0" : _number.Text.Trim())
                    : string.IsNullOrWhiteSpace(skin.SkinNumber) ? "0" : skin.SkinNumber
        };

        private void Update() {
            if (_loading) return;
            var style = _style.SelectedItem as LiveryResource;
            var (styleColors, customShape) = LiveryIcons.ReadProperties(style);
            var (shapeColors, _) = LiveryIcons.ReadProperties(_shape.SelectedItem as LiveryResource);
            var colors = customShape ? styleColors : shapeColors;
            _shape.IsEnabled = !customShape;
            _color2.IsVisible = colors > 1;
            _color3.IsVisible = colors > 2;
            _preview.Child = style == null ? null : LiveryIcons.Build(style, Values());
        }

        private void ShowCurrent() {
            if (File.Exists(_skin.LiveryImage)) {
                using (var stream = new MemoryStream(File.ReadAllBytes(_skin.LiveryImage))) {
                    _current.Source = new Bitmap(stream);
                }
            } else {
                _current.Source = null;
            }
        }

        private void Remember() {
            ValuesStorage.Set(KeyStyle, (_style.SelectedItem as LiveryResource)?.Id);
            ValuesStorage.Set(KeyShape, (_shape.SelectedItem as LiveryResource)?.Id);
            ValuesStorage.Set(KeyNumbers, (_numbersBox.SelectedItem as LiveryResource)?.Id);
        }

        internal void SaveCurrent() {
            if (!(_style.SelectedItem is LiveryResource style)) return;
            try {
                var png = LiveryIcons.Render(style, Values()) ?? throw new InvalidOperationException("The style couldn’t be drawn");
                LiveryIcons.Save(_skin, png);
                Remember();
                ShowCurrent();
                Forget();
                _status.Text = "Saved; the old icon went to the bin.";
            } catch (Exception e) {
                NonfatalError.Notify("Can’t save the livery icon", e);
            }
        }

        internal async System.Threading.Tasks.Task SaveAll(bool ask = true) {
            if (!(_style.SelectedItem is LiveryResource style)) return;
            var car = CarsManager.Instance.GetById(_skin.CarId);
            var skins = car?.SkinsManager.Loaded.ToList() ?? new List<CarSkinObject>();
            if (ask && FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                    $"Replace the livery icons of all {skins.Count} skins of {car?.DisplayName} with “{style.DisplayName}” "
                            + $"over “{(_shape.SelectedItem as LiveryResource)?.DisplayName}”? Each gets colours from its preview; the old icons go to the bin.",
                    "Livery icons", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) return;
            var done = 0;
            foreach (var skin in skins) {
                try {
                    var colors = skin == _skin ? null : await LiveryIcons.GuessColorsAsync(skin);
                    var png = LiveryIcons.Render(style, Values(skin == _skin ? null : skin, colors));
                    if (png == null) continue;
                    LiveryIcons.Save(skin, png);
                    done++;
                } catch (Exception e) {
                    Logging.Warning($"Livery icon for {skin.Id}: {e.Message}");
                }
            }
            Remember();
            ShowCurrent();
            Forget();
            _status.Text = $"Saved {done} of {skins.Count} icons; the old ones went to the bin.";
        }

        private void Forget() {
            var car = CarsManager.Instance.GetById(_skin.CarId);
            CachedImage.Forget(car?.Location ?? Path.GetDirectoryName(_skin.Location));
        }

        private static Control Row(string caption, Control content) => new StackPanel {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = caption, Width = 110, VerticalAlignment = VerticalAlignment.Center }, content }
        };

        private static TextBlock Dim(string text) {
            var block = new TextBlock { Text = text, FontSize = 12 };
            block.Classes.Add("dim");
            return block;
        }

        private static TextBlock Hint(string text) {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 10) };
            block.Classes.Add("dim");
            return block;
        }

        /// <summary>A colour as “#RRGGBB” with a swatch that opens a small palette.</summary>

    }
}
