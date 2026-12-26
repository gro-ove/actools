using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using FirstFloor.ModernUI.Helpers;
using StringBasedFilter;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Quick Drive’s “Custom grid” (CM’s race grid editor, SetupRaceGridDialog, in a simpler form): one row per
    /// opponent with car, skin, name, AI level, aggression, ballast and restrictor; rows can be added for the selected
    /// car or for every car a CM filter matches, moved and removed. Blank fields are filled at Go.
    /// </summary>
    public sealed class RaceGridEditor : DockPanel {
        private static readonly string Columns = "24,180,130,130,100,56,56,56,56,124";

        private readonly QuickDriveViewModel _vm;
        private readonly IReadOnlyList<CarObject> _cars;
        private readonly StackPanel _rows = new StackPanel { Spacing = 4 };
        private readonly TextBlock _summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false, Margin = new Thickness(0, 0, 0, 8) };

        public PresetsBar Presets { get; }

        public RaceGridEditor(QuickDriveViewModel vm, Action close) {
            _vm = vm;
            _cars = CarsManager.Instance.Enabled.OrderBy(x => x.DisplayName).ToList();
            _summary.Classes.Add("dim");

            var title = new TextBlock { Text = "Custom grid", FontSize = 20, FontWeight = FontWeight.SemiBold };
            var hint = new TextBlock {
                Text = "Opponents in starting order. Blank skins and names are picked at Go; blank AI level and aggression use "
                        + "Quick Drive’s sliders. Ballast in kg, restrictor in %.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 10)
            };
            hint.Classes.Add("dim");

            var add = new Button { Content = "Add selected car" };
            add.Click += (s, e) => AddEntry(_vm.SelectedCar);
            var filter = new TextBox { PlaceholderText = "Filter, e.g. class:race bhp<300", Width = 230 };
            var addFiltered = new Button { Content = "Add all matching" };
            addFiltered.Click += (s, e) => AddFiltered(filter.Text);
            var clear = new Button { Content = "Clear" };
            clear.Click += (s, e) => _vm.Grid.Entries.Clear();
            var tools = new WrapPanel { ItemSpacing = 8, LineSpacing = 6, Children = { add, filter, addFiltered, clear, _summary } };

            // Saved grids: CM’s “Race Grids” presets, shared with CM on Windows.
            Presets = new PresetsBar(_vm.Grid, "Saved grids") { Margin = new Thickness(0, 0, 0, 8), ShareType = AcManager.Tools.Miscellaneous.SharedEntryType.RaceGridPreset };
            Presets.PresetLoaded += () => {
                _note.Text = _vm.Grid.LastImportNote ?? "";
                _note.IsVisible = _vm.Grid.LastImportNote != null;
            };
            _note.Classes.Add("dim");

            var top = new StackPanel { Children = { title, hint, Presets, _note, tools, Header() } };
            SetDock(top, Dock.Top);
            Children.Add(top);

            var closeButton = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            closeButton.Click += (s, e) => close();
            SetDock(closeButton, Dock.Bottom);
            Children.Add(closeButton);

            Children.Add(new ScrollViewer { Content = _rows, Margin = new Thickness(0, 4, 0, 0) });

            void OnEntriesChanged(object s, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Rebuild();
            _vm.Grid.Entries.CollectionChanged += OnEntriesChanged;
            DetachedFromVisualTree += (s, e) => _vm.Grid.Entries.CollectionChanged -= OnEntriesChanged;
            Rebuild();
        }

        private void AddEntry(CarObject car) {
            if (car == null) return;
            _vm.Grid.Entries.Add(new RaceGridEntry { Car = car });
        }

        private void AddFiltered(string text) {
            if (string.IsNullOrWhiteSpace(text)) return;
            try {
                var filter = Filter.Create(CarObjectTester.Instance, text);
                var matching = _cars.Where(x => filter.Test(x)).ToList();
                if (matching.Count == 0) {
                    _summary.Text = $"No cars match “{text}”";
                    return;
                }
                foreach (var car in matching.Take(Math.Max(1, _vm.MaxOpponents - _vm.Grid.Entries.Count))) AddEntry(car);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t use this filter", e);
            }
        }

        private Grid Header() {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), ColumnSpacing = 6, Margin = new Thickness(0, 12, 0, 2) };
            var names = new[] { "#", "Car", "Skin", "Driver", "Nationality", "AI %", "Aggr. %", "Ballast", "Restr." };
            for (var i = 0; i < names.Length; i++) {
                var block = new TextBlock { Text = names[i], FontSize = 12 };
                block.Classes.Add("dim");
                Grid.SetColumn(block, i);
                grid.Children.Add(block);
            }
            return grid;
        }

        private void Rebuild() {
            _rows.Children.Clear();
            var entries = _vm.Grid.Entries;
            for (var i = 0; i < entries.Count; i++) {
                _rows.Children.Add(Row(entries[i], i));
            }
            _summary.Text = _vm.GridSummary;
        }

        private static Binding Bind(string path) => new Binding(path) { Mode = BindingMode.TwoWay };

        private Control Row(RaceGridEntry entry, int index) {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), ColumnSpacing = 6, DataContext = entry };
            if (index >= _vm.MaxOpponents) grid.Opacity = 0.5; // doesn’t fit the track’s pit boxes

            // Screen readers: each input says which column and which grid entry it is (“Skin, entry 2”).
            string[] names = { null, "Car", "Skin", "Driver name", "Nationality", "AI strength", "AI aggression", "Ballast", "Restrictor" };

            void Add(Control control, int column) {
                if (column < names.Length && names[column] != null) {
                    global::Avalonia.Automation.AutomationProperties.SetName(control, $"{names[column]}, entry {index + 1}");
                }
                Grid.SetColumn(control, column);
                control.VerticalAlignment = VerticalAlignment.Center;
                grid.Children.Add(control);
            }

            Add(new TextBlock { Text = (index + 1).ToString() }, 0);
            Add(new ComboBox {
                ItemsSource = _cars, [!SelectingItemsControl.SelectedItemProperty] = Bind(nameof(RaceGridEntry.Car)),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemTemplate = new FuncDataTemplate<CarObject>((x, _) => new TextBlock { Text = x?.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis })
            }, 1);
            Add(new ComboBox {
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(RaceGridEntry.Skins)),
                [!SelectingItemsControl.SelectedItemProperty] = Bind(nameof(RaceGridEntry.Skin)),
                PlaceholderText = "Random", HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemTemplate = new FuncDataTemplate<CarSkinObject>((x, _) => new TextBlock { Text = x?.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis })
            }, 2);
            Add(new TextBox { [!TextBox.TextProperty] = Bind(nameof(RaceGridEntry.Name)), PlaceholderText = "Random" }, 3);
            var nationality = new AutoCompleteBox {
                [!AutoCompleteBox.TextProperty] = Bind(nameof(RaceGridEntry.Nationality)), Watermark = "Random",
                ItemsSource = Nationalities, FilterMode = AutoCompleteFilterMode.StartsWith, MinimumPrefixLength = 1
            };
            ToolTip.SetTip(nationality, "The driver’s country, as AC shows it (empty: picked with the name)");
            Add(nationality, 4);
            Add(Number(nameof(RaceGridEntry.AiLevel), "auto"), 5);
            Add(Number(nameof(RaceGridEntry.Aggression), "auto"), 6);
            Add(Number(nameof(RaceGridEntry.Ballast), "0"), 7);
            Add(Number(nameof(RaceGridEntry.Restrictor), "0"), 8);

            Button Small(string text, string tip, Action action, bool enabled = true) {
                var button = new Button { Content = text, Padding = new Thickness(7, 2), IsEnabled = enabled };
                ToolTip.SetTip(button, tip);
                button.Click += (s, e) => action();
                return button;
            }

            var entries = _vm.Grid.Entries;
            Add(new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 2,
                Children = {
                    Small("↑", "Move up", () => entries.Move(index, index - 1), index > 0),
                    Small("↓", "Move down", () => entries.Move(index, index + 1), index < entries.Count - 1),
                    Small("+", "Duplicate", () => entries.Insert(index + 1, Copy(entry))),
                    Small("✕", "Remove", () => entries.RemoveAt(index)),
                }
            }, 9);
            return grid;
        }

        private static IReadOnlyList<string> _nationalities;

        /// <summary>Countries for suggestions: CM’s names data when present, otherwise a short list.</summary>
        private static IReadOnlyList<string> Nationalities => _nationalities ?? (_nationalities = LoadNationalities());

        private static IReadOnlyList<string> LoadNationalities() {
            try {
                var data = AcManager.Tools.Data.DataProvider.Instance.NationalitiesAndNames?.Keys.ToList();
                if (data?.Count > 0) return data.OrderBy(x => x).ToList();
            } catch (Exception) {
                // CM’s data pack isn’t there
            }
            return new[] {
                "Argentina", "Australia", "Austria", "Belgium", "Brazil", "Canada", "China", "Czech Republic", "Denmark", "Finland", "France",
                "Germany", "Great Britain", "Hungary", "Ireland", "Italy", "Japan", "Mexico", "Netherlands", "New Zealand", "Norway", "Poland",
                "Portugal", "Russia", "South Africa", "Spain", "Sweden", "Switzerland", "USA"
            };
        }

        private static RaceGridEntry Copy(RaceGridEntry entry) {
            return new RaceGridEntry {
                Car = entry.Car, Name = "", Nationality = entry.Nationality, AiLevel = entry.AiLevel, Aggression = entry.Aggression,
                Ballast = entry.Ballast, Restrictor = entry.Restrictor
            };
        }

        private static NumericUpDown Number(string path, string placeholder) {
            return new NumericUpDown {
                [!NumericUpDown.ValueProperty] = Bind(path), ShowButtonSpinner = false, Minimum = 0, Maximum = 500,
                FormatString = "0", PlaceholderText = placeholder, HorizontalAlignment = HorizontalAlignment.Stretch
            };
        }
    }
}
