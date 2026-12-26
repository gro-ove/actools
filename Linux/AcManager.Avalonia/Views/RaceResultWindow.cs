using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Avalonia.Platform;
using AcManager.Tools.Managers;
using AcManager.Tools.SemiGui;
using AcTools.Processes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Views {
    /// <summary>Results of a finished session: standings for each session, the player’s laps, and the replay.</summary>
    public class RaceResultWindow : Window {
        private static IBrush Accent => Platform.Appearance.AccentBrush;
        private static IBrush Dim => Platform.Appearance.Brush("CmDimTextBrush");

        /// <summary>The last window shown, for screenshots.</summary>
        internal static RaceResultWindow Last { get; private set; }

        public static void Show(Game.StartProperties properties, Game.Result result, ReplayHelper replay) {
            var window = new RaceResultWindow(properties, result, replay);
            Last = window;
            var owner = MainWindow.Instance;
            if (owner != null && owner.IsVisible) window.Show(owner);
            else window.Show();
        }

        private RaceResultWindow(Game.StartProperties properties, Game.Result result, ReplayHelper replay) {
            Title = "Results";
            Width = 760;
            Height = 620;
            MinWidth = 520;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Platform.Appearance.Brush("CmWindowBrush");

            var body = BuildBody(properties, result, replay);

            var close = new Button { Content = "Close", IsDefault = true, IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right };
            close.Click += (s, e) => Close();
            Content = new DockPanel {
                Children = {
                    new Border { [DockPanel.DockProperty] = Dock.Bottom, Padding = new Thickness(24, 12), Child = close },
                    new ScrollViewer { Content = body }
                }
            };
        }

        /// <summary>The results themselves (mode, sessions, standings, laps, replay), also used by the race results history.</summary>
        internal static StackPanel BuildBody(Game.StartProperties properties, Game.Result result, ReplayHelper replay) {
            var body = new StackPanel { Spacing = 18, Margin = new Thickness(24) };
            body.Children.Add(new StackPanel {
                Spacing = 2,
                Children = {
                    new TextBlock { Text = AvaloniaGameUi.DescribeMode(properties), FontSize = 26, FontWeight = FontWeight.Light },
                    new TextBlock { Text = AvaloniaGameUi.DescribeSetup(properties) ?? "", Foreground = Dim }
                }
            });

            var extras = BuildExtras(result);
            if (extras != null) body.Children.Add(extras);

            var sessions = result?.Sessions ?? new Game.ResultSession[0];
            if (sessions.Length == 0) {
                body.Children.Add(new TextBlock { Text = "No sessions were completed.", Foreground = Dim });
            }

            // Last session first: for a weekend that’s the race.
            foreach (var session in sessions.Reverse()) {
                body.Children.Add(BuildSession(result, session));
            }

            if (replay?.IsAvailable == true) {
                body.Children.Add(BuildReplay(replay));
            }
            return body;
        }

        /// <summary>Drift points, drag wins and time attack points: these modes report through “extras”.</summary>
        private static Control BuildExtras(Game.Result result) {
            var tiles = new WrapPanel { ItemSpacing = 12, LineSpacing = 12 };
            void Tile(string label, string value) => tiles.Children.Add(new Border {
                Classes = { "panel" }, Padding = new Thickness(14, 8), Background = Platform.Appearance.Brush("CmDialogBrush"),
                Child = new StackPanel {
                    Children = {
                        new TextBlock { Text = label, Foreground = Dim },
                        new TextBlock { Text = value, FontSize = 22, FontWeight = FontWeight.SemiBold }
                    }
                }
            });

            if (result?.GetExtraByType<Game.ResultExtraDrift>(out var drift) == true) {
                Tile("Points", drift.Points.ToString("N0"));
                Tile("Best combo", $"×{drift.MaxCombo}");
                Tile("Level", drift.MaxLevel.ToString());
            }
            if (result?.GetExtraByType<Game.ResultExtraDrag>(out var drag) == true) {
                Tile("Won", $"{drag.Wins} of {drag.Runs}");
                if (drag.ReactionTime > TimeSpan.Zero) Tile("Best reaction", $"{drag.ReactionTime.TotalSeconds:0.000} s");
            }
            if (result?.GetExtraByType<Game.ResultExtraTimeAttack>(out var timeAttack) == true) {
                Tile("Points", timeAttack.Points.ToString("N0"));
            }
            return tiles.Children.Count == 0 ? null : tiles;
        }

        private static string FormatTime(TimeSpan time) {
            if (time <= TimeSpan.Zero) return "—";
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss\.fff")
                    : time.TotalMinutes >= 1 ? time.ToString(@"m\:ss\.fff") : time.ToString(@"s\.fff");
        }

        private static string PlayerName(Game.Result result, int car) {
            var name = result.Players?.ElementAtOrDefault(car)?.Name;
            return string.IsNullOrWhiteSpace(name) ? $"Car {car + 1}" : name;
        }

        private static string CarName(Game.Result result, int car) {
            var id = result.Players?.ElementAtOrDefault(car)?.CarId;
            return id == null ? "" : CarsManager.Instance.GetById(id)?.DisplayName ?? id;
        }

        private static TimeSpan BestLap(Game.ResultSession session, int car) {
            var best = session.BestLaps?.Where(x => x.CarNumber == car).Select(x => x.Time).Where(x => x > TimeSpan.Zero).ToList();
            return best == null || best.Count == 0 ? TimeSpan.Zero : best.Min();
        }

        private static int LapsDone(Game.ResultSession session, int car) {
            var total = session.LapsTotalPerCar?.ElementAtOrDefault(car);
            return total > 0 ? total.Value : session.Laps?.Count(x => x.CarNumber == car) ?? 0;
        }

        private static IEnumerable<int> Standings(Game.Result result, Game.ResultSession session) {
            var count = result.Players?.Length ?? 1;
            if (session.Type == Game.SessionType.Race && session.CarPerTakenPlace?.Length > 0) {
                return session.CarPerTakenPlace.Concat(Enumerable.Range(0, count).Except(session.CarPerTakenPlace));
            }
            // Other sessions: by best lap, cars without a lap last.
            return Enumerable.Range(0, count).OrderBy(x => BestLap(session, x) <= TimeSpan.Zero ? 1 : 0)
                             .ThenBy(x => BestLap(session, x));
        }

        private static Control BuildSession(Game.Result result, Game.ResultSession session) {
            var panel = new StackPanel { Spacing = 8 };
            var header = session.Name ?? session.Type.ToString();
            if (session.Type == Game.SessionType.Race && session.LapsCount > 0) header += $" · {session.LapsCount} laps";
            panel.Children.Add(new TextBlock { Text = header, FontSize = 18, FontWeight = FontWeight.SemiBold });

            var standings = Standings(result, session).ToList();
            var multiplayer = standings.Count > 1;
            var overall = session.BestLaps?.Where(x => x.Time > TimeSpan.Zero).Select(x => x.Time).DefaultIfEmpty().Min() ?? TimeSpan.Zero;

            if (multiplayer) {
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,*,*,60,100") };
                AddRow(grid, 0, Dim, "#", "Driver", "Car", "Laps", "Best lap");
                for (var i = 0; i < standings.Count; i++) {
                    var car = standings[i];
                    var best = BestLap(session, car);
                    var row = AddRow(grid, i + 1, car == 0 ? Accent : null, (i + 1).ToString(), PlayerName(result, car), CarName(result, car),
                            LapsDone(session, car).ToString(), FormatTime(best));
                    if (best > TimeSpan.Zero && best == overall) row[4].FontWeight = FontWeight.Bold;
                }
                panel.Children.Add(grid);
            }

            // The player’s own laps with sectors.
            var laps = session.Laps?.Where(x => x.CarNumber == 0).ToList() ?? new List<Game.ResultLap>();
            if (laps.Count > 0) {
                if (multiplayer) panel.Children.Add(new TextBlock { Text = "Your laps", Foreground = Dim, Margin = new Thickness(0, 6, 0, 0) });
                var sectors = laps.Max(x => x.SectorsTime?.Length ?? 0);
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,100" + string.Concat(Enumerable.Repeat(",90", sectors)) + ",60,*") };
                var headers = new List<string> { "Lap", "Time" };
                headers.AddRange(Enumerable.Range(1, sectors).Select(x => $"S{x}"));
                headers.Add("Cuts");
                headers.Add("Tyres");
                AddRow(grid, 0, Dim, headers.ToArray());
                var bestTime = laps.Where(x => x.Cuts == 0 && x.Time > TimeSpan.Zero).Select(x => x.Time).DefaultIfEmpty().Min();
                for (var i = 0; i < laps.Count; i++) {
                    var lap = laps[i];
                    var cells = new List<string> { (i + 1).ToString(), FormatTime(lap.Time) };
                    cells.AddRange(Enumerable.Range(0, sectors).Select(x => FormatTime(lap.SectorsTime?.ElementAtOrDefault(x) ?? TimeSpan.Zero)));
                    cells.Add(lap.Cuts == 0 ? "" : lap.Cuts.ToString());
                    cells.Add(lap.TyresShortName ?? "");
                    var row = AddRow(grid, i + 1, lap.Cuts > 0 ? Dim : null, cells.ToArray());
                    if (lap.Time == bestTime && bestTime > TimeSpan.Zero) {
                        row[1].Foreground = Accent;
                        row[1].FontWeight = FontWeight.Bold;
                    }
                }
                panel.Children.Add(grid);
            } else if (!multiplayer) {
                panel.Children.Add(new TextBlock { Text = "No laps completed.", Foreground = Dim });
            }

            return panel;
        }

        private static TextBlock[] AddRow(Grid grid, int index, IBrush foreground, params string[] cells) {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var blocks = new TextBlock[cells.Length];
            for (var i = 0; i < cells.Length; i++) {
                var block = new TextBlock {
                    Text = cells[i], Margin = new Thickness(0, 3, 12, 3), TextTrimming = TextTrimming.CharacterEllipsis,
                    [Grid.RowProperty] = index, [Grid.ColumnProperty] = i
                };
                if (foreground != null) block.Foreground = foreground;
                grid.Children.Add(block);
                blocks[i] = block;
            }
            return blocks;
        }

        private static Control BuildReplay(ReplayHelper replay) {
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock { Text = "Replay", FontSize = 18, FontWeight = FontWeight.SemiBold });

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            var name = new TextBox { Text = replay.Name, Width = 360, IsEnabled = replay.IsRenameable };
            name.LostFocus += (s, e) => {
                if (!string.IsNullOrWhiteSpace(name.Text)) replay.Name = name.Text;
                name.Text = replay.Name;
            };
            var keep = new CheckBox { Content = "Keep", IsChecked = replay.IsKept, VerticalAlignment = VerticalAlignment.Center };
            keep.IsCheckedChanged += (s, e) => {
                if (keep.IsChecked != replay.IsKept) replay.IsKept = keep.IsChecked == true;
                keep.IsChecked = replay.IsKept;
            };
            var play = new Button { Content = "Watch" };
            play.Click += async (s, e) => {
                (TopLevel.GetTopLevel(play) as RaceResultWindow)?.Close();
                await replay.Play();
            };
            row.Children.Add(name);
            row.Children.Add(keep);
            row.Children.Add(play);
            panel.Children.Add(row);
            panel.Children.Add(new TextBlock {
                Text = replay.IsRenameable ? "AC overwrites its last replay with the next session unless it’s kept." : "Saved by AC’s replay autosave.",
                Foreground = Dim, TextWrapping = TextWrapping.Wrap
            });
            return panel;
        }
    }
}
