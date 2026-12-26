using System;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Data;
using AcManager.Tools.GameProperties;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcManager.Tools.SemiGui;
using AcTools.Processes;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CM’s user championships (Documents/Assetto Corsa/champs, CM’s UserChampionshipsManager, the same files as CM on
    /// Windows): rounds with their conditions and the place taken, standings, the player’s car, and Go for the next
    /// round. Points and progress are saved by CM’s shared code after the race.
    /// </summary>
    public static class ChampionshipsPage {
        private static Action _refresh;

        public static Control Create() {
            var host = new ContentControl();
            _refresh = () => Dispatcher.UIThread.Post(async () => host.Content = await BuildAsync());
            _refresh();
            return host;
        }

        /// <summary>CM’s “new championship” (its default file), opened in the editor.</summary>
        private static void CreateNew() {
            try {
                var created = UserChampionshipsManager.Instance.AddNew() as UserChampionshipObject;
                if (created == null) return;
                ValuesStorage.Set("Linux.Championships.Selected", created.Id);
                Edit(created);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t create a championship", e);
            }
        }

        private static void Edit(UserChampionshipObject c) {
            var window = MainWindow.Instance;
            if (window == null) return;
            Controls.ChampionshipEditor editor = null;
            editor = new Controls.ChampionshipEditor(c, () => {
                window.ShowEditor(null);
                if (c.Changed) {
                    // Unsaved changes are dropped, as CM does when leaving an edited object without saving.
                    c.ReloadJsonData();
                    c.ReloadExtendedData();
                }
                _refresh?.Invoke();
            }) { Margin = new Thickness(20) };
            window.ShowEditor(editor);
            if (Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_SAVE") != null) {
                Dispatcher.UIThread.Post(() => {
                    if (Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_SAVE") == "fill") editor.TestFill();
                    else editor.Save();
                }, DispatcherPriority.Background);
            }
        }

        private static Control NewButton() {
            var button = new Button { Content = "New championship" };
            button.Click += (s, e) => CreateNew();
            return button;
        }

        private static async Task<Control> BuildAsync() {
            var manager = UserChampionshipsManager.Instance;
            try {
                await manager.EnsureLoadedAsync();
            } catch (Exception e) {
                return new TextBlock { Text = "Can’t load championships: " + e.Message, Classes = { "dim" } };
            }

            var items = manager.Enabled.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_NEW") != null && !_testCreated) {
                _testCreated = true;
                Dispatcher.UIThread.Post(CreateNew, DispatcherPriority.Background);
            }
            if (items.Count == 0) {
                return new StackPanel {
                    Spacing = 10,
                    Children = {
                        new TextBlock {
                            Text = "No championships yet. CM’s championships are files in Documents/Assetto Corsa/champs (in AC’s Proton "
                                    + "prefix); ones made with CM on Windows, or downloaded, show here too.",
                            TextWrapping = TextWrapping.Wrap, MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left, Classes = { "dim" }
                        },
                        NewButton()
                    }
                };
            }

            var list = new ListBox { Classes = { "compact" }, ItemsSource = items };
            var details = new ContentControl();
            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<UserChampionshipObject>((x, _) => x == null ? new TextBlock() :
                    new StackPanel {
                        Spacing = 1,
                        Children = {
                            new TextBlock { Text = x.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { FontSize = 11, Classes = { "dim" }, Text = Progress(x) }
                        }
                    }, true);
            UserChampionshipObject shown = null;
            var refreshQueued = false;
            void OnShownChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
                // After a race CM’s shared code updates points and places: redraw once for the batch of changes.
                if (refreshQueued || e.PropertyName != nameof(UserChampionshipObject.CompletedEvents)
                        && e.PropertyName != nameof(UserChampionshipObject.ChampionshipPoints)
                        && e.PropertyName != nameof(UserChampionshipObject.CurrentRound)
                        && e.PropertyName != nameof(UserChampionshipObject.UserCar)) return;
                refreshQueued = true;
                Dispatcher.UIThread.Post(() => {
                    refreshQueued = false;
                    if (shown != null) details.Content = Details(shown);
                }, DispatcherPriority.Background);
            }
            list.SelectionChanged += (s, e) => {
                if (!(list.SelectedItem is UserChampionshipObject c)) return;
                if (shown != null) shown.PropertyChanged -= OnShownChanged;
                shown = c;
                c.PropertyChanged += OnShownChanged;
                details.Content = Details(c);
                ValuesStorage.Set("Linux.Championships.Selected", c.Id);
            };
            var selectedId = Environment.GetEnvironmentVariable("ACTOOLS_CHAMP") ?? ValuesStorage.Get<string>("Linux.Championships.Selected");
            list.SelectedItem = items.FirstOrDefault(x => x.Id == selectedId || x.Id == selectedId + UserChampionshipObject.FileExtension)
                    ?? items.FirstOrDefault();

            var left = new DockPanel { Width = 300, Margin = new Thickness(0, 0, 16, 0) };
            var newButton = NewButton();
            newButton.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(newButton, Dock.Bottom);
            left.Children.Add(newButton);
            left.Children.Add(list);
            if (Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_EDIT") != null && !_testCreated && list.SelectedItem is UserChampionshipObject toEdit) {
                _testCreated = true;
                Dispatcher.UIThread.Post(() => Edit(toEdit), DispatcherPriority.Background);
            }
            var root = new DockPanel();
            DockPanel.SetDock(left, Dock.Left);
            root.Children.Add(left);
            root.Children.Add(new ScrollViewer { Content = details });
            return root;
        }

        private static bool _testCreated;

        private static int RoundsCount(UserChampionshipObject c) => c.ExtendedRounds.Count;

        private static string Progress(UserChampionshipObject c) {
            var text = $"{c.CompletedEvents} of {RoundsCount(c)} rounds";
            if (c.IsStarted) text += $" · P{c.ChampionshipPlace}, {c.ChampionshipPoints} pts";
            if (c.IsFinished) text += " · finished";
            return text;
        }

        private static TextBlock Dim(string text, double size = 12) => new TextBlock {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Classes = { "dim" }
        };

        private static Control Details(UserChampionshipObject c) {
            var panel = new StackPanel { Spacing = 8, MaxWidth = 960, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 16, 16) };
            panel.Children.Add(new TextBlock { Text = c.DisplayName, FontSize = 22, FontWeight = FontWeight.Bold });
            var by = new[] { c.Difficulty, string.IsNullOrWhiteSpace(c.Author) ? null : "by " + c.Author, c.Version }.Where(x => !string.IsNullOrWhiteSpace(x));
            panel.Children.Add(Dim(string.Join(" · ", new[] { Progress(c) }.Concat(by))));
            if (!string.IsNullOrWhiteSpace(c.Description)) panel.Children.Add(new TextBlock { Text = c.Description, TextWrapping = TextWrapping.Wrap });

            // The player’s car (some championships offer a choice).
            var carRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            carRow.Children.Add(new TextBlock { Text = "Your car", VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } });
            if (c.PlayerCarEntries.Count > 1) {
                var cars = new ComboBox {
                    ItemsSource = c.PlayerCarEntries, SelectedItem = c.UserCar, MinWidth = 260,
                    ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<UserChampionshipObject.PlayerCarEntry>((x, _) =>
                            new TextBlock { Text = x == null ? "" : CarName(x) })
                };
                global::Avalonia.Automation.AutomationProperties.SetName(cars, "Your car");
                cars.SelectionChanged += (s, e) => {
                    if (cars.SelectedItem is UserChampionshipObject.PlayerCarEntry entry) c.UserCar = entry;
                };
                cars.IsEnabled = !c.IsStarted; // as CM: the car is fixed once the championship started
                carRow.Children.Add(cars);
            } else {
                carRow.Children.Add(new TextBlock { Text = c.UserCar == null ? "none" : CarName(c.UserCar), VerticalAlignment = VerticalAlignment.Center });
            }
            panel.Children.Add(carRow);

            var rules = c.Rules;
            panel.Children.Add(Dim($"Practice {Minutes(rules.Practice)} · qualifying {Minutes(rules.Qualifying)} · points: "
                    + string.Join(", ", rules.Points ?? new int[0]) + (rules.Penalties ? " · penalties" : "")
                    + $" · AI {c.UserAiLevelDisplay} · {c.Drivers.Count} drivers"));

            // Rounds.
            panel.Children.Add(new TextBlock { Text = "Rounds", FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
            var current = c.CurrentRound;
            foreach (var round in c.ExtendedRounds) {
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,*,Auto,Auto"), ColumnSpacing = 10 };
                var trackName = round.Track?.Name ?? round.TrackId;
                var conditions = $"{round.LapsCount} laps · {FormatTime(round.Time)} · {round.Temperature:F0}°C · "
                        + (WeatherTypeWrapped.UnwrapDisplayName(round.Weather) ?? round.WeatherId) + $" · {round.TrackProperties?.Name}";
                var number = new TextBlock { Text = (round.Index + 1).ToString(), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
                var info = new StackPanel { Children = { new TextBlock { Text = trackName, TextTrimming = TextTrimming.CharacterEllipsis }, Dim(conditions, 11) } };
                var place = new TextBlock {
                    VerticalAlignment = VerticalAlignment.Center,
                    Text = round.IsPassed ? $"P{round.TakenPlace}" : round == current ? "next" : ""
                };
                Grid.SetColumn(info, 1);
                Grid.SetColumn(place, 2);
                grid.Children.Add(number);
                grid.Children.Add(info);
                grid.Children.Add(place);
                if (round == current && round.IsAvailable) {
                    var go = new Button { Content = c.IsStarted ? "Go (next round)" : "Go", Classes = { "accent" } };
                    go.Click += async (s, e) => {
                        go.IsEnabled = false;
                        try {
                            await GoAsync(c);
                        } finally {
                            go.IsEnabled = true;
                        }
                    };
                    Grid.SetColumn(go, 3);
                    grid.Children.Add(go);
                }
                if (!round.IsAvailable && !round.IsPassed) grid.Opacity = 0.6;
                panel.Children.Add(grid);
            }
            if (c.RealConditions) {
                panel.Children.Add(Dim("This championship asks for real conditions; on Linux the rounds’ own conditions are used for now."));
            }

            // Standings.
            panel.Children.Add(new TextBlock { Text = "Standings", FontSize = 16, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
            var position = 0;
            foreach (var driver in c.Drivers.OrderByDescending(x => x.Points).ThenBy(x => x.IsPlayer ? 0 : 1)) {
                position++;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("32,220,*,60"), ColumnSpacing = 10 };
                var name = new TextBlock { Text = driver.IsPlayer ? $"{SettingsHolder.Drive.PlayerName ?? "You"} (you)" : driver.Name, TextTrimming = TextTrimming.CharacterEllipsis };
                if (driver.IsPlayer) name.FontWeight = FontWeight.SemiBold;
                var car = Dim(driver.CarObject?.DisplayName ?? driver.CarId);
                car.TextTrimming = TextTrimming.CharacterEllipsis;
                var points = new TextBlock { Text = driver.Points.ToString(), HorizontalAlignment = HorizontalAlignment.Right };
                Grid.SetColumn(name, 1);
                Grid.SetColumn(car, 2);
                Grid.SetColumn(points, 3);
                row.Children.Add(new TextBlock { Text = position.ToString() });
                row.Children.Add(name);
                row.Children.Add(car);
                row.Children.Add(points);
                panel.Children.Add(row);
            }

            var edit = new Button { Content = "Edit championship", Margin = new Thickness(0, 8, 0, 0) };
            ToolTip.SetTip(edit, "Rounds, opponents, rules and points, as CM’s editor");
            edit.Click += (s, e) => Edit(c);
            panel.Children.Add(edit);

            if (c.IsStarted) {
                var reset = new Button { Content = "Reset progress", Margin = new Thickness(0, 8, 0, 0) };
                reset.Click += (s, e) => {
                    if (FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                            "Reset this championship’s progress? Points and places are cleared.", "Reset progress",
                            System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) return;
                    c.ChampionshipResetCommand.Execute();
                };
                panel.Children.Add(reset);
            }
            return panel;
        }

        private static string CarName(UserChampionshipObject.PlayerCarEntry entry) {
            return (entry.Car?.DisplayName ?? entry.CarId) + (entry.CarSkin != null ? $" · {entry.CarSkin.DisplayName}" : "");
        }

        private static string Minutes(int minutes) => minutes <= 0 ? "off" : $"{minutes} min";

        private static string FormatTime(int seconds) => $"{seconds / 3600:00}:{seconds / 60 % 60:00}";

        /// <summary>The next round’s start, as CM’s championship page builds it (without real conditions).</summary>
        public static Game.StartProperties CreateStartProperties(UserChampionshipObject c, Game.AssistsProperties assists) {
            var round = c.CurrentRound;
            if (round?.IsAvailable != true) throw new InformativeException("Nothing to start", "This championship has no round left.");
            var userCar = c.UserCar ?? throw new InformativeException("Can’t start the race", "No car selected.");

            var time = PatchHelper.ClampTime(round.Time);
            var temperature = round.Temperature;
            var weather = WeatherTypeWrapped.Unwrap(round.Weather, time, temperature);
            var conditions = new Game.ConditionProperties {
                AmbientTemperature = temperature,
                RoadTemperature = Game.ConditionProperties.GetRoadTemperature(time, temperature, weather?.TemperatureCoefficient ?? 0d),
                CloudSpeed = 1d,
                SunAngle = Game.ConditionProperties.GetSunAngle(time),
                TimeMultiplier = c.TimeMultiplier,
                WeatherName = weather?.Id ?? round.WeatherId
            };

            var multiplier = SettingsHolder.Drive.KunosCareerUserAiLevel ? c.UserAiLevelMultiplier : 1d;
            var trackId = round.TrackId.Split('/');
            return new Game.StartProperties(new Game.BasicProperties {
                CarId = userCar.CarId,
                CarSkinId = userCar.CarSkinId,
                TrackId = trackId[0],
                TrackConfigurationId = trackId.ArrayElementAtOrDefault(1)
            }, assists, conditions, round.TrackProperties.Properties, new Game.WeekendProperties {
                AiLevel = 100,
                RaceLaps = round.LapsCount,
                PracticeDuration = c.Rules.Practice,
                QualificationDuration = c.Rules.Qualifying,
                JumpStartPenalty = c.Rules.JumpStartPenalty,
                Penalties = c.Rules.Penalties,
                BotCars = c.Drivers.Where(x => !x.IsPlayer).Select(x => new Game.AiCar {
                    AiLevel = (x.AiLevel * multiplier).Clamp(25, 100),
                    AiAggression = (x.AiAggression * multiplier).Clamp(0, 100),
                    Ballast = x.Ballast,
                    Restrictor = x.Restrictor,
                    CarId = x.CarId,
                    SkinId = x.SkinId,
                    DriverName = x.Name,
                    Nationality = x.Nationality
                }).ToList()
            }) {
                AdditionalPropertieses = {
                    new AcManager.Tools.Managers.UserChampionshipsManager.ChampionshipProperties { ChampionshipId = c.Id, RoundIndex = round.Index },
                    new WeatherDetails(null, round.Weather as WeatherTypeWrapped,
                            WeatherFxControllerData.Instance.Items.FirstOrDefault(x => x.IsSelectedAsBase)?.Id)
                }
            };
        }

        private static async Task GoAsync(UserChampionshipObject c) {
            try {
                var properties = CreateStartProperties(c, MainWindow.Instance?.QuickDriveAssists?.ToGameProperties());
                await GameWrapper.StartAsync(properties);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t start the race", e);
            }
        }
    }
}
