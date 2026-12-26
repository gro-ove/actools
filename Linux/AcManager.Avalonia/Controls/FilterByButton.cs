using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Newtonsoft.Json.Linq;
using StringBasedFilter;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s selection lists (brands, categories, countries, DLCs, ratings, tags) as a “Filter by” panel: each entry
    /// shows how many items it matches, and picking one puts CM’s filter for it in the list’s filter box, the same
    /// filters CM’s selection pages open (brand:…, class/category filters from the data pack, dlc:…, rating≈…, tag:…).
    /// </summary>
    public sealed class FilterByButton : Button {
        private sealed class Entry {
            public string Name, Filter, Icon;
            public int Count;
            public bool AlwaysShown;
        }

        // Uses Button’s theme (a subclass gets no template otherwise).
        protected override Type StyleKeyOverride => typeof(Button);

        private readonly bool _cars;
        private readonly Action<string> _apply;
        private readonly ListBox _tabs;
        private readonly WrapPanel _items = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        private readonly TextBox _search = new TextBox { PlaceholderText = "Search", Width = 160, VerticalAlignment = VerticalAlignment.Center };

        private static readonly string[] CarTabs = { "brands", "categories", "countries", "DLCs", "ratings", "tags" };
        private static readonly string[] TrackTabs = { "categories", "countries", "DLCs", "ratings", "tags" };

        /// <param name="cars">Cars or tracks.</param>
        /// <param name="apply">Sets the list’s filter text.</param>
        public FilterByButton(bool cars, Action<string> apply) {
            _cars = cars;
            _apply = apply;
            Content = "Filter by";
            Margin = new Thickness(8, 0, 0, 0);
            ToolTip.SetTip(this, "Brands, categories, countries, DLCs, ratings and tags");
            _tabs = new ListBox {
                ItemsSource = cars ? CarTabs : TrackTabs, SelectedIndex = 0, Background = Brushes.Transparent,
                ItemsPanel = new global::Avalonia.Controls.Templates.FuncTemplate<Panel>(() => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 }),
                VerticalAlignment = VerticalAlignment.Center
            };
            _tabs.SelectionChanged += (s, e) => Fill();
            _search.TextChanged += (s, e) => Fill();

            var clear = new Button { Content = "Clear filter", VerticalAlignment = VerticalAlignment.Center };
            clear.Click += (s, e) => Pick(null);
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(clear, Dock.Right);
            DockPanel.SetDock(_search, Dock.Right);
            top.Children.Add(clear);
            top.Children.Add(new Border { Width = 8, [DockPanel.DockProperty] = Dock.Right });
            top.Children.Add(_search);
            top.Children.Add(_tabs);

            var panel = new DockPanel { Width = 720, Height = 460 };
            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);
            panel.Children.Add(new ScrollViewer { Content = _items });
            Flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
            Flyout.Opened += (s, e) => {
                // Fluent’s flyouts are narrow by default (and scroll sideways): let this one be as wide as its content.
                var presenter = global::Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<FlyoutPresenter>(panel);
                if (presenter != null) presenter.MaxWidth = 1000;
                ScrollViewer.SetHorizontalScrollBarVisibility(presenter ?? (Control)panel, ScrollBarVisibility.Disabled);
                Fill();
            };
        }

        /// <summary>For screenshots: opens the panel on a tab.</summary>
        public void Open(string tab) {
            var tabs = _cars ? CarTabs : TrackTabs;
            var index = Array.IndexOf(tabs, tab);
            if (index >= 0) _tabs.SelectedIndex = index;
            Flyout?.ShowAt(this);
        }

        private void Pick(string filter) {
            _apply(filter);
            Flyout?.Hide();
        }

        private void Fill() {
            _items.Children.Clear();
            List<Entry> entries;
            try {
                entries = Build(_tabs.SelectedItem as string);
            } catch (Exception e) {
                _items.Children.Add(new TextBlock { Text = "Can’t list: " + e.Message, Classes = { "dim" } });
                return;
            }

            var search = _search.Text?.Trim() ?? "";
            foreach (var entry in entries.Where(x => (x.Count > 0 || x.AlwaysShown) && (search.Length == 0 || x.Name.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0))) {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                if (entry.Icon != null) row.Children.Add(new CachedImage { Filename = entry.Icon, DecodeWidth = 32, Width = 18, Height = 18 });
                row.Children.Add(new TextBlock { Text = entry.Name, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = entry.Count.ToString(), Classes = { "dim" }, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                var button = new Button { Content = row, Padding = new Thickness(8, 4) };
                ToolTip.SetTip(button, entry.Filter);
                var filter = entry.Filter;
                button.Click += (s, e) => Pick(filter);
                _items.Children.Add(button);
            }
            if (_items.Children.Count == 0) _items.Children.Add(new TextBlock { Text = "Nothing here", Classes = { "dim" } });
        }

        private List<Entry> Build(string tab) {
            var objects = _cars ? CarsManager.Instance.Loaded.Where(x => x.Enabled).Cast<AcJsonObjectNew>().ToList()
                    : TracksManager.Instance.Loaded.Where(x => x.Enabled).Cast<AcJsonObjectNew>().ToList();

            List<Entry> Group(Func<AcJsonObjectNew, IEnumerable<string>> values, string key, Func<string, string> icon = null) {
                return objects.SelectMany(x => values(x).Where(y => !string.IsNullOrWhiteSpace(y)).Distinct(StringComparer.OrdinalIgnoreCase))
                        .GroupBy(x => x.Trim(), StringComparer.OrdinalIgnoreCase)
                        .Select(x => new Entry { Name = x.Key, Count = x.Count(), Filter = $"{key}:{Filter.Encode(x.Key)}", Icon = icon?.Invoke(x.Key) })
                        .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }

            switch (tab) {
                case "brands":
                    var badges = CarsManager.Instance.Loaded.GroupBy(x => x.Brand ?? "", StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(x => x.Key, x => x.Select(y => y.BrandBadge).FirstOrDefault(File.Exists), StringComparer.OrdinalIgnoreCase);
                    return Group(x => new[] { ((CarObject)x).Brand }, "brand", x => badges.TryGetValue(x, out var b) ? b : null);
                case "countries":
                    return Group(x => new[] { x.Country }, "country");
                case "tags":
                    // CM leaves out tags that only repeat the brand.
                    return Group(x => x.Tags.Where(y => !(x is CarObject car) || !string.Equals(car.Brand, y, StringComparison.OrdinalIgnoreCase)), "tag")
                            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).ToList();
                case "ratings":
                    return new[] { new Entry { Name = "Favourites", Filter = "fav+", Count = objects.Count(x => x.IsFavourite), AlwaysShown = true } }
                            .Concat(Enumerable.Range(1, 5).Reverse().Select(n => new Entry {
                                Name = new string('★', n), Filter = $"rating≈{n}", Count = objects.Count(x => x.Rating.HasValue && (int)Math.Floor(x.Rating.Value) == n)
                            })).ToList();
                case "DLCs":
                    var dlcs = DataProvider.Instance.DlcInformations.Select(x => new Entry {
                        Name = x.DisplayName, Filter = $"dlc:{Filter.Encode(x.ShortName)}",
                        Count = objects.Count(y => (_cars ? x.Cars : x.Tracks)?.Contains(y.Id) == true)
                    }).ToList();
                    dlcs.Insert(0, new Entry { Name = "Kunos (base game)", Filter = "k+&!dlc:", Count = objects.Count(x => x.Author == AcCommonObject.AuthorKunos && x.Dlc == null) });
                    dlcs.Add(new Entry { Name = "Mods", Filter = "k-", Count = objects.Count(x => x.Author != AcCommonObject.AuthorKunos) });
                    return dlcs;
                case "categories":
                    return Categories(objects);
                default:
                    return new List<Entry>();
            }
        }

        /// <summary>The data pack’s categories (Car Categories / Track Categories folders, JSON lists of name and filter).</summary>
        private List<Entry> Categories(List<AcJsonObjectNew> objects) {
            var result = new List<Entry>();
            var type = _cars ? ContentCategory.CarCategories : ContentCategory.TrackCategories;
            foreach (var file in FilesStorage.Instance.GetContentFilesFiltered("*.json", type).Select(x => x.Filename)) {
                try {
                    foreach (var item in JArray.Parse(File.ReadAllText(file)).OfType<JObject>()) {
                        var name = ContentUtils.Translate((string)item["name"]);
                        var filter = (string)item["filter"] ?? "*";
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        int count;
                        if (_cars) {
                            var f = Filter.Create(AcManager.Tools.Filters.Testers.CarObjectTester.Instance, filter);
                            count = objects.OfType<CarObject>().Count(f.Test);
                        } else {
                            var f = Filter.Create(AcManager.Tools.Filters.Testers.TrackObjectTester.Instance, filter);
                            count = objects.OfType<TrackObject>().Count(f.Test);
                        }
                        result.Add(new Entry { Name = name, Filter = "(" + filter + ")", Count = count, Icon = null });
                    }
                } catch (Exception e) {
                    FirstFloor.ModernUI.Helpers.Logging.Warning($"{Path.GetFileName(file)}: {e.Message}");
                }
            }
            return result.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
