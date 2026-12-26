using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Two setups of a car side by side: every adjustable item with both values (as the setup editor shows them),
    /// differences highlighted, with “only differences” on by default. Read-only.
    /// </summary>
    public sealed class CarSetupCompare : UserControl, IDisposable {
        private readonly CarObject _car;
        private readonly List<CarSetupObject> _setups;
        private readonly ComboBox _left, _right;
        private readonly CheckBox _onlyDifferences = new CheckBox { Content = "Only differences", IsChecked = true };
        private readonly ContentControl _table = new ContentControl();
        private readonly TextBlock _summary = new TextBlock { Classes = { "dim" }, VerticalAlignment = VerticalAlignment.Center };
        private CarSetupEditorModel _a, _b;

        public CarSetupCompare(CarObject car, CarSetupObject first, CarSetupObject second, Action close) {
            _car = car;
            _setups = car.SetupsManager.Loaded.OrderBy(x => x.TrackId ?? "").ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            Width = 760;

            ComboBox Picker(CarSetupObject selected, string name) {
                var combo = new ComboBox {
                    ItemsSource = _setups, SelectedItem = selected, HorizontalAlignment = HorizontalAlignment.Stretch,
                    ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<CarSetupObject>((x, _) =>
                            new TextBlock { Text = x == null ? "" : Label(x), TextTrimming = TextTrimming.CharacterEllipsis })
                };
                global::Avalonia.Automation.AutomationProperties.SetName(combo, name);
                combo.SelectionChanged += (s, e) => Rebuild();
                return combo;
            }

            _left = Picker(first, "First setup");
            _right = Picker(second, "Second setup");
            _onlyDifferences.IsCheckedChanged += (s, e) => Rebuild();

            var pickers = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
            Grid.SetColumn(_right, 1);
            pickers.Children.Add(_left);
            pickers.Children.Add(_right);

            var closeButton = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right };
            closeButton.Click += (s, e) => {
                Dispose();
                close();
            };
            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(closeButton, Dock.Right);
            bottom.Children.Add(closeButton);
            bottom.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _onlyDifferences, _summary } });

            var root = new DockPanel();
            var title = new TextBlock { Text = "Compare setups · " + car.DisplayName, FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(title, Dock.Top);
            DockPanel.SetDock(pickers, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(title);
            root.Children.Add(pickers);
            root.Children.Add(bottom);
            root.Children.Add(new ScrollViewer { Content = _table, MaxHeight = 520, Margin = new Thickness(0, 10, 0, 0) });
            Content = root;
            Rebuild();
        }

        private static string Label(CarSetupObject setup) {
            return setup.DisplayName + " · " + (setup.TrackId == null ? "any track" : setup.Track?.DisplayName ?? setup.TrackId);
        }

        /// <summary>For tests: items listed and how many differ.</summary>
        public (int Shown, int Different) Counts { get; private set; }

        private void Rebuild() {
            _a?.Dispose();
            _b?.Dispose();
            _a = _left.SelectedItem is CarSetupObject a ? new CarSetupEditorModel(_car, a) : null;
            _b = _right.SelectedItem is CarSetupObject b ? new CarSetupEditorModel(_car, b) : null;
            if (_a == null || _b == null) {
                _table.Content = null;
                return;
            }
            if (_a.Problem != null) {
                _table.Content = new TextBlock { Text = _a.Problem, Classes = { "dim" } };
                return;
            }

            var only = _onlyDifferences.IsChecked == true;
            var bEntries = _b.AllEntries.ToDictionary(x => x.Key);
            var panel = new StackPanel { Spacing = 2 };
            int shown = 0, different = 0;

            void AddRow(string label, string left, string right, bool differs) {
                if (differs) different++;
                if (only && !differs) return;
                shown++;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*,*"), ColumnSpacing = 12 };
                var leftText = new TextBlock { Text = left, HorizontalAlignment = HorizontalAlignment.Right };
                var rightText = new TextBlock { Text = right, HorizontalAlignment = HorizontalAlignment.Right };
                if (differs) {
                    leftText.FontWeight = rightText.FontWeight = FontWeight.SemiBold;
                    Platform.Appearance.Bind(rightText, TextBlock.ForegroundProperty, "SystemAccentColor");
                }
                Grid.SetColumn(leftText, 1);
                Grid.SetColumn(rightText, 2);
                row.Children.Add(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(leftText);
                row.Children.Add(rightText);
                panel.Children.Add(row);
            }

            var tyresA = _a.SelectedTyres?.DisplayName ?? "—";
            var tyresB = _b.SelectedTyres?.DisplayName ?? "—";
            AddRow("Tyres", tyresA, tyresB, tyresA != tyresB);
            foreach (var tab in _a.Tabs) {
                var header = new TextBlock { Text = tab.Name, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) };
                var before = panel.Children.Count;
                panel.Children.Add(header);
                var repeated = tab.Entries.GroupBy(x => x.DisplayName).Where(x => x.Count() > 1).Select(x => x.Key).ToList();
                foreach (var entry in tab.Entries) {
                    if (!bEntries.TryGetValue(entry.Key, out var other)) continue;
                    var left = CarSetupEditorModel.DisplayValue(entry);
                    var right = CarSetupEditorModel.DisplayValue(other);
                    var label = repeated.Contains(entry.DisplayName) ? $"{entry.DisplayName}, {CarSetupEditor.Corner(entry.Key)}" : entry.DisplayName;
                    AddRow(label, left, right, Math.Abs(entry.Value - other.Value) > 1e-6);
                }
                if (panel.Children.Count == before + 1) panel.Children.RemoveAt(before); // tab with nothing shown
            }
            if (shown == 0) panel.Children.Add(new TextBlock { Text = "The setups are the same.", Classes = { "dim" } });
            Counts = (shown, different);
            _summary.Text = different == 0 ? "No differences" : different == 1 ? "1 difference" : $"{different} differences";
            _table.Content = panel;
        }

        public void Dispose() {
            _a?.Dispose();
            _b?.Dispose();
            _a = _b = null;
        }
    }
}
