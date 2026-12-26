using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Avalonia.Platform;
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
    /// CM’s “Update map” and “Update outline” for a layout: render a new map (from the AI lane or the road meshes of the
    /// model) and an outline from it (rotation, scale, offset, width), look at both, then save either. Rendering runs CM’s
    /// renderers through Proton (TrackMapTool); nothing in the track changes until Save.
    /// </summary>
    public sealed class TrackMapEditor : DockPanel {
        private readonly TrackObjectBase _track;
        private readonly Action _saved;
        private readonly string _work = TrackMaps.CreateWorkFolder();
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();

        private readonly RadioButton _fromAi = new RadioButton { Content = "AI lane", GroupName = "MapSource" };
        private readonly RadioButton _fromModel = new RadioButton { Content = "Track model (road meshes)", GroupName = "MapSource" };
        private readonly NumericUpDown _laneWidth = new NumericUpDown { Minimum = 1, Maximum = 60, Increment = 1, Value = 10, FormatString = "0.#", Width = 140 };
        private readonly TextBox _filter = new TextBox { Width = 260 };
        private readonly Image _mapPreview = new Image { Stretch = Stretch.Uniform, MaxHeight = 360 };
        private readonly Image _outlinePreview = new Image { Stretch = Stretch.Uniform, Width = 365 * 1.4, Height = 192 * 1.4 };
        private readonly Slider _rotation = Slider(0, 360, 0, 5), _scale = Slider(0.2, 1.6, 0.82, 0.02),
                _offsetX = Slider(-0.6, 0.6, 0, 0.01), _offsetY = Slider(-0.6, 0.6, 0, 0.01), _width = Slider(0, 2, 0.5, 0.05);
        private readonly TextBlock _mapCaption = Dim(""), _outlineCaption = Dim(""), _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly Button _renderMap = new Button { Content = "Render map" }, _saveMap = new Button { Content = "Save map", IsEnabled = false },
                _renderOutline = new Button { Content = "Render outline" }, _saveOutline = new Button { Content = "Save outline", IsEnabled = false };
        private bool _newMap, _busy;

        public TrackMapEditor(TrackObjectBase track, Action close, Action saved) {
            _track = track;
            _saved = saved;
            _filter.Text = TrackMaps.GetDefaultFilter(track);
            var hasAi = TrackMaps.HasAiLane(track);
            var hasModel = TrackMaps.GetModel(track) != null;
            _fromAi.IsEnabled = hasAi;
            _fromModel.IsEnabled = hasModel;
            (hasAi ? _fromAi : _fromModel).IsChecked = true;
            AutomationProperties.SetName(_laneWidth, "AI lane width, metres");
            AutomationProperties.SetName(_filter, "Road mesh names (regular expression)");
            AutomationProperties.SetName(_mapPreview, "Map preview");
            AutomationProperties.SetName(_outlinePreview, "Outline preview");
            AutomationProperties.SetName(_rotation, "Outline rotation, degrees");
            AutomationProperties.SetName(_scale, "Outline scale");
            AutomationProperties.SetName(_offsetX, "Outline horizontal offset");
            AutomationProperties.SetName(_offsetY, "Outline vertical offset");
            AutomationProperties.SetName(_width, "Outline extra line width");

            var top = new StackPanel {
                Children = {
                    new TextBlock { Text = "Map and outline: " + track.LayoutName, FontSize = 20, FontWeight = FontWeight.SemiBold },
                    Hint("Renders with CM’s own renderer (through Proton; each render takes a few seconds). Nothing in the track "
                            + "changes until you save; the files it replaces go to the bin.")
                }
            };
            SetDock(top, Dock.Top);
            Children.Add(top);

            var close2 = new Button { Content = "Close" };
            close2.Click += (s, e) => {
                _cancellation.Cancel();
                close();
                Cleanup();
            };
            var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            SetDock(close2, Dock.Right);
            bottom.Children.Add(close2);
            bottom.Children.Add(_status);
            SetDock(bottom, Dock.Bottom);
            Children.Add(bottom);

            // Map: source, its settings, preview, save.
            var aiRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _fromAi, Dim("width, m"), _laneWidth } };
            var modelRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _fromModel, _filter } };
            ToolTip.SetTip(_filter, "Which meshes are road, by name (regular expression). It starts from the track’s surfaces "
                    + "marked as valid track, as in CM");
            var mapButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _renderMap, _saveMap } };
            _renderMap.Click += async (s, e) => await RenderMapAsync();
            _saveMap.Click += (s, e) => Save(true);
            var mapColumn = new StackPanel {
                Spacing = 8, MinWidth = 420,
                Children = {
                    Heading("Map (map.png)"), aiRow, modelRow, mapButtons, _mapCaption,
                    new Border { Background = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30)), Padding = new Thickness(8), Child = _mapPreview }
                }
            };

            // Outline: from the new map once there is one, else the track’s own.
            var outlineButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _renderOutline, _saveOutline } };
            _renderOutline.Click += async (s, e) => await RenderOutlineAsync();
            _saveOutline.Click += (s, e) => Save(false);
            var outlineColumn = new StackPanel {
                Spacing = 6, MinWidth = 420,
                Children = {
                    Heading("Outline (ui/outline.png)"),
                    SliderRow("Rotation", _rotation, "0"), SliderRow("Scale", _scale, "0.00"), SliderRow("Offset X", _offsetX, "0.00"),
                    SliderRow("Offset Y", _offsetY, "0.00"), SliderRow("Line width", _width, "0.00"),
                    outlineButtons, _outlineCaption,
                    new Border { Background = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)), Padding = new Thickness(8), Child = _outlinePreview,
                            HorizontalAlignment = HorizontalAlignment.Left }
                }
            };

            var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,*") };
            Grid.SetColumn(outlineColumn, 2);
            columns.Children.Add(mapColumn);
            columns.Children.Add(outlineColumn);
            Children.Add(new ScrollViewer { Content = columns });

            Show(_mapPreview, track.MapImage, _mapCaption, "Current map");
            Show(_outlinePreview, track.OutlineImage, _outlineCaption, "Current outline");
            var why = TrackMaps.WhyUnavailable();
            if (why != null) {
                _status.Text = why;
                _renderMap.IsEnabled = _renderOutline.IsEnabled = false;
            } else if (!hasAi && !hasModel) {
                _status.Text = "This layout has neither an AI lane nor a model to make a map from.";
                _renderMap.IsEnabled = false;
            }
        }

        internal Task RenderMapAsync() => RunAsync("Rendering the map…", async () => {
            await TrackMaps.RenderMapAsync(_track, _fromAi.IsChecked == true ? TrackMapSource.AiLane : TrackMapSource.Model,
                    _laneWidth.Value is decimal w ? (double)w : 10d, _filter.Text, _work, _cancellation.Token);
            _newMap = true;
            Show(_mapPreview, Path.Combine(_work, "map.png"), _mapCaption, "New map (not saved)");
            _saveMap.IsEnabled = true;
            return "Map rendered. Render the outline to make one from it.";
        });

        internal Task RenderOutlineAsync() => RunAsync("Rendering the outline…", async () => {
            var map = _newMap ? Path.Combine(_work, "map.png") : _track.MapImage;
            if (!File.Exists(map)) throw new InvalidOperationException("There’s no map to make an outline from: render one first.");
            await TrackMaps.RenderOutlineAsync(map, new TrackMaps.OutlineOptions {
                Rotation = _rotation.Value, Scale = _scale.Value, OffsetX = _offsetX.Value, OffsetY = _offsetY.Value, ExtraWidth = _width.Value
            }, _work, _cancellation.Token);
            Show(_outlinePreview, Path.Combine(_work, "outline.png"), _outlineCaption,
                    "New outline (not saved), from the " + (_newMap ? "new map" : "current map"));
            _saveOutline.IsEnabled = true;
            return "Outline rendered.";
        });

        internal void SetOutline(double rotation) => _rotation.Value = rotation;

        internal void SaveBoth() {
            if (_saveMap.IsEnabled) Save(true);
            if (_saveOutline.IsEnabled) Save(false);
        }

        private async Task RunAsync(string message, Func<Task<string>> action) {
            if (_busy) return;
            _busy = true;
            _renderMap.IsEnabled = _renderOutline.IsEnabled = false;
            _status.Text = message;
            try {
                _status.Text = await action();
            } catch (OperationCanceledException) {
                _status.Text = "";
            } catch (Exception e) {
                _status.Text = e.Message.Split('\n')[0];
                NonfatalError.Notify("Can’t render", e);
            } finally {
                _busy = false;
                _renderMap.IsEnabled = TrackMaps.HasAiLane(_track) || TrackMaps.GetModel(_track) != null;
                _renderOutline.IsEnabled = true;
            }
        }

        private void Save(bool map) {
            try {
                if (map) {
                    TrackMaps.SaveMap(_track, _work);
                    _saveMap.IsEnabled = false;
                    _mapCaption.Text = "Saved; the old map went to the bin";
                } else {
                    TrackMaps.SaveOutline(_track, _work);
                    _saveOutline.IsEnabled = false;
                    _outlineCaption.Text = "Saved; the old outline went to the bin";
                }
                _saved?.Invoke();
            } catch (Exception e) {
                NonfatalError.Notify(map ? "Can’t save the map" : "Can’t save the outline", e);
            }
        }

        private void Cleanup() {
            try {
                Directory.Delete(_work, true);
            } catch (Exception) {
                // Temporary folder.
            }
        }

        private static void Show(Image image, string file, TextBlock caption, string label) {
            if (!File.Exists(file)) {
                image.Source = null;
                caption.Text = label + ": none";
                return;
            }
            // Read into memory: the files are replaced while the editor is open.
            using (var stream = new MemoryStream(File.ReadAllBytes(file))) {
                var bitmap = new Bitmap(stream);
                image.Source = bitmap;
                caption.Text = $"{label}: {bitmap.PixelSize.Width}×{bitmap.PixelSize.Height}";
            }
        }

        private static Slider Slider(double min, double max, double value, double step) => new Slider {
            Minimum = min, Maximum = max, Value = value, SmallChange = step, LargeChange = step * 5, TickFrequency = step,
            IsSnapToTickEnabled = true, Width = 240
        };

        private static Control SliderRow(string caption, Slider slider, string format) {
            var value = new TextBlock { Width = 50, VerticalAlignment = VerticalAlignment.Center };
            void Update() => value.Text = slider.Value.ToString(format);
            slider.PropertyChanged += (s, e) => {
                if (e.Property == global::Avalonia.Controls.Primitives.RangeBase.ValueProperty) Update();
            };
            Update();
            return new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new TextBlock { Text = caption, Width = 80, VerticalAlignment = VerticalAlignment.Center }, slider, value }
            };
        }

        private static TextBlock Heading(string text) => new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) };

        private static TextBlock Dim(string text) {
            var block = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            block.Classes.Add("dim");
            return block;
        }

        private static TextBlock Hint(string text) {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 10) };
            block.Classes.Add("dim");
            return block;
        }
    }
}
