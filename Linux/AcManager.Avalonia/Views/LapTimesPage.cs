using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AcManager.Tools.Managers;
using AcManager.Tools.Profile;
using AcTools.LapTimes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Best lap times from CM’s LapTimesManager: CM’s own storage, AC’s personalbest.ini and the other sources CM
    /// knows (Sidekick, Race Essentials…), newest first, filtered by car or track name.
    /// </summary>
    public static class LapTimesPage {
        public static Control Create() {
            var manager = LapTimesManager.Instance;
            var filter = new TextBox { PlaceholderText = "Filter: car or track name", Width = 360 };
            var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            summary.Classes.Add("dim");
            var refresh = new Button { Content = "Reload" };
            var rows = new StackPanel { Spacing = 0 };

            // CM’s lap times views: recent, best laps per track or per car, and the car × track grid.
            var view = new ComboBox { ItemsSource = new[] { "Recent", "By track", "By car", "Grid" }, MinWidth = 120 };
            view.SelectedItem = Environment.GetEnvironmentVariable("ACTOOLS_LAPTIMES_VIEW") ?? FirstFloor.ModernUI.Helpers.ValuesStorage.Get("Linux.LapTimes.View", "Recent");
            if (view.SelectedItem == null) view.SelectedIndex = 0;
            ToolTip.SetTip(view, "View");
            var scroll = new ScrollViewer { HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };

            void Fill() {
                var text = filter.Text?.Trim();
                var entries = manager.Entries.Select(x => new Row(x))
                        .Where(x => string.IsNullOrEmpty(text) || x.Car.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                                || x.Track.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                        .OrderByDescending(x => x.Entry.EntryDate).ToList();
                summary.Text = $"{entries.Count} of {manager.Entries.Count} lap times"
                        + $" · sources: {string.Join(", ", manager.EnabledSources.Select(x => x.DisplayName))}";
                var mode = view.SelectedItem as string;
                if (mode == "Grid") {
                    scroll.Content = LapGrid(entries);
                    return;
                }
                scroll.Content = rows;
                rows.Children.Clear();
                if (mode == "By track" || mode == "By car") {
                    var byTrack = mode == "By track";
                    foreach (var group in entries.GroupBy(x => byTrack ? x.Track : x.Car).OrderBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase)) {
                        var heading = new TextBlock { Text = group.Key, FontWeight = FontWeight.SemiBold, FontSize = 15, Margin = new Thickness(0, 14, 0, 4) };
                        rows.Children.Add(heading);
                        // The best lap for each car (or track) across sources, fastest first, with the gap to the best.
                        var best = group.GroupBy(x => byTrack ? x.Car : x.Track).Select(x => x.OrderBy(y => y.Entry.LapTime).First())
                                .OrderBy(x => x.Entry.LapTime).ToList();
                        var fastest = best[0].Entry.LapTime;
                        foreach (var row in best) {
                            rows.Children.Add(Line(false, GroupedWidths, 1, byTrack ? row.Car : row.Track, FormatTime(row.Entry.LapTime)
                                    + (row.Entry.LapTime == fastest ? "" : "   +" + (row.Entry.LapTime - fastest).TotalSeconds.ToString("0.000", CultureInfo.CurrentCulture)),
                                    row.Entry.EntryDate == default ? "" : row.Entry.EntryDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture), row.Entry.Source));
                        }
                    }
                    return;
                }
                rows.Children.Add(Line(true, "Car", "Track", "Best lap", "Date", "Source"));
                foreach (var row in entries.Take(500)) {
                    var line = Line(false, row.Car, row.Track, FormatTime(row.Entry.LapTime),
                            row.Entry.EntryDate == default ? "" : row.Entry.EntryDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture), row.Entry.Source);
                    var remove = new MenuItem { Header = "Remove this lap time…" };
                    var entry = row.Entry;
                    remove.Click += async (a, b) => {
                        if (FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                                $"Remove the lap time {FormatTime(entry.LapTime)} for {row.Car} at {row.Track} ({entry.Source})? It can’t be undone.",
                                "Remove lap time", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) return;
                        try {
                            await manager.RemoveEntryAsync(entry);
                        } catch (Exception ex) {
                            FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t remove the lap time", ex);
                        }
                        Fill();
                    };
                    line.ContextMenu = new ContextMenu { Items = { remove } };
                    rows.Children.Add(line);
                }
            }

            view.SelectionChanged += (s, e) => {
                if (view.SelectedItem is string v) FirstFloor.ModernUI.Helpers.ValuesStorage.Set("Linux.LapTimes.View", v);
                Fill();
            };

            filter.TextChanged += (s, e) => Fill();
            manager.LapTimesChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            refresh.Click += async (s, e) => {
                refresh.IsEnabled = false;
                manager.ClearCache();
                await manager.UpdateAsync();
                refresh.IsEnabled = true;
                Fill();
            };
            manager.UpdateAsync().ContinueWith(t => Dispatcher.UIThread.Post(Fill));
            Fill();

            var sources = new Button { Content = "Sources" };
            sources.Click += (s, e) => {
                var panel = new StackPanel { Spacing = 10, Width = 460 };
                panel.Children.Add(new TextBlock { Text = "Where CM reads lap times from (and saves new ones to)", Classes = { "dim" }, TextWrapping = TextWrapping.Wrap });
                foreach (var source in manager.Sources) {
                    var enabled = new CheckBox { Content = source.DisplayName, IsChecked = source.IsEnabled, FontWeight = FontWeight.SemiBold };
                    enabled.IsCheckedChanged += async (a, b) => {
                        source.IsEnabled = enabled.IsChecked == true;
                        await manager.UpdateAsync();
                        Fill();
                    };
                    var item = new StackPanel { Spacing = 2, Children = { enabled } };
                    if (!string.IsNullOrWhiteSpace(source.Description)) {
                        var description = System.Text.RegularExpressions.Regex.Replace(source.Description, @"\[url=[^\]]*\]([^\[]*)\[/url\]", "$1");
                        item.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, FontSize = 12, Classes = { "dim" }, Margin = new Thickness(28, 0, 0, 0) });
                    }
                    if (source.AutoAddAllowed) {
                        var auto = new CheckBox { Content = "Save new lap times here", IsChecked = source.AutoAddEntries, Margin = new Thickness(28, 0, 0, 0) };
                        auto.IsCheckedChanged += (a, b) => source.AutoAddEntries = auto.IsChecked == true;
                        item.Children.Add(auto);
                    }
                    panel.Children.Add(item);
                }
                new Flyout { Content = new ScrollViewer { Content = panel, MaxHeight = 520 }, Placement = PlacementMode.BottomEdgeAlignedLeft }.ShowAt(sources);
            };
            var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 10), Children = { filter, view, refresh, sources, summary } };
            if (Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SUBPAGE") == "sources") { // screenshots
                DispatcherTimer.RunOnce(() => sources.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)), TimeSpan.FromMilliseconds(1500));
            }
            var dock = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);
            dock.Children.Add(scroll);
            return dock;
        }

        /// <summary>CM’s lap times grid: tracks down, cars across, each cell the best lap (fastest per track in accent).</summary>
        private static Control LapGrid(List<Row> entries) {
            var cars = entries.GroupBy(x => x.Car).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase)
                    .Select(x => x.Key).Take(60).ToList();
            var tracks = entries.Select(x => x.Track).Distinct().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto" + string.Concat(cars.Select(x => ",Auto"))) };
            for (var i = 0; i <= tracks.Count; i++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            void Cell(int row, int column, Control control) {
                global::Avalonia.Controls.Grid.SetRow(control, row);
                global::Avalonia.Controls.Grid.SetColumn(control, column);
                grid.Children.Add(control);
            }

            for (var c = 0; c < cars.Count; c++) {
                Cell(0, c + 1, new TextBlock {
                    Text = cars[c], FontSize = 12, Classes = { "dim" }, Width = 110, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(6, 0, 6, 6), VerticalAlignment = VerticalAlignment.Bottom, MaxLines = 3
                });
            }
            for (var t = 0; t < tracks.Count; t++) {
                Cell(t + 1, 0, new TextBlock { Text = tracks[t], Margin = new Thickness(0, 4, 14, 4), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260,
                    TextTrimming = TextTrimming.CharacterEllipsis });
                var best = entries.Where(x => x.Track == tracks[t]).GroupBy(x => x.Car).ToDictionary(x => x.Key, x => x.Min(y => y.Entry.LapTime));
                var fastest = best.Count == 0 ? TimeSpan.Zero : best.Values.Min();
                for (var c = 0; c < cars.Count; c++) {
                    if (!best.TryGetValue(cars[c], out var time)) continue;
                    var cell = new TextBlock { Text = FormatTime(time), Margin = new Thickness(6, 4), VerticalAlignment = VerticalAlignment.Center };
                    if (time == fastest && best.Count > 1) Platform.Appearance.Bind(cell, TextBlock.ForegroundProperty, "SystemAccentColor");
                    Cell(t + 1, c + 1, cell);
                }
            }
            return grid;
        }

        private sealed class Row {
            public readonly LapTimeEntry Entry;
            public readonly string Car, Track;

            public Row(LapTimeEntry entry) {
                Entry = entry;
                Car = CarsManager.Instance.GetById(entry.CarId)?.DisplayName ?? entry.CarId;
                var track = TracksManager.Instance.GetLayoutByKunosId(entry.TrackAcId ?? entry.TrackId ?? "");
                // A layout’s own name (“Silverstone - National”), not the list’s “Silverstone GP (3)”.
                Track = track == null ? entry.TrackId : track.LayoutName ?? track.DisplayName;
            }
        }

        private static readonly double[] Widths = { 330, 380, 110, 130, 160 };

        private static Control Line(bool header, params string[] cells) => Line(header, Widths, 2, cells);

        // Grouped views: name, lap time (and gap), date, source.
        private static readonly double[] GroupedWidths = { 330, 200, 130, 160 };

        private static Control Line(bool header, double[] widths, int timeColumn, params string[] cells) {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", widths.Select(x => x.ToString(CultureInfo.InvariantCulture)))) };
            for (var i = 0; i < cells.Length; i++) {
                var block = new TextBlock {
                    Text = cells[i] ?? "", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 12, 4),
                    FontWeight = header || i == timeColumn ? FontWeight.SemiBold : FontWeight.Normal,
                    FontFamily = i == timeColumn ? new FontFamily("monospace") : FontFamily.Default
                };
                if (header) block.Classes.Add("dim");
                Grid.SetColumn(block, i);
                grid.Children.Add(block);
            }
            return new Border { Child = grid, BorderBrush = Platform.Appearance.Brush("CmSeparatorBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        }

        private static string FormatTime(TimeSpan time) {
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss\.fff") : time.ToString(@"m\:ss\.fff");
        }
    }
}
