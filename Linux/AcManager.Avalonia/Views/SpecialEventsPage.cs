using System;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Avalonia.Controls;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// AC’s special events (content/specialevents, CM’s SpecialEventsManager): filter, difficulty, the place taken
    /// (as CM keeps it) and the share of players who got each place, and Go, which starts the event as CM does.
    /// </summary>
    public static class SpecialEventsPage {
        public static Control Create() {
            var host = new ContentControl();
            Dispatcher.UIThread.Post(async () => host.Content = await BuildAsync());
            return host;
        }

        private static async Task<Control> BuildAsync() {
            var manager = SpecialEventsManager.Instance;
            try {
                await manager.EnsureLoadedAsync();
            } catch (Exception e) {
                return new TextBlock { Text = "Can’t load special events: " + e.Message, Classes = { "dim" } };
            }

            var filter = new TextBox { PlaceholderText = "Filter: event, car or track", Margin = new Thickness(0, 0, 0, 8) };
            var list = new ListBox { Classes = { "compact" } };
            var summary = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" } };
            var details = new ContentControl();
            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<SpecialEventObject>((x, _) => {
                if (x == null) return new TextBlock();
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                grid.Children.Add(new StackPanel {
                    Spacing = 1, Children = {
                        new TextBlock { Text = x.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = x.CarObject?.DisplayName ?? x.CarId, FontSize = 11, Classes = { "dim" }, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                });
                var place = Place(x.TakenPlace);
                if (place != null) {
                    var badge = new TextBlock { Text = place, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) };
                    Platform.Appearance.Bind(badge, TextBlock.ForegroundProperty, "SystemAccentColor");
                    Grid.SetColumn(badge, 1);
                    grid.Children.Add(badge);
                }
                return grid;
            }, true);

            var all = manager.Enabled.ToList();
            void Fill() {
                var text = filter.Text?.Trim() ?? "";
                bool Has(string s) => s?.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
                var selected = list.SelectedItem as SpecialEventObject;
                var items = all.Where(x => text.Length == 0 || Has(x.DisplayName) || Has(x.CarObject?.DisplayName) || Has(x.TrackObject?.DisplayName))
                        .OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList();
                list.ItemsSource = items;
                list.SelectedItem = selected != null && items.Contains(selected) ? selected
                        : items.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>("Linux.SpecialEvents.Selected")) ?? items.FirstOrDefault();
                var done = all.Count(x => x.TakenPlace >= 1 && x.TakenPlace <= 3);
                summary.Text = (items.Count == all.Count ? $"{all.Count} events" : $"{items.Count} of {all.Count} events") + $" · {done} with a podium";
            }

            filter.TextChanged += (s, e) => Fill();
            list.SelectionChanged += (s, e) => {
                if (list.SelectedItem is SpecialEventObject ev) {
                    ValuesStorage.Set("Linux.SpecialEvents.Selected", ev.Id);
                    details.Content = Details(ev);
                } else {
                    details.Content = null;
                }
            };
            Fill();

            var left = new DockPanel { Width = 320, Margin = new Thickness(0, 0, 16, 0) };
            DockPanel.SetDock(filter, Dock.Top);
            DockPanel.SetDock(summary, Dock.Bottom);
            left.Children.Add(filter);
            left.Children.Add(summary);
            left.Children.Add(list);

            var root = new DockPanel();
            DockPanel.SetDock(left, Dock.Left);
            root.Children.Add(left);
            root.Children.Add(details);
            return root;
        }

        private static string Place(int place) => place == 1 ? "1st" : place == 2 ? "2nd" : place == 3 ? "3rd" : null;

        private static Control Details(SpecialEventObject ev) {
            var panel = new StackPanel { Spacing = 8, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
            panel.Children.Add(new CachedImage { Filename = ev.PreviewImage, DecodeWidth = 900, MaxHeight = 300, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left });

            var go = new Button { Content = "Go", Classes = { "accent", "go" }, VerticalAlignment = VerticalAlignment.Top };
            go.Click += async (s, e) => {
                go.IsEnabled = false;
                try {
                    await ev.GoCommand.ExecuteAsync(null);
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t start the event", ex);
                } finally {
                    go.IsEnabled = true;
                }
            };
            var title = new StackPanel {
                Spacing = 2, Children = {
                    new TextBlock { Text = ev.DisplayName, FontSize = 22, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock {
                        Classes = { "dim" }, TextWrapping = TextWrapping.Wrap,
                        Text = string.Join(" · ", new[] {
                            ev.DisplayType, ev.CarObject?.DisplayName ?? ev.CarId,
                            ev.TrackObject?.LayoutName ?? ev.TrackObject?.DisplayName ?? ev.TrackId,
                            ev.Laps.HasValue ? $"{ev.Laps} laps" : null,
                            ev.OpponentsCount > 0 ? $"{ev.OpponentsCount} opponents" : null,
                            ev.WeatherObject?.DisplayName, ev.DisplayTime
                        }.Where(x => !string.IsNullOrWhiteSpace(x)))
                    }
                }
            };
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            header.Children.Add(title);
            Grid.SetColumn(go, 1);
            header.Children.Add(go);
            panel.Children.Add(header);

            if (!string.IsNullOrWhiteSpace(ev.DisplayDescription)) {
                panel.Children.Add(new TextBlock { Text = ev.DisplayDescription.Trim(), TextWrapping = TextWrapping.Wrap });
            }

            var taken = Place(ev.TakenPlace);
            var result = new TextBlock { Text = taken == null ? "Not finished on the podium yet" : $"Best: {taken} place", FontWeight = FontWeight.SemiBold };
            if (taken != null) Platform.Appearance.Bind(result, TextBlock.ForegroundProperty, "SystemAccentColor");
            panel.Children.Add(result);

            if (ev.AiLevels?.Length > 0) {
                // CM’s difficulty: AC’s AI level for each place target (tyre, time or position goals).
                var levels = new ComboBox { ItemsSource = ev.AiLevels, SelectedItem = ev.SelectedLevel, Width = 180 };
                levels.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<SpecialEventObject.AiLevelEntry>((x, _) =>
                        new TextBlock { Text = x == null ? "" : $"{x.DisplayName} (AI {x.AiLevel}%)" }, true);
                levels.SelectionChanged += (s, e) => {
                    if (levels.SelectedItem is SpecialEventObject.AiLevelEntry level) ev.SelectedLevel = level;
                };
                panel.Children.Add(new StackPanel {
                    Orientation = Orientation.Horizontal, Spacing = 10,
                    Children = { new TextBlock { Text = "Difficulty", VerticalAlignment = VerticalAlignment.Center }, levels }
                });
            }

            var targets = new[] { ("1st", ev.DisplayFirstPlaceTarget), ("2nd", ev.DisplaySecondPlaceTarget), ("3rd", ev.DisplayThirdPlaceTarget) };
            foreach (var (label, target) in targets) {
                if (!string.IsNullOrWhiteSpace(target)) panel.Children.Add(new TextBlock { Text = $"{label} place: {target}", Classes = { "dim" } });
            }
            if (!string.IsNullOrWhiteSpace(ev.DisplayPlaceStats)) {
                panel.Children.Add(new TextBlock { Text = ev.DisplayPlaceStats, Classes = { "dim" }, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            }
            return new ScrollViewer { Content = panel };
        }
    }
}
