using System;
using System.Globalization;
using System.Linq;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Helpers;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Edits a saved setup’s values (CM’s setup page): tabs of the car’s setup items with sliders, gear ratios as lists
    /// with the top speed they give, tyres, reset to the car’s default. Save writes the setup file; Cancel drops the edits.
    /// </summary>
    public sealed class CarSetupEditor : DockPanel {
        private readonly CarSetupEditorModel _model;
        private readonly Action _close;

        public CarSetupEditor(CarObject car, CarSetupObject setup, Action close) {
            _model = new CarSetupEditorModel(car, setup);
            _close = close;
            DetachedFromVisualTree += (s, e) => _model.Dispose();
            Width = 780;
            MinHeight = 420;

            var title = new TextBlock {
                Text = $"Setup: {setup.DisplayName}", FontSize = 20, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis
            };
            var where = new TextBlock {
                Text = $"{car.DisplayName} · {(setup.TrackId == null ? "any track (generic)" : setup.Track?.MainTrackObject.Name ?? setup.TrackId)}",
                FontSize = 12, Margin = new Thickness(0, 2, 0, 10)
            };
            where.Classes.Add("dim");
            var top = new StackPanel { Children = { title, where } };

            // Name and track: applied on Save (CM renames or moves the file then), so Cancel has nothing to undo.
            _name = new TextBox { Text = setup.Name, Width = 260 };
            AutomationProperties.SetName(_name, "Setup name");
            var tracks = new System.Collections.Generic.List<TrackChoice> { new TrackChoice(null, "Any track (generic)") };
            tracks.AddRange(AcManager.Tools.Managers.TracksManager.Instance.Loaded
                    .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .Select(x => new TrackChoice(x.Id, x.DisplayName)));
            if (setup.TrackId != null && tracks.All(x => x.Id != setup.TrackId)) tracks.Add(new TrackChoice(setup.TrackId, setup.TrackId + " (not installed)"));
            _track = new ComboBox {
                ItemsSource = tracks, SelectedItem = tracks.First(x => x.Id == setup.TrackId), Width = 260,
                ItemTemplate = new FuncDataTemplate<TrackChoice>((x, _) => new TextBlock { Text = x?.Name })
            };
            AutomationProperties.SetName(_track, "Track");
            top.Children.Add(new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 0, 8),
                Children = {
                    new TextBlock { Text = "Name", VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } }, _name,
                    new TextBlock { Text = "Track", VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" }, Margin = new Thickness(10, 0, 0, 0) }, _track
                }
            });

            if (_model.Tyres.Count > 0) {
                var tyres = new ComboBox {
                    ItemsSource = _model.Tyres, SelectedItem = _model.SelectedTyres, MinWidth = 200,
                    ItemTemplate = new FuncDataTemplate<SettingEntry>((x, _) => new TextBlock { Text = x?.DisplayName })
                };
                AutomationProperties.SetName(tyres, "Tyres");
                tyres.SelectionChanged += (s, e) => _model.SelectedTyres = tyres.SelectedItem as SettingEntry;
                top.Children.Add(new StackPanel {
                    Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 0, 0, 8),
                    Children = { new TextBlock { Text = "Tyres", VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } }, tyres }
                });
            }
            SetDock(top, Dock.Top);
            Children.Add(top);

            var save = new Button { Content = "Save", IsEnabled = _model.Problem == null };
            save.Classes.Add("accent");
            save.Click += async (s, e) => {
                try {
                    ApplyNameAndTrack();
                    await _model.SaveAsync();
                    _close();
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t save the setup", ex);
                }
            };
            var cancel = new Button { Content = "Cancel" };
            cancel.Click += (s, e) => Cancel();
            var buttons = new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0), Children = { cancel, save }
            };
            SetDock(buttons, Dock.Bottom);
            Children.Add(buttons);

            if (_model.Problem != null) {
                Children.Add(new TextBlock { Text = _model.Problem, TextWrapping = TextWrapping.Wrap });
                return;
            }

            var tabs = new TabControl();
            foreach (var tab in _model.Tabs) {
                var rows = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 12, 0) };
                var repeated = tab.Entries.GroupBy(x => x.DisplayName).Where(x => x.Count() > 1).Select(x => x.Key).ToList();
                foreach (var entry in tab.Entries) rows.Children.Add(Row(entry, repeated.Contains(entry.DisplayName)));
                tabs.Items.Add(new TabItem { Header = tab.Name, Content = new ScrollViewer { Content = rows } });
            }
            Children.Add(tabs);
        }

        private readonly TextBox _name;
        private readonly ComboBox _track;

        private sealed class TrackChoice {
            public TrackChoice(string id, string name) {
                Id = id;
                Name = name;
            }

            public string Id { get; }
            public string Name { get; }
        }

        /// <summary>Sets the new name and track (if changed); CM’s SaveAsync then moves the file.</summary>
        public void ApplyNameAndTrack(string name = null, string trackId = "\0") {
            name = (name ?? _name.Text)?.Trim();
            if (!string.IsNullOrEmpty(name)) {
                foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
                if (name != _model.Setup.Name) _model.Setup.NameEditable = name;
            }
            var track = trackId == "\0" ? (_track.SelectedItem as TrackChoice)?.Id : trackId;
            if (track != _model.Setup.TrackId) _model.Setup.TrackId = track;
        }

        /// <summary>Drops the edits and closes.</summary>
        public void Cancel() {
            if (_model.IsChanged) _model.Revert();
            _close();
        }

        /// <summary>For tests: sets an item’s shown value.</summary>
        public CarSetupEntry Entry(string key) => _model.Tabs.SelectMany(x => x.Entries).FirstOrDefault(x => x.Key == key);

        public CarSetupEditorModel Model => _model;

        internal static string Format(CarSetupEntry entry) {
            if (entry.Values != null) return "";
            var decimals = Math.Max(0, -(int)Math.Floor(Math.Log10(Math.Abs(entry.Step) < 1e-9 ? 1 : Math.Abs(entry.Step)) + 1e-9));
            return entry.Value.ToString("F" + Math.Min(decimals, 3), CultureInfo.CurrentCulture) + entry.UnitsPostfix;
        }

        /// <summary>“front left” for keys ending in _LF and so on (items like dampers share one name per corner).</summary>
        internal static string Corner(string key) {
            switch (key.Split('_').Last()) {
                case "LF": return "front left";
                case "RF": return "front right";
                case "LR": return "rear left";
                case "RR": return "rear right";
                case "F": return "front";
                case "R": return "rear";
                default: return key;
            }
        }

        private static Control Row(CarSetupEntry entry, bool nameRepeats) {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*,110,Auto"), ColumnSpacing = 10 };
            var name = nameRepeats ? $"{entry.DisplayName}, {Corner(entry.Key)}" : entry.DisplayName;
            var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var help = entry.HelpInformation;
            if (!string.IsNullOrWhiteSpace(help) && !help.StartsWith("HELP_", StringComparison.Ordinal)) ToolTip.SetTip(label, help);
            grid.Children.Add(label);

            var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Control input;
            if (entry.Values != null) {
                // Gear ratios: the gearbox file’s named ratios, with the top speed each gives.
                var combo = new ComboBox {
                    ItemsSource = entry.Values.Select(x => $"{x.Key} ({x.Value.ToString("0.000", CultureInfo.CurrentCulture)})").ToList(),
                    SelectedIndex = (int)Math.Round(entry.Value), HorizontalAlignment = HorizontalAlignment.Stretch
                };
                combo.SelectionChanged += (s, e) => {
                    if (combo.SelectedIndex >= 0) entry.Value = combo.SelectedIndex;
                };
                input = combo;
                void ShowSpeed() => value.Text = entry.RatioMaxSpeed.HasValue ? $"≈{entry.RatioMaxSpeed.Value:F0} km/h" : "";
                entry.PropertyChanged += (s, e) => {
                    if (e.PropertyName == nameof(CarSetupEntry.RatioMaxSpeed)) ShowSpeed();
                    if (e.PropertyName == nameof(CarSetupEntry.Value) && combo.SelectedIndex != (int)Math.Round(entry.Value)) {
                        combo.SelectedIndex = (int)Math.Round(entry.Value);
                    }
                };
                ShowSpeed();
            } else {
                var slider = new Slider {
                    Minimum = entry.Minimum, Maximum = entry.Maximum, SmallChange = entry.Step, LargeChange = entry.VisualStep,
                    TickFrequency = entry.Step, IsSnapToTickEnabled = true,
                    [!Slider.ValueProperty] = new Binding(nameof(CarSetupEntry.Value)) { Source = entry, Mode = BindingMode.TwoWay }
                };
                input = slider;
                value.Text = Format(entry);
                entry.PropertyChanged += (s, e) => {
                    if (e.PropertyName == nameof(CarSetupEntry.Value)) value.Text = Format(entry);
                };
            }
            AutomationProperties.SetName(input, name);
            Grid.SetColumn(input, 1);
            grid.Children.Add(input);
            Grid.SetColumn(value, 2);
            grid.Children.Add(value);

            var reset = new Button { Content = "↺", Padding = new Thickness(7, 2), IsEnabled = entry.HasDefaultValue, Command = entry.ResetCommand };
            ToolTip.SetTip(reset, entry.HasDefaultValue ? $"Reset to the car’s default ({entry.DefaultValue.ToString(CultureInfo.CurrentCulture)}{entry.UnitsPostfix})"
                    : "The car’s data has no default for this one");
            Grid.SetColumn(reset, 3);
            grid.Children.Add(reset);
            return grid;
        }
    }
}
