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
    /// AC’s own career (content/career, CM’s KunosCareerManager): the series with their progress and requirements, each
    /// series’ events with the place taken, and Go, which starts an event the way CM does (progress is saved by CM’s
    /// shared code after the race, in AC’s career.ini).
    /// </summary>
    public static class CareerPage {
        public static Control Create() {
            var host = new ContentControl();
            Dispatcher.UIThread.Post(async () => host.Content = await BuildAsync());
            return host;
        }

        private static async Task<Control> BuildAsync() {
            var manager = KunosCareerManager.Instance;
            try {
                await manager.EnsureLoadedAsync();
            } catch (Exception e) {
                return new TextBlock { Text = "Can’t load the career: " + e.Message, Classes = { "dim" } };
            }

            var list = new ListBox { Classes = { "compact" } };
            var details = new ContentControl();
            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<KunosCareerObject>((x, _) => {
                if (x == null) return new TextBlock();
                var title = new TextBlock { Text = x.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis };
                var progress = new TextBlock { FontSize = 11, Classes = { "dim" }, Text = Progress(x) };
                var panel = new StackPanel { Spacing = 1, Children = { title, progress } };
                if (!x.IsAvailable) panel.Opacity = 0.5;
                return panel;
            }, true);
            list.SelectionChanged += (s, e) => details.Content = list.SelectedItem is KunosCareerObject c ? Details(c) : null;
            // In AC’s order: series0, series1, series2… (not series10 before series2).
            var items = manager.Enabled.OrderBy(x => int.TryParse(new string(x.Id.Where(char.IsDigit).ToArray()), out var n) ? n : int.MaxValue)
                    .ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList();
            list.ItemsSource = items;
            var selectedId = ValuesStorage.Get<string>("Linux.Career.Selected");
            list.SelectedItem = items.FirstOrDefault(x => x.Id == selectedId) ?? items.FirstOrDefault(x => x.IsAvailable && x.CompletedEvents < x.Events.Count())
                    ?? items.FirstOrDefault();
            list.SelectionChanged += (s, e) => {
                if (list.SelectedItem is KunosCareerObject c) ValuesStorage.Set("Linux.Career.Selected", c.Id);
            };

            var summary = new TextBlock {
                FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" },
                Text = $"{items.Count(x => x.IsAvailable)} of {items.Count} series open"
            };
            var left = new DockPanel { Width = 300, Margin = new Thickness(0, 0, 16, 0) };
            DockPanel.SetDock(summary, Dock.Bottom);
            left.Children.Add(summary);
            left.Children.Add(list);

            var root = new DockPanel();
            DockPanel.SetDock(left, Dock.Left);
            root.Children.Add(left);
            root.Children.Add(details);
            return root;
        }

        private static string Progress(KunosCareerObject c) {
            c.EnsureEventsLoaded();
            var total = c.Events.Count();
            var text = $"{c.DisplayType} · {c.CompletedEvents} of {total} events";
            if (!c.IsAvailable) text += " · locked";
            return text;
        }

        private static Control Details(KunosCareerObject c) {
            c.EnsureEventsLoaded();
            var panel = new StackPanel { Spacing = 8, MaxWidth = 960, HorizontalAlignment = HorizontalAlignment.Left };
            panel.Children.Add(new TextBlock { Text = c.DisplayName, FontSize = 22, FontWeight = FontWeight.Bold });
            panel.Children.Add(new TextBlock { Text = Progress(c), Classes = { "dim" } });
            if (!c.IsAvailable && !string.IsNullOrWhiteSpace(c.DisplayRequired)) {
                var required = new TextBlock { Text = "Needs: " + c.DisplayRequired, TextWrapping = TextWrapping.Wrap };
                Platform.Appearance.Bind(required, TextBlock.ForegroundProperty, "SystemAccentColor");
                panel.Children.Add(required);
            }
            if (!string.IsNullOrWhiteSpace(c.Description)) {
                panel.Children.Add(new TextBlock { Text = c.Description.Trim(), TextWrapping = TextWrapping.Wrap, MaxWidth = 900 });
            }
            if (c.Type == KunosCareerObjectType.Championship) {
                if (!string.IsNullOrWhiteSpace(c.DisplayChampionshipGoal)) {
                    panel.Children.Add(new TextBlock { Text = "Goal: " + c.DisplayChampionshipGoal, Classes = { "dim" } });
                }
                var standings = c.ChampionshipDrivers?.OrderByDescending(x => x.Points).Take(10).ToList();
                if (standings?.Count > 0 && c.CompletedEvents > 0) {
                    panel.Children.Add(new TextBlock { Text = "Standings", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
                    var place = 0;
                    foreach (var driver in standings) {
                        place++;
                        var line = new TextBlock { Text = $"{place}. {(driver.IsPlayer ? "You" : driver.Name)} — {driver.Points} points" };
                        if (driver.IsPlayer) line.FontWeight = FontWeight.SemiBold;
                        panel.Children.Add(line);
                    }
                }
            } else {
                // AC’s medals: gold for 1st, silver for 2nd, bronze for 3rd; a series asks for some of them.
                var goals = string.Join(", ", new[] {
                    c.FirstPlacesGoal > 0 ? $"{c.FirstPlacesGoal} gold" : null,
                    c.SecondPlacesGoal > 0 ? $"{c.SecondPlacesGoal} silver" : null,
                    c.ThirdPlacesGoal > 0 ? $"{c.ThirdPlacesGoal} bronze" : null
                }.Where(x => x != null));
                panel.Children.Add(new TextBlock {
                    Text = $"Medals: {c.FirstPlaces} gold, {c.SecondPlaces} silver, {c.ThirdPlaces} bronze" + (goals.Length > 0 ? $" · needed: {goals}" : ""),
                    Classes = { "dim" }
                });
            }

            panel.Children.Add(new TextBlock { Text = "Events", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            foreach (var ev in c.Events.OrderBy(x => x.EventNumber)) {
                panel.Children.Add(EventRow(c, ev));
            }

            return new ScrollViewer { Content = panel };
        }

        private static Control EventRow(KunosCareerObject career, KunosCareerEventObject ev) {
            var track = ev.TrackObject;
            var car = ev.CarObject;
            var title = new TextBlock { Text = $"{ev.EventNumber + 1}. {ev.DisplayName}", FontWeight = FontWeight.SemiBold };
            var subtitle = new TextBlock {
                Classes = { "dim" }, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Text = string.Join(" · ", new[] {
                    ev.DisplayType, car?.DisplayName ?? ev.CarId, track?.LayoutName ?? track?.DisplayName ?? ev.TrackId,
                    ev.Laps.HasValue ? $"{ev.Laps} laps" : null, ev.OpponentsCount > 0 ? $"{ev.OpponentsCount} opponents" : null
                }.Where(x => !string.IsNullOrWhiteSpace(x)))
            };
            var place = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 90 };
            var taken = ev.TakenPlace;
            if (taken > 0 && taken < AcManager.Tools.Data.GameSpecific.PlaceConditions.UnremarkablePlace) {
                place.Text = taken == 1 ? "1st place" : taken == 2 ? "2nd place" : "3rd place";
                Platform.Appearance.Bind(place, TextBlock.ForegroundProperty, "SystemAccentColor");
            } else if (ev.IsPassed) {
                place.Text = "Done";
            }

            var go = new Button { Content = "Go", Classes = { "accent" }, IsEnabled = ev.IsAvailable && career.IsAvailable };
            ToolTip.SetTip(go, ev.IsAvailable ? "Start this event" : "Finish the events before it first");
            go.Click += async (s, e) => {
                go.IsEnabled = false;
                try {
                    await ev.GoCommand.ExecuteAsync();
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t start the event", ex);
                } finally {
                    go.IsEnabled = ev.IsAvailable;
                }
            };

            var preview = new CachedImage { Filename = ev.PreviewImage, DecodeWidth = 200, Width = 120, Height = 68, Stretch = Stretch.UniformToFill };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
            var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0), Children = { title, subtitle } };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(place, 2);
            Grid.SetColumn(go, 3);
            go.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(preview);
            grid.Children.Add(text);
            grid.Children.Add(place);
            grid.Children.Add(go);
            if (!ev.IsAvailable) text.Opacity = 0.6;
            return new Border { Classes = { "panel" }, Padding = new Thickness(8), Child = grid };
        }
    }
}
