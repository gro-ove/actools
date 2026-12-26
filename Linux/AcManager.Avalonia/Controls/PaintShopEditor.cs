using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Avalonia.PaintShop;
using AcManager.Avalonia.Platform;
using AcManager.Avalonia.ViewModels;
using AcManager.PaintShop;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.DataFile;
using AcTools.Kn5File;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Serialization;
using LicensePlates;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using AColor = Avalonia.Media.Color;
using WColor = System.Windows.Media.Color;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s paint shop (Custom Showroom’s skin mode: LiteShowroomPaintShop.xaml and LiteShowroomTools.PaintShop.cs) for a
    /// car and skin: CM’s own rules (the car’s cm_paintshop.json, CM’s data, rules CM’s server has for the car, or guessed
    /// from the model) with the same controls, numbers, flags and labels, saved into the skin or a new one. Textures are
    /// drawn by LinuxPaintShopRenderer; without DirectX there’s no 3D car, so each changed texture is shown flat, and the
    /// result can be looked at in Custom Showroom after saving.
    /// </summary>
    public sealed class PaintShopEditor : DockPanel {
        private readonly CarObject _car;
        private CarSkinObject _skin;
        private readonly Action _close;
        private LinuxPaintShopRenderer _renderer;
        private List<PaintableItem> _items;

        private readonly TextBlock _title = new TextBlock { FontSize = 20, FontWeight = FontWeight.SemiBold };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly StackPanel _itemsPanel = new StackPanel { Spacing = 10 };
        private readonly StackPanel _personalPanel = new StackPanel { Spacing = 6 };
        private readonly ComboBox _textures = new ComboBox { MinWidth = 220 };
        private readonly CheckBox _showAlpha = new CheckBox { Content = "Alpha" };
        private readonly Image _preview = new Image { Stretch = Stretch.Uniform };
        private readonly TextBlock _previewInfo = new TextBlock { FontSize = 12 };
        private readonly CheckBox _saveAsNew = new CheckBox { Content = "Save as a new skin" };
        private readonly TextBox _newId = new TextBox { Width = 220 };
        private readonly Button _save = new Button { Content = "Save", Classes = { "accent" }, IsEnabled = false };
        private readonly Button _showroom = new Button { Content = "Custom Showroom" };
        private readonly TaskCompletionSource<bool> _loaded = new TaskCompletionSource<bool>();
        private bool _busy;

        /// <summary>Done when the rules are loaded (true) or failed (false); for the screenshot checks.</summary>
        internal Task<bool> Loaded => _loaded.Task;

        internal IReadOnlyList<PaintableItem> Items => _items;

        public PaintShopEditor(CarObject car, CarSkinObject skin, Action close) {
            _car = car;
            _skin = skin;
            _close = close;
            _title.Text = $"Paint shop: {car.DisplayName}";

            var top = new StackPanel {
                Spacing = 2,
                Children = {
                    _title,
                    Hint("CM’s paint shop: the car’s own rules, CM’s, or ones guessed from the model. Each change is drawn into the car’s "
                            + "textures, shown flat on the right (there’s no 3D view without DirectX); after saving, Custom Showroom shows the car. "
                            + "Saving into this skin puts the textures it replaces in the bin.")
                }
            };
            SetDock(top, Dock.Top);
            Children.Add(top);

            var closeButton = new Button { Content = "Close" };
            closeButton.Click += (s, e) => Close();
            _save.Click += async (s, e) => await SaveAsync();
            _showroom.Click += (s, e) => OpenShowroom();
            AutomationProperties.SetName(_newId, "New skin’s ID");
            _newId.IsEnabled = false;
            _saveAsNew.IsCheckedChanged += (s, e) => {
                _newId.IsEnabled = _saveAsNew.IsChecked == true;
                _renderer?.SetCurrentSkinActive(_saveAsNew.IsChecked != true);
                foreach (var item in _items ?? new List<PaintableItem>()) Refresh(item);
            };
            var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _saveAsNew, _newId, _save, _showroom, closeButton } };
            DockPanel.SetDock(buttons, Dock.Right);
            bottom.Children.Add(buttons);
            bottom.Children.Add(_status);
            SetDock(bottom, Dock.Bottom);
            Children.Add(bottom);

            var left = new ScrollViewer {
                Width = 560, Margin = new Thickness(0, 10, 16, 0),
                Content = new StackPanel { Spacing = 14, Children = { _personalPanel, _itemsPanel } }
            };
            SetDock(left, Dock.Left);
            Children.Add(left);

            _textures.SelectionChanged += (s, e) => ShowPreview();
            _showAlpha.IsCheckedChanged += (s, e) => ShowPreview();
            AutomationProperties.SetName(_textures, "Texture to preview");
            ToolTip.SetTip(_showAlpha, "Show the texture’s alpha channel (in car textures it often holds reflections or masks)");
            var previewTop = new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children = { new TextBlock { Text = "Texture", VerticalAlignment = VerticalAlignment.Center }, _textures, _showAlpha }
            };
            var right = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(previewTop, Dock.Top);
            DockPanel.SetDock(_previewInfo, Dock.Bottom);
            right.Children.Add(previewTop);
            right.Children.Add(_previewInfo);
            right.Children.Add(new Border {
                Margin = new Thickness(0, 8), Background = CheckerBrush(), Child = _preview, HorizontalAlignment = HorizontalAlignment.Stretch
            });
            Children.Add(right);

            _status.Text = "Loading the car’s model and paint shop rules…";
            _ = LoadAsync();
        }

        private static TextBlock Hint(string text) {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            t.Classes.Add("dim");
            return t;
        }

        private static IBrush CheckerBrush() {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(AColor.Parse("#555")), Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)) });
            group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(AColor.Parse("#777")), Geometry = new RectangleGeometry(new Rect(0, 0, 8, 8)) });
            group.Children.Add(new GeometryDrawing { Brush = new SolidColorBrush(AColor.Parse("#777")), Geometry = new RectangleGeometry(new Rect(8, 8, 8, 8)) });
            return new DrawingBrush(group) {
                TileMode = TileMode.Tile, DestinationRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute)
            };
        }

        private static AColor ToA(WColor c) => AColor.FromArgb(c.A, c.R, c.G, c.B);
        private static WColor ToW(AColor c) => WColor.FromArgb(c.A, c.R, c.G, c.B);

        #region Loading
        private async Task LoadAsync() {
            try {
                var (kn5, extra) = await Task.Run<(IKn5, List<IKn5>)>(() => {
                    var main = AcPaths.GetMainCarFilename(_car.Location, _car.AcdData, false)
                            ?? throw new InformativeException("Can’t find the car’s model");
                    var model = Kn5.FromFile(main);
                    var others = new List<IKn5>();
                    try {
                        // The driver’s textures are the car’s too (CM’s Kn5RenderableCar looks into the driver model).
                        var driver = _car.AcdData?.GetIniFile("driver3d.ini")["MODEL"].GetNonEmpty("NAME");
                        var driverFile = driver == null ? null : Path.Combine(AcRootDirectory.Instance.RequireValue, "content", "driver", driver + ".kn5");
                        if (driverFile != null && File.Exists(driverFile)) others.Add(Kn5.FromFile(driverFile));
                    } catch (Exception e) {
                        Logging.Warning(e);
                    }
                    return (model, others);
                });

                _renderer = new LinuxPaintShopRenderer(kn5, extra, _skin.Location);
                _renderer.TextureChanged += (s, name) => Dispatcher.UIThread.Post(() => OnTextureChanged(name));

                var items = await AcManager.PaintShop.PaintShop.GetPaintableItemsAsync(_car.Id, kn5, default);
                if (items == null) throw new Exception("No rules");
                await Task.Run(() => {
                    var file = Path.Combine(_skin.Location, "cm_skin.json");
                    if (!File.Exists(file)) return;
                    try {
                        var jObj = JObject.Parse(File.ReadAllText(file));
                        foreach (var pair in jObj) {
                            if (pair.Value?.Type != JTokenType.Object) continue;
                            items.FirstOrDefault(x => AcManager.PaintShop.PaintShop.NameToId(x.DisplayName, false) == pair.Key)?.Deserialize((JObject)pair.Value);
                        }
                    } catch (Exception e) {
                        Logging.Error(e);
                    }
                });

                SetItems(items);
                _newId.Text = Path.GetFileName(FileUtils.EnsureUnique(Path.Combine(_car.SkinsDirectory, "generated")));
                _status.Text = items.Count == 0
                        ? "No paint shop rules for this car (and none could be guessed from its model)."
                        : $"{items.Count} paint shop item{(items.Count == 1 ? "" : "s")}"
                                + (items.Any(x => x.Guessed) ? ", some guessed from the model" : "") + ".";
                _save.IsEnabled = items.Count > 0;
                _loaded.TrySetResult(true);
            } catch (Exception e) {
                _status.Text = "Can’t open the paint shop: " + e.Message;
                Logging.Error(e);
                _loaded.TrySetResult(false);
            }
        }

        private void SetItems(List<PaintableItem> items) {
            _items = items;
            var styles = FilesStorage.Instance.GetContentDirectories(ContentCategory.LicensePlates).ToList();
            foreach (var plate in items.OfType<LicensePlate>()) plate.SetStyles(styles);
            foreach (var item in items) {
                item.SetRenderer(_renderer);
                item.PropertyChanged += OnItemPropertyChanged;
            }

            SkinNumber = _skin.SkinNumber.As(1);
            SkinFlagCountry = SettingsHolder.Drive.PlayerNationality;
            SetSkinNumber();
            SetSkinFlag();
            SetSkinLabels();

            _itemsPanel.Children.Clear();
            foreach (var item in items) {
                var card = new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(AColor.Parse("#18FFFFFF")) };
                _cards[item] = card;
                Refresh(item);
                _itemsPanel.Children.Add(card);
            }
            BuildPersonal();
        }
        #endregion

        #region Items (CM’s data templates)
        private readonly Dictionary<PaintableItem, Border> _cards = new Dictionary<PaintableItem, Border>();

        private void Refresh(PaintableItem item) {
            if (_cards.TryGetValue(item, out var card)) card.Child = BuildCard(item);
        }

        private Control BuildCard(PaintableItem item) {
            var panel = new StackPanel { Spacing = 6 };
            var enabled = new CheckBox { Content = item.DisplayName + (item.Guessed ? " (guessed)" : ""), FontWeight = FontWeight.SemiBold };
            enabled.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(PaintableItem.Enabled)) { Source = item, Mode = BindingMode.TwoWay });
            panel.Children.Add(enabled);

            switch (item) {
                case LicensePlate plate:
                    panel.Children.Add(Check("Simplify in preview (normal map)", plate, nameof(LicensePlate.PreviewMode)));
                    panel.Children.Add(Check("Save compressed (DXT5)", plate, nameof(LicensePlate.SaveCompressed)));
                    panel.Children.Add(Labelled("Style", Combo(plate.Styles, () => plate.SelectedStyleEntry, v => plate.SelectedStyleEntry = (FilesStorage.ContentEntry)v,
                            x => ((FilesStorage.ContentEntry)x).Name)));
                    foreach (var input in plate.InputParams) panel.Children.Add(PlateInput(input));
                    break;
                case CarPaint paint:
                    if (paint.HasColorReplacements) {
                        panel.Children.Add(Combo(paint.ColorReplacements.Cast<object>().ToList(), () => paint.ColorReplacementValue,
                                v => paint.ColorReplacementValue = (KeyValuePair<string, CarPaintReplacementSource>)v,
                                x => ((KeyValuePair<string, CarPaintReplacementSource>)x).Key));
                    }
                    if (paint.ColorAllowed) {
                        panel.Children.Add(Color("Colour", () => paint.Color, v => paint.Color = v, paint, nameof(CarPaint.Color)));
                    }
                    if (paint.FlakesAllowed) {
                        panel.Children.Add(Percentage("Flakes", paint, nameof(CarPaint.Flakes)));
                    }
                    if (paint.PatternTexture != null) {
                        panel.Children.Add(Check("Specify pattern (txDiffuse)", paint, nameof(TexturePattern.PatternEnabled)));
                        AddPattern(panel, paint, true);
                    }
                    if (paint is ComplexCarPaint complex) {
                        panel.Children.Add(Check("Change reflection, gloss and specular", complex, nameof(ComplexCarPaint.ComplexMode)));
                        if (complex.ComplexMode) {
                            panel.Children.Add(Percentage("Reflection", complex, nameof(ComplexCarPaint.Reflection)));
                            panel.Children.Add(Percentage("Gloss", complex, nameof(ComplexCarPaint.Gloss)));
                            panel.Children.Add(Percentage("Specular", complex, nameof(ComplexCarPaint.Specular)));
                        }
                    }
                    break;
                case TexturePattern pattern:
                    AddPattern(panel, pattern, false);
                    break;
                case TintedWindows tinted:
                    if (!tinted.FixedColor) AddColors(panel, tinted.Colors);
                    panel.Children.Add(Percentage("Transparency", tinted, nameof(TintedWindows.Transparency)));
                    break;
                case ColoredItem colored:
                    AddColors(panel, colored.Colors);
                    break;
                case Replacement replacement:
                    panel.Children.Add(Combo(replacement.Replacements.Cast<object>().ToList(), () => replacement.Value,
                            v => replacement.Value = (KeyValuePair<string, AcTools.Render.Kn5SpecificForward.PaintShopSource>)v,
                            x => ((KeyValuePair<string, AcTools.Render.Kn5SpecificForward.PaintShopSource>)x).Key));
                    break;
                case MultiReplacement multi:
                    panel.Children.Add(Combo(multi.Replacements.Cast<object>().ToList(), () => multi.Value,
                            v => multi.Value = (KeyValuePair<string, Dictionary<AcTools.Render.Kn5SpecificForward.PaintShopDestination, AcTools.Render.Kn5SpecificForward.PaintShopSource>>)v,
                            x => ((KeyValuePair<string, Dictionary<AcTools.Render.Kn5SpecificForward.PaintShopDestination, AcTools.Render.Kn5SpecificForward.PaintShopSource>>)x).Key));
                    break;
            }
            return panel;
        }

        private void AddPattern(StackPanel panel, TexturePattern item, bool dependsOnEnabled) {
            var body = new StackPanel { Spacing = 6 };
            if (dependsOnEnabled) {
                body.Bind(IsEnabledProperty, new Binding(nameof(TexturePattern.PatternEnabled)) { Source = item });
            }
            if (item.Patterns.Count > 1) {
                body.Children.Add(Combo(item.Patterns.Cast<object>().ToList(), () => item.CurrentPattern, v => item.CurrentPattern = (CarPaintPattern)v,
                        x => ((CarPaintPattern)x).DisplayName));
            }
            var current = item.CurrentPattern;
            if (current != null) {
                if (current.Colors.Colors.Length > 0) AddColors(body, current.Colors);
                foreach (var decal in current.DecalsWithCandidates) {
                    body.Children.Add(Combo(decal.Candidates.Cast<object>().ToList(), () => decal.Selected,
                            v => decal.Selected = (KeyValuePair<string, AcTools.Render.Kn5SpecificForward.PaintShopSource>)v,
                            x => ((KeyValuePair<string, AcTools.Render.Kn5SpecificForward.PaintShopSource>)x).Key));
                }
            }
            panel.Children.Add(body);
        }

        private void AddColors(StackPanel panel, CarPaintColors colors) {
            foreach (var color in colors.Colors) {
                var name = string.IsNullOrWhiteSpace(color.DisplayName) ? "Colour" : color.DisplayName;
                if (color.AllowedValues == null) {
                    panel.Children.Add(Color(name, () => color.Value, v => color.Value = v, color, nameof(CarPaintColor.Value)));
                } else {
                    panel.Children.Add(Labelled(name, Combo(color.AllowedValues.Cast<object>().ToList(), () => color.ValuePair,
                            v => color.ValuePair = (KeyValuePair<string, WColor>)v, x => ((KeyValuePair<string, WColor>)x).Key)));
                }
            }
        }

        private static Control Labelled(string caption, Control control) {
            var label = new TextBlock { Text = caption, Width = 110, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(control, caption);
            var dock = new DockPanel();
            DockPanel.SetDock(label, Dock.Left);
            dock.Children.Add(label);
            dock.Children.Add(control);
            return dock;
        }

        private static CheckBox Check(string caption, object source, string property) {
            var check = new CheckBox { Content = caption };
            check.Bind(ToggleButton.IsCheckedProperty, new Binding(property) { Source = source, Mode = BindingMode.TwoWay });
            return check;
        }

        private static ComboBox Combo(IList items, Func<object> get, Action<object> set, Func<object, string> name) {
            var combo = new ComboBox {
                ItemsSource = items, HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<object>((x, _) => new TextBlock { Text = x == null ? "—" : name(x) })
            };
            var current = get();
            combo.SelectedItem = items?.Cast<object>().FirstOrDefault(x => Equals(x, current));
            combo.SelectionChanged += (s, e) => {
                if (combo.SelectedItem != null && !Equals(combo.SelectedItem, get())) set(combo.SelectedItem);
            };
            return combo;
        }

        private static Control Color(string caption, Func<WColor> get, Action<WColor> set, INotifyPropertyChanged source, string property) {
            ColorRow row = null;
            row = new ColorRow(caption, () => set(ToW(row.Color)));
            row.SetQuietly(ToA(get()));
            source.PropertyChanged += (s, e) => {
                if (e.PropertyName == property) row.SetQuietly(ToA(get()));
            };
            return row;
        }

        private static Control Percentage(string caption, object source, string property) {
            var slider = new Slider { Minimum = 0, Maximum = 1, SmallChange = 0.01, LargeChange = 0.1 };
            slider.Bind(RangeBase.ValueProperty, new Binding(property) { Source = source, Mode = BindingMode.TwoWay });
            var value = new TextBlock { Width = 44, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            value.Bind(TextBlock.TextProperty, new Binding(property) { Source = source, StringFormat = "{0:P0}" });
            var dock = new DockPanel();
            var label = new TextBlock { Text = caption, Width = 110, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(label, Dock.Left);
            DockPanel.SetDock(value, Dock.Right);
            dock.Children.Add(label);
            dock.Children.Add(value);
            dock.Children.Add(slider);
            AutomationProperties.SetName(slider, caption);
            return dock;
        }

        private static Control PlateInput(PlateValueBase input) {
            switch (input) {
                case InputSelectValue select:
                    var combo = new ComboBox { ItemsSource = new[] { "(random)" }.Concat(select.Values).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
                    combo.SelectedItem = select.Value ?? "(random)";
                    combo.SelectionChanged += (s, e) => select.Value = combo.SelectedItem as string == "(random)" ? null : combo.SelectedItem as string;
                    return Labelled(select.Name, combo);
                case InputNumberValue number:
                    var box = new NumericUpDown { Minimum = number.From, Maximum = number.To, Increment = 1, FormatString = "0", Value = (decimal?)number.NumberValue };
                    box.ValueChanged += (s, e) => {
                        if (e.NewValue.HasValue) number.NumberValue = (double)e.NewValue.Value;
                    };
                    return Labelled(number.Name, box);
                default:
                    var text = new TextBox { Text = input.Value, PlaceholderText = input.DefaultValue ?? "(random)" };
                    text.Bind(TextBox.TextProperty, new Binding(nameof(PlateValueBase.Value)) { Source = input, Mode = BindingMode.TwoWay });
                    return Labelled(input.Name, text);
            }
        }

        /// <summary>CM’s OnSkinItemPropertyChanged(): personal values follow items; turning an item on turns off others that
        /// replace the same textures.</summary>
        private void OnItemPropertyChanged(object sender, PropertyChangedEventArgs e) {
            switch (e.PropertyName) {
                case nameof(IPaintablePersonalItem.IsNumberActive):
                    SetSkinNumber();
                    BuildPersonal();
                    break;
                case nameof(IPaintablePersonalItem.IsFlagActive):
                    SetSkinFlag();
                    BuildPersonal();
                    break;
                case nameof(IPaintablePersonalItem.ActiveLabels):
                    SetSkinLabels();
                    BuildPersonal();
                    break;
                case nameof(PaintableItem.Enabled):
                    if (sender is IPaintablePersonalItem) {
                        SetSkinNumber();
                        SetSkinFlag();
                        SetSkinLabels();
                        BuildPersonal();
                    }
                    var item = (PaintableItem)sender;
                    if (!item.Enabled) break;
                    foreach (var next in _items) {
                        if (!ReferenceEquals(next, item) && next.Enabled && item.GetAffectedTextures().Any(next.GetAffectedTextures().Contains)) {
                            next.Enabled = false;
                        }
                    }
                    break;
                case nameof(TexturePattern.CurrentPattern):
                case nameof(ComplexCarPaint.ComplexMode):
                case nameof(LicensePlate.SelectedStyleEntry):
                case nameof(LicensePlate.Styles):
                case nameof(CarPaint.ColorReplacementValue):
                    Refresh((PaintableItem)sender);
                    break;
            }
        }
        #endregion

        #region Numbers, flags and labels (CM’s skin values)
        private bool _hasNumbers, _hasFlags;
        private int _skinNumber;
        private string _skinFlagCountry, _skinFlag;
        private List<(string Key, string Name)> _labelKeys = new List<(string, string)>();
        private readonly Dictionary<string, string> _labelValues = new Dictionary<string, string>();

        internal int SkinNumber {
            get => _skinNumber;
            set {
                _skinNumber = value;
                SetSkinNumber();
            }
        }

        internal string SkinFlagCountry {
            get => _skinFlagCountry;
            set {
                _skinFlagCountry = value;
                _skinFlag = string.IsNullOrWhiteSpace(value) ? null : AcStringValues.GetCountryId(value);
                SetSkinFlag();
            }
        }

        private void SetSkinNumber() {
            var any = false;
            foreach (var item in (_items ?? new List<PaintableItem>()).Where(x => x.Enabled).OfType<IPaintablePersonalItem>()) {
                item.Number = _skinNumber;
                any |= item.IsNumberActive;
            }
            _hasNumbers = any;
        }

        private void SetSkinFlag() {
            var any = false;
            var file = _skinFlag == null ? null : FilesStorage.Instance.GetContentFile("Country Flags (Large)", $"{_skinFlag}.png");
            var filename = file?.Exists == true ? file.Filename : null;
            foreach (var item in (_items ?? new List<PaintableItem>()).Where(x => x.Enabled).OfType<IPaintablePersonalItem>()) {
                item.FlagTexture = filename;
                any |= item.IsFlagActive;
            }
            _hasFlags = any;
        }

        private static string DriverNameToLabel(string name) {
            var p = (name ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return p.Length == 2 ? $"{p[0][0]}. {p[1]}".ToUpper() : (name ?? "").ToUpper();
        }

        private void SetSkinLabels() {
            var list = new List<(string, string)>();
            foreach (var item in (_items ?? new List<PaintableItem>()).Where(x => x.Enabled).OfType<IPaintablePersonalItem>()) {
                var v = item.ActiveLabels;
                if (v == null) continue;
                foreach (var u in v) {
                    if (list.Any(x => x.Item1 == u)) continue;
                    list.Add((u, AcStringValues.NameFromId(u)));
                    if (!_labelValues.ContainsKey(u)) {
                        _labelValues[u] = u == "pilot" ? DriverNameToLabel(SettingsHolder.Drive.PlayerName) : null;
                    }
                }
            }
            _labelKeys = list;
            ApplyLabels();
        }

        private void ApplyLabels() {
            foreach (var item in (_items ?? new List<PaintableItem>()).OfType<IPaintablePersonalItem>()) {
                item.Labels = new Dictionary<string, string>(_labelValues);
            }
        }

        /// <summary>Shows number, flag and labels again after they were set from code (the screenshot checks).</summary>
        internal void RefreshPersonal() => BuildPersonal();

        private void BuildPersonal() {
            _personalPanel.Children.Clear();
            if (_hasNumbers) {
                var number = new NumericUpDown { Minimum = 0, Maximum = 9999, Increment = 1, FormatString = "0", Value = _skinNumber, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
                number.ValueChanged += (s, e) => {
                    if (e.NewValue.HasValue) SkinNumber = (int)e.NewValue.Value;
                };
                _personalPanel.Children.Add(Labelled("Number", number));
            }
            if (_hasFlags) {
                var countries = DataProvider.Instance.KunosIdsCountries.Distinct().OrderBy(x => x).ToList();
                var combo = new ComboBox { ItemsSource = countries, SelectedItem = countries.FirstOrDefault(x => x == _skinFlagCountry), HorizontalAlignment = HorizontalAlignment.Stretch };
                combo.SelectionChanged += (s, e) => {
                    if (combo.SelectedItem is string c) SkinFlagCountry = c;
                };
                _personalPanel.Children.Add(Labelled("Flag", combo));
            }
            foreach (var (key, name) in _labelKeys) {
                var box = new TextBox { Text = _labelValues.GetValueOrDefault(key) };
                box.LostFocus += (s, e) => {
                    _labelValues[key] = box.Text;
                    ApplyLabels();
                };
                box.KeyDown += (s, e) => {
                    if (e.Key != global::Avalonia.Input.Key.Enter) return;
                    _labelValues[key] = box.Text;
                    ApplyLabels();
                };
                _personalPanel.Children.Add(Labelled(name, box));
            }
            if (_personalPanel.Children.Count > 0) {
                _personalPanel.Children.Insert(0, new TextBlock { Text = "This skin", FontWeight = FontWeight.SemiBold });
            }
        }
        #endregion

        #region Preview
        private void OnTextureChanged(string name) {
            var names = _renderer.GetOverriddenTextures();
            var selected = _textures.SelectedItem as string;
            _textures.ItemsSource = names;
            _textures.SelectedItem = names.Contains(name) && (selected == null || selected == name || !names.Contains(selected)) ? name
                    : names.Contains(selected) ? selected : names.FirstOrDefault();
            if (Equals(_textures.SelectedItem, selected)) ShowPreview();
        }

        internal void SelectTexture(string name) => _textures.SelectedItem = name;

        private void ShowPreview() {
            var name = _textures.SelectedItem as string;
            var image = name == null ? null : _renderer?.GetOverride(name);
            if (image == null) {
                _preview.Source = null;
                _previewInfo.Text = name == null ? "Nothing changed yet." : $"{name}: not changed now.";
                return;
            }
            using (var magick = image.ToMagick(false)) {
                if (_showAlpha.IsChecked != true) magick.HasAlpha = false;
                using (var stream = new MemoryStream(magick.ToByteArray(ImageMagick.MagickFormat.Png))) {
                    _preview.Source = new Bitmap(stream);
                }
            }
            _previewInfo.Text = $"{name}: preview {image.Width}×{image.Height} (saving renders at full size)";
        }
        #endregion

        #region Saving (CM’s SkinSaveAsync)
        private string GetIdError(string id) {
            if (string.IsNullOrWhiteSpace(id)) return "Type an ID for the new skin";
            if (Path.GetInvalidFileNameChars().Any(x => id.IndexOf(x) != -1) || Regex.IsMatch(id, @"[^\.\w-]")) {
                return "Please, use only letters, digits, underscores, hyphens or dots";
            }
            if (FileUtils.Exists(Path.Combine(_car.SkinsDirectory, id))) return "Place is taken";
            return null;
        }

        internal void SetSaveAsNew(bool value, string id = null) {
            _saveAsNew.IsChecked = value;
            if (id != null) _newId.Text = id;
        }

        internal async Task SaveAsync() {
            if (_busy || _items == null || _renderer == null) return;
            var saveAsNew = _saveAsNew.IsChecked == true;
            var id = _newId.Text?.Trim();
            if (saveAsNew) {
                var error = GetIdError(id);
                if (error != null) {
                    _status.Text = error + ".";
                    return;
                }
            }

            _busy = true;
            _save.IsEnabled = false;
            try {
                var skin = saveAsNew ? (CarSkinObject)_car.SkinsManager.AddNew(id) : _skin;
                if (skin == null) throw new Exception("Can’t find skin");

                var textures = _items.SelectMany(x => x.GetAffectedTextures()).Concat(_renderer.GetOverriddenTextures())
                                     .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                _renderer.BeginSave(textures);
                try {
                    if (!saveAsNew) {
                        var replaced = textures.Select(x => Path.Combine(skin.Location, x)).Where(File.Exists).ToArray();
                        if (replaced.Length > 0) FileUtils.Recycle(replaced);
                    }

                    var jObj = new JObject();
                    for (var i = 0; i < _items.Count; i++) {
                        var item = _items[i];
                        _status.Text = $"Saving {item.DisplayName}… ({i + 1}/{_items.Count})";
                        try {
                            jObj[AcManager.PaintShop.PaintShop.NameToId(item.DisplayName, false)] = item.Serialize();
                            await item.SaveAsync(skin.Location, default);
                        } catch (NotImplementedException) { }
                    }

                    if (_hasNumbers) {
                        skin.SkinNumber = _skinNumber.ToInvariantString();
                        await skin.SaveAsync();
                    }

                    if (saveAsNew) {
                        _status.Text = "Making the livery icon…";
                        SaveLivery(skin);
                    }

                    File.WriteAllText(Path.Combine(skin.Location, "cm_skin.json"), jObj.ToString(Formatting.Indented));
                } finally {
                    _renderer.EndSave();
                }

                CachedImage.Forget(_car.Location);
                if (saveAsNew) {
                    _skin = skin;
                    _renderer.SkinDirectory = skin.Location;
                    _saveAsNew.IsChecked = false;
                    _newId.Text = Path.GetFileName(FileUtils.EnsureUnique(Path.Combine(_car.SkinsDirectory, "generated")));
                }

                if (PreviewUpdater.WhyUnavailable() == null) {
                    _status.Text = "Saved. Shooting a new preview…";
                    try {
                        var before = File.Exists(skin.PreviewImage) ? File.GetLastWriteTimeUtc(skin.PreviewImage) : DateTime.MinValue;
                        await LinuxRenderBatchActions.BatchAction_UpdateSkinPreviews.Instance.ApplyAsync(new List<object> { new AcManager.Tools.AcManagersNew.AcItemWrapper(skin) }, null, default);
                        var updated = File.Exists(skin.PreviewImage) && File.GetLastWriteTimeUtc(skin.PreviewImage) != before;
                        _status.Text = updated ? $"Saved into “{skin.DisplayName}”, with a new preview."
                                : $"Saved into “{skin.DisplayName}”; the previews tool didn’t make a new preview (see the log).";
                    } catch (Exception e) {
                        _status.Text = $"Saved into “{skin.DisplayName}”; the preview wasn’t updated: {e.Message}";
                    }
                } else {
                    _status.Text = $"Saved into “{skin.DisplayName}”.";
                }
            } catch (Exception e) {
                _status.Text = "Can’t save: " + e.Message;
                Logging.Error(e);
            } finally {
                _busy = false;
                _save.IsEnabled = true;
            }
        }

        /// <summary>CM makes a livery icon for a new skin from the paint’s colours and the rules’ livery style.</summary>
        private void SaveLivery(CarSkinObject skin) {
            var carPaint = _items.OfType<CarPaint>().FirstOrDefault(x => x.Enabled);
            if (carPaint == null) return;
            var liveryStyle = (carPaint.PatternEnabled ? carPaint.CurrentPattern?.LiveryStyle : null) ?? carPaint.LiveryStyle;
            if (liveryStyle == null) return;

            var colors = new Dictionary<int, WColor>(3);
            foreach (var item in _items.Where(x => x.Enabled).OrderBy(x => x.LiveryPriority)) {
                foreach (var pair in item.LiveryColors) colors[pair.Key] = pair.Value;
            }
            if (carPaint.LiveryColorId.HasValue) colors[carPaint.LiveryColorId.Value] = carPaint.Color;
            var patternColors = carPaint.CurrentPattern?.LiveryColors;
            if (patternColors != null) {
                foreach (var pair in patternColors) colors[pair.Key] = pair.Value;
            }

            var styles = LiveryResource.List("Styles");
            var shapes = LiveryResource.List("Shapes");
            var numbers = LiveryResource.List("Numbers", true);
            var style = styles.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>("__LiveryIconEditor.style")) ?? styles.FirstOrDefault();
            if (style == null) return;
            var shape = shapes.FirstOrDefault(x => x.Id == liveryStyle) ?? shapes.FirstOrDefault(x => x.DisplayName == liveryStyle)
                    ?? (shapes.Count > 0 ? shapes[new Random().Next(shapes.Count)] : null);
            var noNumber = string.IsNullOrWhiteSpace(skin.SkinNumber) || skin.SkinNumber == "0" || skin.SkinNumberFromId;
            var values = new LiveryValues {
                Color = ToA(colors.GetValueOrDefault(0, System.Windows.Media.Colors.White)),
                SecondaryColor = ToA(colors.GetValueOrDefault(1, System.Windows.Media.Colors.White)),
                TertiaryColor = ToA(colors.GetValueOrDefault(2, System.Windows.Media.Colors.White)),
                TextColor = Colors.White, Shape = shape,
                Numbers = noNumber ? numbers.FirstOrDefault() : numbers.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>("__LiveryIconEditor.numbers")) ?? numbers.FirstOrDefault(),
                Value = string.IsNullOrWhiteSpace(skin.SkinNumber) ? "0" : skin.SkinNumber
            };
            var png = LiveryIcons.Render(style, values);
            if (png != null) LiveryIcons.Save(skin, png);
        }

        private void OpenShowroom() {
            var why = AcManager.Avalonia.Platform.CustomShowroom.WhyUnavailable();
            if (why != null) {
                _status.Text = why;
                return;
            }
            try {
                AcManager.Avalonia.Platform.CustomShowroom.Start(_car.Location);
                _status.Text = "Custom Showroom is starting (it shows saved skins, not unsaved changes).";
            } catch (Exception e) {
                _status.Text = "Can’t start Custom Showroom: " + e.Message;
            }
        }

        internal void Close() {
            if (_items != null) {
                foreach (var item in _items) {
                    item.PropertyChanged -= OnItemPropertyChanged;
                    try {
                        item.Dispose();
                    } catch (PlatformNotSupportedException) {
                        // CM’s LicensePlate ends its thread with Thread.Abort(), which .NET doesn’t have; the thread was told
                        // to stop just before, and does.
                    }
                    item.SetRenderer(null);
                }
            }
            _close();
        }
        #endregion
    }
}
