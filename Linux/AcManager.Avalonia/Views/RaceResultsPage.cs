using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AcManager.Avalonia.Platform;
using AcManager.Tools.Managers;
using AcManager.Tools.Profile;
using AcTools.DataFile;
using AcTools.Processes;
using AcTools.Utils;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Newtonsoft.Json.Linq;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CM’s race results history (RaceResultsStorage): every finished session’s race_out.json, with the race.ini it ran
    /// with, kept in CM’s Progress/Sessions folder (as many as the “race results limit” setting allows).
    /// </summary>
    public static class RaceResultsPage {
        private sealed class Entry {
            public string Filename;
            public DateTime Date;
            public Game.Result Result;
            public IniFile RaceIni;
            public string Title, Subtitle;
        }

        public static Control Create() {
            var list = new ListBox { Classes = { "compact" } };
            var filter = new TextBox { PlaceholderText = "Filter: car, track or mode", Margin = new Thickness(0, 0, 0, 8) };
            var summary = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" }, TextWrapping = TextWrapping.Wrap };
            var details = new ContentControl();
            var entries = new List<Entry>();

            void Fill() {
                var text = filter.Text?.Trim() ?? "";
                var items = entries.Where(x => text.Length == 0 || (x.Title + " " + x.Subtitle).IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
                list.ItemsSource = items;
                // Screenshots: ACTOOLS_SCREENSHOT_SUBPAGE=<n> picks the nth result.
                list.SelectedItem = int.TryParse(Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SUBPAGE"), out var n) && n < items.Count
                        ? items[n] : items.FirstOrDefault();
                summary.Text = $"{entries.Count} results · {RaceResultsStorage.Instance.SessionsDirectory}";
            }

            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<Entry>((e, _) => new StackPanel {
                Children = {
                    new TextBlock { Text = e?.Title, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = e?.Subtitle, FontSize = 11, Classes = { "dim" }, TextTrimming = TextTrimming.CharacterEllipsis }
                }
            });
            list.SelectionChanged += (s, e) => details.Content = list.SelectedItem is Entry entry ? Details(entry) : null;
            filter.TextChanged += (s, e) => Fill();

            Dispatcher.UIThread.Post(async () => {
                await CarsManager.Instance.EnsureLoadedAsync();
                await TracksManager.Instance.EnsureLoadedAsync();
                entries.Clear();
                entries.AddRange(await System.Threading.Tasks.Task.Run(() => Load()));
                Fill();
            });

            var open = new Button { Content = "Open folder", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
            open.Click += (s, e) => {
                var directory = RaceResultsStorage.Instance.SessionsDirectory;
                if (directory != null && Directory.Exists(directory)) AcManager.Tools.Helpers.WindowsHelper.ViewDirectory(directory);
            };

            var left = new DockPanel();
            DockPanel.SetDock(filter, Dock.Top);
            DockPanel.SetDock(open, Dock.Bottom);
            DockPanel.SetDock(summary, Dock.Bottom);
            left.Children.Add(filter);
            left.Children.Add(open);
            left.Children.Add(summary);
            left.Children.Add(list);

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("320,16,*") };
            grid.Children.Add(left);
            var scroll = new ScrollViewer { Content = details };
            Grid.SetColumn(scroll, 2);
            grid.Children.Add(scroll);
            return grid;
        }

        private static List<Entry> Load() {
            var directory = RaceResultsStorage.Instance.SessionsDirectory;
            if (directory == null || !Directory.Exists(directory)) return new List<Entry>();
            return new DirectoryInfo(directory).GetFiles("*.json").OrderByDescending(x => x.LastWriteTime).Select(file => {
                try {
                    var json = JObject.Parse(File.ReadAllText(file.FullName));
                    var entry = new Entry {
                        Filename = file.FullName,
                        Date = file.LastWriteTime,
                        Result = json.ToObject<Game.Result>(),
                        RaceIni = IniFile.Parse((string)json[RaceResultsStorage.KeyRaceIni] ?? "")
                    };
                    var properties = CreateProperties(entry);
                    entry.Title = AvaloniaGameUi.DescribeSetup(properties) ?? file.Name;
                    var online = entry.RaceIni["REMOTE"].GetBool("ACTIVE", false) ? entry.RaceIni["REMOTE"].GetNonEmpty("SERVER_NAME") : null;
                    entry.Subtitle = $"{file.LastWriteTime:g} · {AvaloniaGameUi.DescribeMode(properties)}{(online != null ? " · " + online : "")}";
                    return entry;
                } catch (Exception e) {
                    FirstFloor.ModernUI.Helpers.Logging.Warning($"{file.Name}: {e.Message}");
                    return null;
                }
            }).Where(x => x != null).ToList();
        }

        /// <summary>What AvaloniaGameUi needs to describe a result: car, track and mode, from the saved race.ini and results.</summary>
        private static Game.StartProperties CreateProperties(Entry entry) {
            var race = entry.RaceIni["RACE"];
            // AC’s own results first; the race.ini fills in the layout when it’s for the same track.
            var trackId = entry.Result?.TrackId ?? race.GetNonEmpty("TRACK");
            var basic = new Game.BasicProperties {
                CarId = entry.Result?.Players?.FirstOrDefault()?.CarId ?? race.GetNonEmpty("MODEL"),
                TrackId = trackId,
                TrackConfigurationId = string.Equals(race.GetNonEmpty("TRACK"), trackId, StringComparison.OrdinalIgnoreCase) ? race.GetNonEmpty("CONFIG_TRACK") : null
            };

            Game.BaseModeProperties mode;
            var types = entry.Result?.Sessions?.Select(x => x.Type).ToList() ?? new List<Game.SessionType>();
            if (entry.RaceIni["REMOTE"].GetBool("ACTIVE", false)) mode = new Game.OnlineProperties();
            else if (types.Contains(Game.SessionType.Drag)) mode = new Game.DragProperties();
            else if (types.Contains(Game.SessionType.Drift)) mode = new Game.DriftProperties();
            else if (types.Contains(Game.SessionType.TimeAttack)) mode = new Game.TimeAttackProperties();
            else if (types.Contains(Game.SessionType.Hotlap)) mode = new Game.HotlapProperties();
            else if (types.Contains(Game.SessionType.Race)) {
                mode = types.Contains(Game.SessionType.Qualification) ? new Game.WeekendProperties() : (Game.BaseModeProperties)new Game.RaceProperties();
            } else if (entry.Result?.Players?.Length > 1) mode = new Game.TrackdayProperties();
            else mode = new Game.PracticeProperties();

            return new Game.StartProperties { BasicProperties = basic, ModeProperties = mode };
        }

        private static Control Details(Entry entry) {
            var body = RaceResultWindow.BuildBody(CreateProperties(entry), entry.Result, null);
            body.Margin = new Thickness(0, 0, 16, 16);
            body.Children.Insert(1, new TextBlock { Text = $"{entry.Date:F} · {Path.GetFileName(entry.Filename)}", Classes = { "dim" }, FontSize = 12 });
            return body;
        }
    }
}
