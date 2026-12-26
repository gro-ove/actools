using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Pages.Dialogs;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Processes;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Editing a user championship, as CM’s championship page in edit mode (SelectedUserChampionship): name,
    /// description and difficulty, the player’s car, opponents (car, skin, name, AI level and aggression), rules (practice
    /// and qualifying, penalties, points per place, best lap and pole), goals, and rounds (track, laps, weather, time,
    /// temperature, track state, description). CM’s UserChampionshipObject keeps and saves everything, in the same
    /// files as CM on Windows. Opponents set here replace CM’s generated grid settings, so CM shows the same list.
    /// </summary>
    public sealed class ChampionshipEditor : DockPanel {
        private readonly UserChampionshipObject _c;
        private readonly Action _close;
        private readonly StackPanel _opponents = new StackPanel { Spacing = 6 };
        private readonly StackPanel _rounds = new StackPanel { Spacing = 8 };
        private readonly WrapPanel _points = new WrapPanel();
        private readonly List<Opponent> _opponentList = new List<Opponent>();
        private readonly TextBlock _status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
        private CarObject _playerCar;
        private string _playerSkin;

        private sealed class Opponent {
            public CarObject Car;
            public string SkinId, Name, Nationality;
            public double AiLevel = 95, AiAggression, Ballast, Restrictor;
        }

        public ChampionshipEditor(UserChampionshipObject championship, Action close) {
            _c = championship;
            _close = close;

            var player = _c.Drivers?.FirstOrDefault(x => x.IsPlayer);
            _playerCar = player?.CarObject ?? _c.UserCar?.Car ?? CarsManager.Instance.Default;
            _playerSkin = player?.SkinId ?? _c.UserCar?.CarSkinId;
            foreach (var d in _c.Drivers?.Where(x => !x.IsPlayer) ?? Enumerable.Empty<UserChampionshipDriver>()) {
                if (d.CarObject == null) continue;
                _opponentList.Add(new Opponent {
                    Car = d.CarObject, SkinId = d.SkinId, Name = d.Name, Nationality = d.Nationality,
                    AiLevel = d.AiLevel, AiAggression = d.AiAggression, Ballast = d.Ballast, Restrictor = d.Restrictor
                });
            }

            var save = new Button { Content = "Save", Classes = { "accent" } };
            save.Click += (s, e) => Save();
            var closeButton = new Button { Content = "Close" };
            closeButton.Click += (s, e) => _close();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _status, save, closeButton } };
            DockPanel.SetDock(buttons, Dock.Right);
            top.Children.Add(buttons);
            top.Children.Add(new TextBlock { Text = "Edit championship", FontSize = 22, FontWeight = FontWeight.Bold });
            DockPanel.SetDock(top, Dock.Top);
            Children.Add(top);

            var body = new StackPanel { Spacing = 14, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 16, 16) };
            body.Children.Add(Section("Details", DetailsPanel()));
            body.Children.Add(Section("Your car", PlayerCarPanel()));
            body.Children.Add(Section("Opponents", OpponentsPanel()));
            body.Children.Add(Section("Rules", RulesPanel()));
            body.Children.Add(Section("Goal", GoalPanel()));
            body.Children.Add(Section("Rounds", RoundsPanel()));
            Children.Add(new ScrollViewer { Content = body });
            if (IsStarted) _status.Text = "Started: changing opponents or rounds now affects the standings.";
        }

        private bool IsStarted => _c.IsStarted;

        #region Layout helpers
        private static Control Section(string title, Control content) {
            return new StackPanel {
                Spacing = 6,
                Children = { new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold }, content }
            };
        }

        private static Control Row(string label, Control editor, string tip = null) {
            var text = new TextBlock { Text = label, Width = 200, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };
            if (tip != null) ToolTip.SetTip(text, tip);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { text, editor } };
        }

        private static NumericUpDown Number(double value, double min, double max, Action<double> set, double increment = 1, string format = "0") {
            var n = new NumericUpDown { Value = (decimal)value, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)increment, FormatString = format, Width = 140 };
            n.ValueChanged += (s, e) => {
                if (n.Value.HasValue) set((double)n.Value.Value);
            };
            return n;
        }

        private static CheckBox Check(string text, bool value, Action<bool> set) {
            var c = new CheckBox { Content = text, IsChecked = value };
            c.IsCheckedChanged += (s, e) => set(c.IsChecked == true);
            return c;
        }

        private static ComboBox SkinBox(CarObject car, string skinId, Action<string> set, double width = 180) {
            var box = new ComboBox { Width = width };
            box.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<CarSkinObject>((x, _) => new TextBlock { Text = x?.DisplayName });
            if (car == null) return box;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(async () => {
                await car.SkinsManager.EnsureLoadedAsync(); // skins load on demand
                var skins = car.EnabledOnlySkins.ToList();
                box.ItemsSource = skins;
                var selected = skins.FirstOrDefault(x => x.Id == skinId) ?? skins.FirstOrDefault();
                box.SelectedItem = selected;
                // A skin the car doesn’t have (a championship made elsewhere) becomes the first one, as AC would.
                if (selected?.Id != skinId) set(selected?.Id);
                box.SelectionChanged += (s, e) => set((box.SelectedItem as CarSkinObject)?.Id);
            });
            return box;
        }
        #endregion

        private Control DetailsPanel() {
            var name = new TextBox { Text = _c.NameEditable, Width = 420 };
            name.TextChanged += (s, e) => _c.NameEditable = name.Text;
            var description = new TextBox { Text = _c.Description, Width = 620, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60 };
            description.TextChanged += (s, e) => _c.Description = description.Text;
            var difficulties = new[] { "Easy", "Average", "Hard", "Very hard" };
            var difficulty = new ComboBox { ItemsSource = difficulties, SelectedItem = difficulties.FirstOrDefault(x => x == _c.Difficulty), MinWidth = 160 };
            difficulty.SelectionChanged += (s, e) => _c.Difficulty = difficulty.SelectedItem as string;
            return new StackPanel {
                Spacing = 6,
                Children = {
                    Row("Name", name),
                    Row("Description", description),
                    Row("Difficulty", difficulty),
                    Row("Cars on track", Number(_c.MaxCars, 1, 99, v => _c.MaxCars = (int)v), "AC’s pit count limits the grid; CM’s MAX_CARS"),
                    Row("Time speed", Number(_c.TimeMultiplier, 0, 60, v => _c.TimeMultiplier = (int)v)),
                    Row("", Check("Coherent time (each round starts where the last one ended)", _c.CoherentTime, v => _c.CoherentTime = v)),
                }
            };
        }

        private Control PlayerCarPanel() {
            var host = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            void Fill() {
                host.Children.Clear();
                var pick = new Button { Content = new TextBlock { Text = _playerCar?.DisplayName ?? "Pick a car…" } };
                pick.Click += (s, e) => {
                    var id = SelectCarDialog.Show(null)?.Id;
                    var car = id == null ? null : CarsManager.Instance.GetById(id);
                    if (car == null) return;
                    _playerCar = car;
                    _playerSkin = car.SelectedSkin?.Id;
                    Fill();
                };
                host.Children.Add(pick);
                host.Children.Add(SkinBox(_playerCar, _playerSkin, v => _playerSkin = v));
            }
            Fill();
            return host;
        }

        #region Opponents
        private Control OpponentsPanel() {
            var add = new Button { Content = "Add opponent…" };
            add.Click += async (s, e) => {
                var id = SelectCarDialog.Show(null)?.Id;
                var car = id == null ? null : CarsManager.Instance.GetById(id);
                if (car == null) return;
                await car.SkinsManager.EnsureLoadedAsync();
                var skins = car.EnabledOnlySkins.ToList();
                // A different skin from the ones already used for this car, as CM’s grid does.
                var used = _opponentList.Where(x => x.Car == car).Select(x => x.SkinId).ToList();
                var skin = skins.FirstOrDefault(x => !used.Contains(x.Id)) ?? skins.FirstOrDefault();
                _opponentList.Add(new Opponent { Car = car, SkinId = skin?.Id, AiLevel = _opponentList.LastOrDefault()?.AiLevel ?? 95 });
                FillOpponents();
            };
            var same = new Button { Content = "Fill with the player’s car" };
            ToolTip.SetTip(same, "Adds opponents in your car, one per skin, up to the cars on track");
            same.Click += async (s, e) => {
                if (_playerCar == null) return;
                await _playerCar.SkinsManager.EnsureLoadedAsync();
                foreach (var skin in _playerCar.EnabledOnlySkins.Where(x => x.Id != _playerSkin)) {
                    if (_opponentList.Count + 1 >= Math.Max(_c.MaxCars, 2)) break;
                    _opponentList.Add(new Opponent { Car = _playerCar, SkinId = skin.Id, AiLevel = 95 });
                }
                FillOpponents();
            };
            FillOpponents();
            return new StackPanel {
                Spacing = 6,
                Children = {
                    _opponents,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add, same } }
                }
            };
        }

        private void FillOpponents() {
            _opponents.Children.Clear();
            if (_opponentList.Count == 0) _opponents.Children.Add(new TextBlock { Text = "No opponents: you’ll race alone.", Opacity = 0.7 });
            for (var i = 0; i < _opponentList.Count; i++) {
                var o = _opponentList[i];
                var name = new TextBox { Text = o.Name, Watermark = "Random name", Width = 140 };
                name.TextChanged += (s, e) => o.Name = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim();
                var remove = new Button { Content = "×", Padding = new Thickness(8, 2) };
                ToolTip.SetTip(remove, "Remove");
                remove.Click += (s, e) => {
                    _opponentList.Remove(o);
                    FillOpponents();
                };
                var ai = Number(o.AiLevel, 70, 100, v => o.AiLevel = v);
                ai.Width = 64;
                ai.ShowButtonSpinner = false;
                ToolTip.SetTip(ai, "AI level");
                var aggression = Number(o.AiAggression, 0, 100, v => o.AiAggression = v);
                aggression.Width = 64;
                aggression.ShowButtonSpinner = false;
                ToolTip.SetTip(aggression, "AI aggression");
                _opponents.Children.Add(new StackPanel {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children = {
                        new TextBlock { Text = $"{i + 1}.", Width = 24, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 },
                        new TextBlock { Text = o.Car.DisplayName, Width = 190, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                        SkinBox(o.Car, o.SkinId, v => o.SkinId = v, 150),
                        name,
                        new TextBlock { Text = "AI", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 }, ai,
                        new TextBlock { Text = "Aggr.", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 }, aggression,
                        remove
                    }
                });
            }
            FillPoints();
        }
        #endregion

        #region Rules and goal
        private Control RulesPanel() {
            var rules = _c.Rules;
            var jumpStart = new ComboBox {
                ItemsSource = new[] { Game.JumpStartPenaltyType.None, Game.JumpStartPenaltyType.Pits, Game.JumpStartPenaltyType.DriveThrough },
                SelectedItem = rules.JumpStartPenalty, MinWidth = 160
            };
            jumpStart.SelectionChanged += (s, e) => {
                if (jumpStart.SelectedItem is Game.JumpStartPenaltyType v) rules.JumpStartPenalty = v;
            };
            FillPoints();
            return new StackPanel {
                Spacing = 6,
                Children = {
                    Row("Practice, minutes", Number(rules.Practice, 0, 120, v => rules.Practice = (int)v), "0 skips practice"),
                    Row("Qualifying, minutes", Number(rules.Qualifying, 0, 120, v => rules.Qualifying = (int)v), "0 skips qualifying"),
                    Row("", Check("Penalties", rules.Penalties, v => rules.Penalties = v)),
                    Row("Jump start", jumpStart),
                    Row("Points for best lap", Number(_c.PointsForBestLap, 0, 99, v => _c.PointsForBestLap = (int)v)),
                    Row("Points for pole position", Number(_c.PointsForPolePosition, 0, 99, v => _c.PointsForPolePosition = (int)v)),
                    new TextBlock { Text = "Points per place", Opacity = 0.8, Margin = new Thickness(0, 4, 0, 0) },
                    _points
                }
            };
        }

        private void FillPoints() {
            _points.Children.Clear();
            var rules = _c.Rules;
            if (rules == null) return;
            var count = _opponentList.Count + 1;
            for (var i = 0; i < count; i++) {
                var place = i;
                var n = Number(rules.Points.ArrayElementAtOrDefault(i), 0, 999, v => {
                    // As CM: the array grows to the number of places when a value is set.
                    var array = rules.Points;
                    if (array.Length <= place) {
                        var grown = new int[count];
                        array.CopyTo(grown, 0);
                        array = grown;
                    } else {
                        array = (int[])array.Clone();
                    }
                    array[place] = (int)v;
                    rules.Points = array;
                });
                n.Width = 64;
                n.ShowButtonSpinner = false;
                _points.Children.Add(new StackPanel {
                    Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 12, 6),
                    Children = { new TextBlock { Text = $"P{i + 1}", Width = 32, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 }, n }
                });
            }
        }

        private Control GoalPanel() {
            var type = new ComboBox { ItemsSource = new[] { "Championship place", "Championship points" }, MinWidth = 200 };
            type.SelectedIndex = _c.ChampionshipPointsGoalType ? 1 : 0;
            var place = Row("Place to reach", Number(_c.ChampionshipRankingGoal, 1, 99, v => _c.ChampionshipRankingGoal = (int)v));
            var points = Row("Points to get", Number(_c.ChampionshipPointsGoal, 0, 9999, v => _c.ChampionshipPointsGoal = (int)v));
            void Update() {
                place.IsVisible = type.SelectedIndex == 0;
                points.IsVisible = type.SelectedIndex == 1;
            }
            type.SelectionChanged += (s, e) => {
                _c.ChampionshipPointsGoalType = type.SelectedIndex == 1;
                Update();
            };
            Update();
            return new StackPanel { Spacing = 6, Children = { Row("Goal", type), place, points } };
        }
        #endregion

        #region Rounds
        private static List<TrackObjectBase> AllLayouts() {
            return TracksManager.Instance.Enabled.SelectMany(x => x.MultiLayouts?.ToList() ?? new List<TrackObjectBase> { x })
                                .OrderBy(x => x.LayoutName ?? x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private Control RoundsPanel() {
            var add = new Button { Content = "Add round" };
            add.Click += (s, e) => {
                // As CM’s AddNewRoundCommand: the last round’s track, weather and state; laps for a similar race length.
                var last = _c.ExtendedRounds.LastOrDefault();
                var track = last?.Track ?? TracksManager.Instance.GetDefault();
                if (track == null) return;
                _c.ExtendedRounds.Add(new UserChampionshipRoundExtended(track) {
                    Weather = last?.Weather ?? WeatherManager.Instance.GetDefault(),
                    TrackProperties = last?.TrackProperties ?? Game.DefaultTrackPropertiesPresets[0],
                    LapsCount = last?.LapsCount ?? 5,
                    Time = last?.Time ?? 13 * 3600,
                    Temperature = last?.Temperature ?? 22
                });
                FillRounds();
            };
            FillRounds();
            return new StackPanel { Spacing = 8, Children = { _rounds, add } };
        }

        private void FillRounds() {
            _rounds.Children.Clear();
            var layouts = AllLayouts();
            var weathers = WeatherManager.Instance.Enabled.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            var rounds = _c.ExtendedRounds.ToList();
            for (var i = 0; i < rounds.Count; i++) {
                var r = rounds[i];
                var index = i;

                var track = new ComboBox { ItemsSource = layouts, MinWidth = 280, SelectedItem = r.Track };
                track.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<TrackObjectBase>((x, _) => new TextBlock { Text = x?.LayoutName ?? x?.DisplayName });
                track.SelectionChanged += (s, e) => {
                    if (track.SelectedItem is TrackObjectBase t) r.Track = t;
                };
                var weather = new ComboBox { ItemsSource = weathers, MinWidth = 180, SelectedItem = r.WeatherObject };
                weather.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<WeatherObject>((x, _) => new TextBlock { Text = x?.DisplayName });
                weather.SelectionChanged += (s, e) => {
                    if (weather.SelectedItem is WeatherObject w) r.Weather = w;
                };
                var state = new ComboBox { ItemsSource = Game.DefaultTrackPropertiesPresets, MinWidth = 140, SelectedItem = r.TrackProperties };
                state.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<Game.TrackPropertiesPreset>((x, _) => new TextBlock { Text = x?.Name });
                state.SelectionChanged += (s, e) => {
                    if (state.SelectedItem is Game.TrackPropertiesPreset p) r.TrackProperties = p;
                };
                var laps = Number(r.LapsCount, 1, 999, v => r.LapsCount = (int)v);
                laps.Width = 110;
                var time = new TextBox { Text = $"{r.Time / 3600:D2}:{r.Time / 60 % 60:D2}", Width = 70 };
                ToolTip.SetTip(time, "Time of day, hh:mm (AC allows 8:00 to 18:00)");
                time.LostFocus += (s, e) => {
                    var parts = time.Text?.Split(':');
                    if (parts?.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m)) r.Time = h * 3600 + m * 60;
                    time.Text = $"{r.Time / 3600:D2}:{r.Time / 60 % 60:D2}";
                };
                var temperature = Number(r.Temperature, 0, 36, v => r.Temperature = v, 0.5, "0.#");
                temperature.Width = 110;
                var description = new TextBox { Text = r.Description, Watermark = "Description", Width = 620, HorizontalAlignment = HorizontalAlignment.Left };
                description.TextChanged += (s, e) => r.Description = description.Text;

                var up = new Button { Content = "↑", Padding = new Thickness(8, 2), IsEnabled = i > 0 };
                up.Click += (s, e) => {
                    _c.ExtendedRounds.Move(index, index - 1);
                    FillRounds();
                };
                var down = new Button { Content = "↓", Padding = new Thickness(8, 2), IsEnabled = i < rounds.Count - 1 };
                down.Click += (s, e) => {
                    _c.ExtendedRounds.Move(index, index + 1);
                    FillRounds();
                };
                var remove = new Button { Content = "Remove", Padding = new Thickness(8, 2), IsEnabled = rounds.Count > 1 };
                remove.Click += (s, e) => {
                    _c.ExtendedRounds.Remove(r);
                    FillRounds();
                };

                _rounds.Children.Add(new Border {
                    BorderBrush = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)), BorderThickness = new Thickness(1), Padding = new Thickness(8),
                    Child = new StackPanel {
                        Spacing = 6,
                        Children = {
                            new StackPanel {
                                Orientation = Orientation.Horizontal, Spacing = 8,
                                Children = { new TextBlock { Text = $"Round {i + 1}", FontWeight = FontWeight.SemiBold, Width = 70, VerticalAlignment = VerticalAlignment.Center }, track, up, down, remove }
                            },
                            new WrapPanel {
                                ItemSpacing = 8, LineSpacing = 6,
                                Children = {
                                    Label("Laps"), laps, Label("Weather"), weather, Label("Time"), time, Label("Temperature, °C"), temperature,
                                    Label("Track"), state
                                }
                            },
                            description
                        }
                    }
                });
            }
        }

        private static TextBlock Label(string text) => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
        #endregion

        /// <summary>For tests: two opponents from the library and another round, then saves.</summary>
        internal async void TestFill() {
            foreach (var car in CarsManager.Instance.Enabled.Where(x => x != _playerCar).Take(2)) {
                await car.SkinsManager.EnsureLoadedAsync();
                _opponentList.Add(new Opponent { Car = car, SkinId = car.EnabledOnlySkins.FirstOrDefault()?.Id, Name = "Test " + car.Id, AiLevel = 90 });
            }
            FillOpponents();
            var last = _c.ExtendedRounds.LastOrDefault();
            _c.ExtendedRounds.Add(new UserChampionshipRoundExtended(last?.Track ?? TracksManager.Instance.GetDefault()) {
                Weather = last?.Weather, TrackProperties = Game.DefaultTrackPropertiesPresets[1], LapsCount = 7, Time = 15 * 3600, Temperature = 26
            });
            FillRounds();
            Save();
            await System.Threading.Tasks.Task.Delay(300);
            _opponents.BringIntoView();
        }

        /// <summary>Writes the player and opponents into CM’s drivers list and saves the championship.</summary>
        public void Save() {
            try {
                var player = new UserChampionshipDriver(UserChampionshipDriver.PlayerName, _playerCar?.Id, _playerSkin);
                var drivers = new[] { player }.Concat(_opponentList.Select(o => new UserChampionshipDriver(o.Name, o.Car.Id, o.SkinId) {
                    AiLevel = o.AiLevel,
                    AiAggression = o.AiAggression,
                    Ballast = o.Ballast,
                    Restrictor = o.Restrictor,
                    Nationality = o.Nationality
                })).ToList();
                if (_c.Drivers == null || !_c.Drivers.SequenceEqual(drivers) || _c.Drivers.Zip(drivers, (a, b) => a.AiLevel != b.AiLevel
                        || a.AiAggression != b.AiAggression || a.Name != b.Name).Any(x => x)) {
                    _c.SerializedRaceGridData = null; // CM then shows this list as a custom grid
                    _c.Drivers = drivers;
                }
                _c.SaveAsync();
                _status.Text = $"Saved at {DateTime.Now:T}";
                if (Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_SCROLL") == "rounds") _rounds.BringIntoView();
                Console.WriteLine($"[championship] saved {_c.Location}: {drivers.Count} drivers, {_c.ExtendedRounds.Count} rounds");
            } catch (Exception e) {
                NonfatalError.Notify("Can’t save the championship", e);
            }
        }
    }
}
