using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StringBasedFilter;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// “Handpicked” opponents’ cars, like CM’s candidates list: pick cars on the left (filter, Filter by, double-click or
    /// Add), and set how often each is drawn on the right. Adding a car twice raises its priority, as in CM.
    /// </summary>
    public sealed class CandidatesEditor : DockPanel {
        private readonly QuickDriveViewModel _vm;
        private readonly List<CarObject> _allCars;
        private readonly ListBox _picker;
        private readonly TextBox _filter = new TextBox { PlaceholderText = "Filter cars: name, brand:ferrari, class:race…" };
        private readonly StackPanel _rows = new StackPanel { Spacing = 4 };
        private readonly TextBlock _summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center };

        public CandidatesEditor(QuickDriveViewModel vm, Action close) {
            _vm = vm;
            _allCars = CarsManager.Instance.Enabled.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            _summary.Classes.Add("dim");
            AutomationProperties.SetName(_filter, "Filter cars to pick from");

            var title = new TextBlock { Text = "Handpicked opponents", FontSize = 20, FontWeight = FontWeight.SemiBold };
            var hint = new TextBlock {
                Text = "Opponents are drawn at random from these cars. A higher priority puts a car in the draw more often; "
                        + "adding a car again raises it.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 10)
            };
            hint.Classes.Add("dim");
            var top = new StackPanel { Children = { title, hint } };
            SetDock(top, Dock.Top);
            Children.Add(top);

            var closeButton = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            closeButton.Click += (s, e) => close();
            SetDock(closeButton, Dock.Bottom);
            Children.Add(closeButton);

            // Left: the cars to pick from.
            _picker = new ListBox {
                ItemsSource = _allCars, SelectionMode = SelectionMode.Multiple,
                ItemTemplate = new FuncDataTemplate<CarObject>((car, _) => car == null ? new TextBlock() : CarLabel(car))
            };
            _picker.Classes.Add("compact");
            AutomationProperties.SetName(_picker, "Cars to pick from");
            _picker.DoubleTapped += (s, e) => AddSelected();
            _picker.KeyDown += (s, e) => {
                if (e.Key == Key.Enter) {
                    AddSelected();
                    e.Handled = true;
                }
            };
            _filter.TextChanged += (s, e) => ApplyFilter();
            var filterBy = new FilterByButton(true, x => _filter.Text = x ?? "");
            var filterRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            SetDock(filterBy, Dock.Right);
            filterRow.Children.Add(filterBy);
            filterRow.Children.Add(_filter);

            var add = new Button { Content = "Add selected" };
            add.Click += (s, e) => AddSelected();
            var addAll = new Button { Content = "Add all shown" };
            ToolTip.SetTip(addAll, "Every car the filter shows");
            addAll.Click += (s, e) => {
                foreach (var car in _picker.ItemsSource.OfType<CarObject>().Take(200)) {
                    if (_vm.Candidates.All(x => x.Car != car)) _vm.AddCandidate(car);
                }
            };
            var pickButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0), Children = { add, addAll } };

            var left = new DockPanel();
            SetDock(filterRow, Dock.Top);
            SetDock(pickButtons, Dock.Bottom);
            left.Children.Add(filterRow);
            left.Children.Add(pickButtons);
            left.Children.Add(_picker);

            // Right: the candidates.
            var clear = new Button { Content = "Clear" };
            clear.Click += (s, e) => _vm.Candidates.Clear();
            var rightHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            SetDock(clear, Dock.Right);
            rightHeader.Children.Add(clear);
            rightHeader.Children.Add(_summary);
            var right = new DockPanel();
            SetDock(rightHeader, Dock.Top);
            right.Children.Add(rightHeader);
            right.Children.Add(new ScrollViewer { Content = _rows });

            var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20,*"), MinHeight = 420 };
            Grid.SetColumn(right, 2);
            columns.Children.Add(left);
            columns.Children.Add(right);
            Children.Add(columns);

            void OnChanged(object s, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Rebuild();
            _vm.Candidates.CollectionChanged += OnChanged;
            DetachedFromVisualTree += (s, e) => _vm.Candidates.CollectionChanged -= OnChanged;
            Rebuild();
        }

        private static Control CarLabel(CarObject car) {
            return new StackPanel {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = {
                    new CachedImage { Filename = car.BrandBadge, DecodeWidth = 24, Width = 20, Height = 20 },
                    new TextBlock { Text = car.DisplayName, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
                }
            };
        }

        private void ApplyFilter() {
            var text = _filter.Text;
            if (string.IsNullOrWhiteSpace(text)) {
                _picker.ItemsSource = _allCars;
                return;
            }
            try {
                var filter = Filter.Create(CarObjectTester.Instance, text);
                _picker.ItemsSource = _allCars.Where(x => filter.Test(x)).ToList();
            } catch (Exception) {
                // Half-typed filter: keep the last list.
            }
        }

        internal void AddSelected() {
            foreach (var car in _picker.SelectedItems?.OfType<CarObject>().ToList() ?? new List<CarObject>()) _vm.AddCandidate(car);
        }

        /// <summary>Test aid: picks cars by filter, as a user would in the list.</summary>
        internal void Pick(string filter) {
            _filter.Text = filter;
            ApplyFilter();
            _picker.SelectAll();
        }

        private void Rebuild() {
            _rows.Children.Clear();
            foreach (var entry in _vm.Candidates) _rows.Children.Add(Row(entry));
            _summary.Text = _vm.Candidates.Count == 0 ? "No candidates yet: pick cars on the left" : _vm.CandidatesSummary;
        }

        private Control Row(CandidateEntry entry) {
            var name = entry.Car.DisplayName;
            var priority = new NumericUpDown { Minimum = 1, Maximum = 10, Increment = 1, FormatString = "0", Width = 110, Value = entry.Priority };
            priority.ValueChanged += (s, e) => entry.Priority = (int)(e.NewValue ?? 1);
            entry.PropertyChanged += (s, e) => priority.Value = entry.Priority; // raised by adding the car again
            AutomationProperties.SetName(priority, $"Priority, {name}");
            ToolTip.SetTip(priority, "How many times this car goes into the draw");
            var remove = new Button { Content = "×", Padding = new Thickness(8, 2) };
            AutomationProperties.SetName(remove, $"Remove {name}");
            remove.Click += (s, e) => _vm.Candidates.Remove(entry);

            var row = new DockPanel();
            SetDock(remove, Dock.Right);
            SetDock(priority, Dock.Right);
            remove.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(remove);
            row.Children.Add(priority);
            row.Children.Add(CarLabel(entry.Car));
            return row;
        }
    }
}
