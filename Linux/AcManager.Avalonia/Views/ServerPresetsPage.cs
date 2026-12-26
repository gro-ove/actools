using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Pages.Dialogs;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Directories;
using AcManager.Tools.Objects;
using AcTools.Processes;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CM’s server presets (content → server): the presets in AC/server/presets, edited with CM’s ServerPresetObject
    /// (the same files as CM on Windows) and run with Kunos’ native Linux acServer, with the log as CM shows it.
    /// Tabs as CM’s: main (name, passwords, ports, lobby, track), entry list, rules and assists, sessions,
    /// conditions, and the running log.
    /// </summary>
    public static class ServerPresetsPage {
        private static Action _refresh;

        /// <summary>For tests: opens this tab of the selected preset (main, entries, rules, sessions, conditions, log).</summary>
        internal static string TestTab;

        public static Control Create() {
            var host = new ContentControl();
            _refresh = () => Dispatcher.UIThread.Post(async () => host.Content = await BuildAsync());
            _refresh();
            return host;
        }

        private static async Task<Control> BuildAsync() {
            var manager = ServerPresetsManager.Instance;
            try {
                await manager.EnsureLoadedAsync();
            } catch (Exception e) {
                return new TextBlock { Text = "Can’t load server presets: " + e.Message, Classes = { "dim" } };
            }

            var test = Environment.GetEnvironmentVariable("ACTOOLS_SERVER_TEST");
            if (test != null && !_testDone) {
                _testDone = true;
                if (test == "run") Dispatcher.UIThread.Post(() => RunTestAsync(manager, test).Ignore(), DispatcherPriority.Background);
                else await RunTestAsync(manager, test);
            }

            var items = manager.Loaded.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            var list = new ListBox { Classes = { "compact" }, ItemsSource = items };
            list.ItemTemplate = new FuncDataTemplate<ServerPresetObject>((x, _) => x == null ? new TextBlock() : new StackPanel {
                Spacing = 1,
                Children = {
                    new TextBlock { Text = x.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { FontSize = 11, Classes = { "dim" }, Text = Summary(x) }
                }
            }, true);
            var details = new ContentControl();
            list.SelectionChanged += (s, e) => {
                if (!(list.SelectedItem is ServerPresetObject p)) return;
                details.Content = Details(p);
                ValuesStorage.Set("Linux.ServerPresets.Selected", p.Id);
            };
            var selectedId = Environment.GetEnvironmentVariable("ACTOOLS_SERVER_PRESET") ?? ValuesStorage.Get<string>("Linux.ServerPresets.Selected");
            list.SelectedItem = items.FirstOrDefault(x => x.Id == selectedId) ?? items.FirstOrDefault();

            var add = new Button { Content = "New preset" };
            add.Click += (s, e) => {
                try {
                    var created = (ServerPresetObject)manager.AddNew();
                    ValuesStorage.Set("Linux.ServerPresets.Selected", created.Id);
                    _refresh?.Invoke();
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t create a server preset", ex);
                }
            };
            var folder = new Button { Content = "Open folder" };
            folder.Click += (s, e) => AcManager.Tools.Helpers.WindowsHelper.ViewDirectory(manager.Directories.GetMainDirectory());
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0), Children = { add, folder } };

            var left = new DockPanel { Width = 280, Margin = new Thickness(0, 0, 16, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            left.Children.Add(buttons);
            if (items.Count == 0) {
                left.Children.Add(new TextBlock {
                    Text = "No server presets yet. They live in AC’s server/presets folder; ones made with CM on Windows show here too.",
                    TextWrapping = TextWrapping.Wrap, Classes = { "dim" }
                });
            } else {
                left.Children.Add(list);
            }

            var root = new DockPanel();
            DockPanel.SetDock(left, Dock.Left);
            root.Children.Add(left);
            root.Children.Add(details);
            return root;
        }

        private static bool _testDone;

        /// <summary>
        /// For tests (sandbox only): “new” makes a preset at the first track with two slots, both lobbies off and a password,
        /// and saves it; “run” runs the selected preset for a few seconds, prints the log and stops it.
        /// </summary>
        private static async Task RunTestAsync(ServerPresetsManager manager, string test) {
            try {
                if (test == "new") {
                    var p = (ServerPresetObject)manager.AddNew();
                    var track = TracksManager.Instance.Enabled.First();
                    p.TrackId = track.Id;
                    p.TrackLayoutId = null;
                    var car = CarsManager.Instance.Enabled.First();
                    p.DriverEntries.Add(new ServerPresetDriverEntry(car));
                    p.DriverEntries.Add(new ServerPresetDriverEntry(car));
                    p.ShowOnLobby = false;
                    p.ShowOnCmLobby = false;
                    p.Password = "test" + new Random().Next(1000, 9999);
                    p.NameEditable = "Linux test server";
                    await p.SaveAsync();
                    ValuesStorage.Set("Linux.ServerPresets.Selected", p.Id);
                    Console.WriteLine($"[server] created {p.Id}: {p.TrackId}, {p.DriverEntries.Count} slots, cars {string.Join(",", p.CarIds)}");
                } else if (test == "run") {
                    var id = Environment.GetEnvironmentVariable("ACTOOLS_SERVER_PRESET") ?? ValuesStorage.Get<string>("Linux.ServerPresets.Selected");
                    var p = manager.Loaded.FirstOrDefault(x => x.Id == id);
                    if (p == null || p.ShowOnLobby || p.ShowOnCmLobby) {
                        Console.WriteLine("[server] refusing: no preset, or a lobby is on");
                        return;
                    }
                    var running = p.RunServer();
                    await Task.WhenAny(running, Task.Delay(8000));
                    if (running.IsFaulted) Console.WriteLine("[server] failed: " + running.Exception?.InnerException
                            + (running.Exception?.InnerException is InformativeException i ? " — " + i.SolutionCommentary : ""));
                    if (p.HasErrors) Console.WriteLine("[server] errors: " + string.Join("; ", p.Errors.Select(x => x.Message)));
                    Console.WriteLine($"[server] running: {p.IsRunning}");
                    foreach (var line in p.RunningLog?.ToList() ?? new List<string>()) Console.WriteLine("[server-log] " + line);
                    p.StopServer();
                    await Task.WhenAny(running, Task.Delay(3000));
                    Console.WriteLine($"[server] stopped: {!p.IsRunning}");
                }
            } catch (Exception e) {
                Console.WriteLine("[server] " + e);
            }
        }

        private static string Summary(ServerPresetObject p) {
            var track = p.TrackId == null ? "no track" : TracksManager.Instance.GetLayoutById(p.TrackId, p.TrackLayoutId)?.Name ?? p.TrackId;
            return $"{track} · {p.DriverEntries?.Count ?? 0} slots" + (p.IsRunning ? " · running" : "");
        }

        #region Helpers
        private static TextBlock Dim(string text) => new TextBlock { Text = text, Classes = { "dim" }, TextWrapping = TextWrapping.Wrap };

        private static Control Row(string label, Control editor, string tip = null) {
            var text = new TextBlock { Text = label, Width = 220, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };
            if (tip != null) ToolTip.SetTip(text, tip);
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { text, editor } };
        }

        private static NumericUpDown Number(double value, double min, double max, Action<double> set, double increment = 1, string format = "0",
                double width = 140) {
            var n = new NumericUpDown {
                Value = (decimal)Math.Clamp(value, min, max), Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)increment,
                FormatString = format, Width = width
            };
            n.ValueChanged += (s, e) => {
                if (n.Value.HasValue) set((double)n.Value.Value);
            };
            return n;
        }

        private static CheckBox Check(string text, bool value, Action<bool> set, string tip = null) {
            var c = new CheckBox { Content = text, IsChecked = value };
            if (tip != null) ToolTip.SetTip(c, tip);
            c.IsCheckedChanged += (s, e) => set(c.IsChecked == true);
            return c;
        }

        private static TextBox Text(string value, Action<string> set, double width = 300, string watermark = null, bool password = false) {
            var t = new TextBox { Text = value, Width = width, Watermark = watermark };
            if (password) t.PasswordChar = '•';
            t.TextChanged += (s, e) => set(t.Text);
            return t;
        }

        private static ComboBox Enum<T>(T value, Action<T> set, Func<T, string> name = null, double width = 180) where T : struct, Enum {
            var values = System.Enum.GetValues<T>();
            var box = new ComboBox { ItemsSource = values, SelectedItem = value, Width = width };
            box.ItemTemplate = new FuncDataTemplate<T>((x, _) => new TextBlock { Text = name?.Invoke(x) ?? x.GetDescription() ?? x.ToString() });
            box.SelectionChanged += (s, e) => {
                if (box.SelectedItem is T v) set(v);
            };
            return box;
        }

        private static Control Minutes(TimeSpan value, Action<TimeSpan> set, double max = 600) {
            return Number(value.TotalMinutes, 0, max, v => set(TimeSpan.FromMinutes(v)), 1, "0", 120);
        }

        private static Control Seconds(TimeSpan value, Action<TimeSpan> set, double max = 3600) {
            return Number(value.TotalSeconds, 0, max, v => set(TimeSpan.FromSeconds(v)), 5, "0", 120);
        }

        private static string FormatTime(int seconds) => $"{seconds / 3600:D2}:{seconds / 60 % 60:D2}";

        private static Control Section(string title, params Control[] children) {
            var panel = new StackPanel { Spacing = 6 };
            panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 2) });
            foreach (var c in children) panel.Children.Add(c);
            return panel;
        }

        private static Control Page(params Control[] children) {
            var panel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 16, 16), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var c in children) panel.Children.Add(c);
            return new ScrollViewer { Content = panel };
        }
        #endregion

        private static Control Details(ServerPresetObject p) {
            var title = new TextBlock { Text = p.DisplayName, FontSize = 22, FontWeight = FontWeight.Bold };
            var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
            var save = new Button { Content = "Save", Classes = { "accent" } };
            save.Click += async (s, e) => {
                await p.SaveAsync();
                status.Text = $"Saved at {DateTime.Now:T}";
                Console.WriteLine($"[server] saved {p.Location}");
            };
            var run = new Button { Content = "Run" };
            ToolTip.SetTip(run, "Starts AC’s dedicated server (server/acServer) with this preset; the log is in the last tab");
            var stop = new Button { Content = "Stop" };
            var restart = new Button { Content = "Restart" };
            var delete = new Button { Content = "Delete" };
            ToolTip.SetTip(delete, "Moves the preset’s folder to the bin");
            delete.Click += async (s, e) => {
                if (FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage($"Move “{p.DisplayName}” to the bin?", "Delete preset",
                        System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) return;
                p.StopServer();
                await p.DeleteAsync();
                _refresh?.Invoke();
            };

            var tabs = new TabControl { Classes = { "subnav" } };
            var logTab = new TabItem { Header = "log", Content = LogPanel(p) };

            void UpdateState() {
                run.IsEnabled = !p.IsRunning;
                stop.IsEnabled = p.IsRunning;
                restart.IsEnabled = p.IsRunning;
                save.IsEnabled = p.Changed;
                if (p.IsRunning) status.Text = "Running";
                else if (p.Changed) status.Text = "Unsaved changes";
                if (p.HasErrors) status.Text = string.Join("; ", p.Errors.Select(x => x.Message));
            }
            p.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(ServerPresetObject.IsRunning) || e.PropertyName == nameof(ServerPresetObject.Changed)
                        || e.PropertyName == nameof(ServerPresetObject.HasErrors)) {
                    Dispatcher.UIThread.Post(UpdateState);
                }
            };
            run.Click += async (s, e) => {
                tabs.SelectedItem = logTab;
                await p.RunServerCommand.ExecuteAsync();
            };
            stop.Click += (s, e) => p.StopServer();
            restart.Click += async (s, e) => {
                tabs.SelectedItem = logTab;
                await p.RestartServerCommand.ExecuteAsync();
            };
            UpdateState();

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { status, save, run, stop, restart, delete } };
            DockPanel.SetDock(buttons, Dock.Right);
            top.Children.Add(buttons);
            top.Children.Add(title);

            var main = new TabItem { Header = "main", Content = MainPanel(p, title) };
            var entries = new TabItem { Header = "entry list", Content = EntriesPanel(p) };
            var rules = new TabItem { Header = "rules", Content = RulesPanel(p) };
            var sessions = new TabItem { Header = "sessions", Content = SessionsPanel(p) };
            var conditions = new TabItem { Header = "conditions", Content = ConditionsPanel(p) };
            tabs.ItemsSource = new[] { main, entries, rules, sessions, conditions, logTab };
            tabs.SelectedItem = TestTab switch {
                "entries" => entries, "rules" => rules, "sessions" => sessions, "conditions" => conditions, "log" => logTab, _ => main
            };

            var root = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            root.Children.Add(tabs);
            return root;
        }

        #region Main
        private static Control MainPanel(ServerPresetObject p, TextBlock title) {
            var name = Text(p.NameEditable, v => {
                p.NameEditable = v;
                title.Text = p.DisplayName;
            }, 360);

            // Track: every layout, as CM’s track picker.
            var layouts = TracksManager.Instance.Enabled.SelectMany(x => x.MultiLayouts?.ToList() ?? new List<TrackObjectBase> { x })
                                       .OrderBy(x => x.LayoutName ?? x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            var track = new ComboBox {
                ItemsSource = layouts, Width = 360,
                SelectedItem = layouts.FirstOrDefault(x => x.MainTrackObject.Id == p.TrackId && x.LayoutId == p.TrackLayoutId)
            };
            track.ItemTemplate = new FuncDataTemplate<TrackObjectBase>((x, _) => new TextBlock { Text = x == null ? "" : $"{x.LayoutName ?? x.DisplayName}" });
            track.SelectionChanged += (s, e) => {
                if (!(track.SelectedItem is TrackObjectBase t)) return;
                p.TrackId = t.MainTrackObject.Id;
                p.TrackLayoutId = t.LayoutId;
            };
            var pits = Dim(PitsText(p));
            track.SelectionChanged += (s, e) => pits.Text = PitsText(p);

            var welcome = new TextBox { Text = p.WelcomeMessage, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Width = 620, MinHeight = 60 };
            welcome.TextChanged += (s, e) => p.WelcomeMessage = welcome.Text;

            return Page(
                    Section("Server",
                            Row("Name", name, "Shown in the server list"),
                            Row("Password", Text(p.Password, v => p.Password = v, 240, "No password", true)),
                            Row("Admin password", Text(p.AdminPassword, v => p.AdminPassword = v, 240, "None", true),
                                    "Lets a driver use /admin in the chat"),
                            Row("", Check("Public server (show in the lobby)", p.ShowOnLobby, v => p.ShowOnLobby = v,
                                    "Kunos’ lobby checks that the ports are reachable from the internet")),
                            Row("", Check("Show in CM’s lobby", p.ShowOnCmLobby, v => p.ShowOnCmLobby = v)),
                            Row("", Check("Loop mode (start again after the race)", p.LoopMode, v => p.LoopMode = v)),
                            Row("", Check("Pickup mode", p.PickupMode, v => p.PickupMode = v, "Drivers take any free slot of their car; needs booking off")),
                            Row("", Check("Locked entry list (pickup mode)", p.PickupModeLockedEntryList, v => p.PickupModeLockedEntryList = v,
                                    "Only drivers whose GUID is in the entry list may join")),
                            Row("Welcome message", welcome)),
                    Section("Track", Row("Track", track), Row("", pits)),
                    Section("Network",
                            Row("UDP port", Number(p.UdpPort, 1, 65535, v => p.UdpPort = (int)v)),
                            Row("TCP port", Number(p.TcpPort, 1, 65535, v => p.TcpPort = (int)v)),
                            Row("HTTP port", Number(p.HttpPort, 1, 65535, v => p.HttpPort = (int)v)),
                            Row("Packets per second", Number(p.SendIntervalHz, 10, 60, v => p.SendIntervalHz = (int)v)),
                            Row("Threads", Number(p.Threads, 2, 64, v => p.Threads = (int)v)),
                            Row("Max players", Number(p.Capacity, 1, 200, v => p.Capacity = (int)v), "Should match the entry list’s slots")),
                    Section("Custom Shaders Patch",
                            Row("", Check("Require CSP", p.CspRequired, v => p.CspRequired = v,
                                    "Hides the server from clients without CSP and allows its extended features")),
                            Row("Minimum CSP build", Number(p.RequiredCspVersion ?? 0, 0, 99999, v => p.RequiredCspVersion = v > 0 ? (int)v : (int?)null),
                                    "0 for any build")),
                    Section("Details",
                            Dim("CM’s extra server details (description, links, content to download) are kept as CM saved them; "
                                    + "on Linux the server starts directly, without CM’s Windows wrapper."))
            );
        }

        private static string PitsText(ServerPresetObject p) {
            var layout = p.TrackId == null ? null : TracksManager.Instance.GetLayoutById(p.TrackId, p.TrackLayoutId);
            if (layout == null) return "No track picked";
            return layout.SpecsPitboxesValue > 0 ? $"{layout.SpecsPitboxesValue} pits (the entry list can’t be longer)" : "Number of pits unknown";
        }
        #endregion

        #region Entry list
        private static Control EntriesPanel(ServerPresetObject p) {
            var rows = new StackPanel { Spacing = 6 };
            void Fill() {
                rows.Children.Clear();
                var entries = p.DriverEntries?.ToList() ?? new List<ServerPresetDriverEntry>();
                if (entries.Count == 0) rows.Children.Add(Dim("No slots yet: add cars to make room for drivers."));
                foreach (var entry in entries) rows.Children.Add(EntryRow(entry));
            }
            NotifyCollectionChangedEventHandler changed = (s, e) => Dispatcher.UIThread.Post(Fill);
            if (p.DriverEntries != null) p.DriverEntries.CollectionChanged += changed;
            rows.DetachedFromVisualTree += (s, e) => {
                if (p.DriverEntries != null) p.DriverEntries.CollectionChanged -= changed;
            };
            Fill();

            var add = new Button { Content = "Add car…" };
            add.Click += (s, e) => {
                var car = SelectCarDialog.Show(null);
                if (car == null) return;
                p.DriverEntries.Add(new ServerPresetDriverEntry(car));
            };
            var randomize = new Button { Content = "Randomize skins" };
            randomize.Click += (s, e) => p.RandomizeSkinsCommand.Execute();
            return Page(
                    Dim("Each row is a slot: car, skin, optionally a driver (by Steam GUID), then ballast in kg and restrictor in %. As in CM, the slots’ cars are the server’s cars."),
                    rows,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { add, randomize } });
        }

        private static Control EntryRow(ServerPresetDriverEntry entry) {
            var skins = new ComboBox { Width = 140 };
            skins.ItemTemplate = new FuncDataTemplate<CarSkinObject>((x, _) => new TextBlock { Text = x?.DisplayName });
            Dispatcher.UIThread.Post(async () => {
                var car = entry.CarObject;
                if (car == null) return;
                await car.SkinsManager.EnsureLoadedAsync();
                var list = car.EnabledOnlySkins.ToList();
                skins.ItemsSource = list;
                skins.SelectedItem = list.FirstOrDefault(x => x.Id == entry.CarSkinId);
                skins.SelectionChanged += (s, e) => entry.CarSkinId = (skins.SelectedItem as CarSkinObject)?.Id;
            });
            var name = Text(entry.DriverName, v => entry.DriverName = v, 110, "Driver");
            var team = Text(entry.TeamName, v => entry.TeamName = v, 80, "Team");
            var guid = Text(entry.Guid, v => entry.Guid = v, 120, "Steam GUID");
            var ballast = Number(entry.Ballast, 0, 300, v => entry.Ballast = v, 5, "0", 52);
            ballast.ShowButtonSpinner = false;
            ToolTip.SetTip(ballast, "Ballast, kg");
            ballast.Watermark = "kg";
            var restrictor = Number(entry.Restrictor, 0, 100, v => entry.Restrictor = v, 5, "0", 52);
            restrictor.ShowButtonSpinner = false;
            ToolTip.SetTip(restrictor, "Restrictor, %");
            restrictor.Watermark = "%";
            var clone = new Button { Content = "+", Padding = new Thickness(8, 2) };
            ToolTip.SetTip(clone, "Another slot like this one");
            clone.Click += (s, e) => entry.Cloned = true;
            var remove = new Button { Content = "×", Padding = new Thickness(8, 2) };
            ToolTip.SetTip(remove, "Remove the slot");
            remove.Click += (s, e) => entry.Deleted = true;
            return new WrapPanel {
                ItemSpacing = 6, LineSpacing = 4,
                Children = {
                    new TextBlock { Text = $"{entry.Index}.", Width = 26, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 },
                    new TextBlock { Text = entry.CarObject?.DisplayName ?? entry.CarId, Width = 140, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                    skins, name, team, guid,
                    ballast, restrictor,
                    clone, remove
                }
            };
        }
        #endregion

        #region Rules
        private static Control RulesPanel(ServerPresetObject p) {
            string Assist(ServerPresetAssistState x) => x switch {
                ServerPresetAssistState.Denied => "Denied", ServerPresetAssistState.Factory => "Factory", _ => "Forced"
            };
            return Page(
                    Section("Assists",
                            Row("ABS", Enum(p.Abs, v => p.Abs = v, Assist)),
                            Row("Traction control", Enum(p.TractionControl, v => p.TractionControl = v, Assist)),
                            Row("", Check("Stability control", p.StabilityControl, v => p.StabilityControl = v)),
                            Row("", Check("Auto clutch", p.AutoClutch, v => p.AutoClutch = v)),
                            Row("", Check("Tyre blankets", p.TyreBlankets, v => p.TyreBlankets = v)),
                            Row("", Check("Force virtual mirror", p.ForceVirtualMirror, v => p.ForceVirtualMirror = v))),
                    Section("Realism",
                            Row("Fuel rate, %", Number(p.FuelRate, 0, 500, v => p.FuelRate = (int)v)),
                            Row("Damage rate, %", Number(p.DamageRate, 0, 400, v => p.DamageRate = (int)v)),
                            Row("Tyre wear rate, %", Number(p.TyreWearRate, 0, 500, v => p.TyreWearRate = (int)v)),
                            Row("Tyres allowed out", Number(p.AllowTyresOut, -1, 4, v => p.AllowTyresOut = (int)v), "-1 turns the check off"),
                            Row("Max ballast, kg", Number(p.MaxBallast, 0, 300, v => p.MaxBallast = (int)v))),
                    Section("Race",
                            Row("Jump start", Enum(p.JumpStart, v => p.JumpStart = v)),
                            Row("", Check("No penalty for gas during a drive-through", p.RaceGasPenaltyDisabled, v => p.RaceGasPenaltyDisabled = v)),
                            Row("Max collisions per km", Number(p.MaxCollisionsPerKm, -1, 128, v => p.MaxCollisionsPerKm = (int)v), "-1 turns it off")),
                    Section("Voting",
                            Row("Kick vote quorum, %", Number(p.KickVoteQuorum, 0, 100, v => p.KickVoteQuorum = (int)v)),
                            Row("Session vote quorum, %", Number(p.SessionVoteQuorum, 0, 100, v => p.SessionVoteQuorum = (int)v)),
                            Row("Vote duration, s", Seconds(p.VoteDuration, v => p.VoteDuration = v, 300)),
                            Row("", Check("Kicked drivers can’t come back (blacklist)", p.BlacklistMode, v => p.BlacklistMode = v)))
            );
        }
        #endregion

        #region Sessions
        private static Control SessionsPanel(ServerPresetObject p) {
            var panel = new List<Control>();
            foreach (var session in p.Sessions) {
                var body = new StackPanel { Spacing = 6, Margin = new Thickness(24, 0, 0, 0) };
                var enabled = Check(session.DisplayName, session.IsEnabled, v => {
                    session.IsEnabled = v;
                    body.IsEnabled = v;
                });
                enabled.FontWeight = FontWeight.SemiBold;
                enabled.IsEnabled = session.IsAvailable;
                body.IsEnabled = session.IsEnabled;

                if (session is ServerRaceSessionEntry race) {
                    var laps = Row("Laps", Number(race.LapsCount, 1, 999, v => race.LapsCount = (int)v));
                    var time = Row("Duration, min", Minutes(race.Time, v => race.Time = v));
                    var extra = Row("", Check("Extra lap after the time runs out", race.ExtraLap, v => race.ExtraLap = v));
                    void Update() {
                        laps.IsVisible = !race.LimitByTime;
                        time.IsVisible = race.LimitByTime;
                        extra.IsVisible = race.LimitByTime;
                    }
                    body.Children.Add(Row("", Check("Limit by time, not laps", race.LimitByTime, v => {
                        race.LimitByTime = v;
                        Update();
                    })));
                    body.Children.Add(laps);
                    body.Children.Add(time);
                    body.Children.Add(extra);
                    Update();
                    body.Children.Add(Row("Wait before the start, s", Seconds(race.WaitTime, v => race.WaitTime = v, 600)));
                    body.Children.Add(Row("Joining", Enum(race.JoinType, v => race.JoinType = v)));
                    body.Children.Add(Row("Results screen, s", Seconds(race.ResultScreenTime, v => race.ResultScreenTime = v, 600)));
                    body.Children.Add(Row("Race over time, s", Seconds(race.RaceOverTime, v => race.RaceOverTime = v, 3600),
                            "After the leader finishes"));
                    body.Children.Add(Row("Reversed grid positions", Number(race.ReversedGridRacePositions, -1, 99, v => race.ReversedGridRacePositions = (int)v),
                            "With two races: the top N of the first start reversed; 0 off, -1 all"));
                    var pitFrom = Row("Pit window from, min", Number(race.MandatoryPitFrom, 0, 999, v => race.MandatoryPitFrom = (int)v));
                    var pitTo = Row("Pit window to, min", Number(race.MandatoryPitTo, 0, 999, v => race.MandatoryPitTo = (int)v));
                    body.Children.Add(Row("", Check("Mandatory pit stop", race.MandatoryPit, v => {
                        race.MandatoryPit = v;
                        pitFrom.IsVisible = pitTo.IsVisible = v;
                    })));
                    pitFrom.IsVisible = pitTo.IsVisible = race.MandatoryPit;
                    body.Children.Add(pitFrom);
                    body.Children.Add(pitTo);
                } else {
                    body.Children.Add(Row("Duration, min", Minutes(session.Time, v => session.Time = v)));
                    if (((AcTools.Utils.Helpers.IWithId<string>)session).Id != "BOOK") {
                        body.Children.Add(Row("", Check("Can join during the session", session.IsOpen, v => session.IsOpen = v)));
                    }
                    if (session is ServerQualificationSessionEntry quali) {
                        body.Children.Add(Row("Qualify limit, %", Number(quali.QualifyLimitPercentage, 0, 1000, v => quali.QualifyLimitPercentage = (int)v),
                                "Laps slower than this percentage of the best don’t count"));
                    }
                }
                panel.Add(new StackPanel { Spacing = 6, Margin = new Thickness(0, 4, 0, 6), Children = { enabled, body } });
            }
            return Page(panel.ToArray());
        }
        #endregion

        #region Conditions
        private static Control ConditionsPanel(ServerPresetObject p) {
            var time = new TextBox { Text = FormatTime(p.Time), Width = 80 };
            ToolTip.SetTip(time, "Time of day, hh:mm (AC allows 8:00 to 18:00; with CSP, any)");
            time.LostFocus += (s, e) => {
                var parts = time.Text?.Split(':');
                if (parts?.Length == 2 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m)) p.Time = h * 3600 + m * 60;
                time.Text = FormatTime(p.Time);
            };

            var weatherRows = new StackPanel { Spacing = 8 };
            var weathers = WeatherManager.Instance.Enabled.OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            void FillWeather() {
                weatherRows.Children.Clear();
                foreach (var w in p.Weather?.ToList() ?? new List<ServerWeatherEntry>()) {
                    var box = new ComboBox { ItemsSource = weathers, Width = 220, SelectedItem = weathers.FirstOrDefault(x => x.Id == w.WeatherId) };
                    box.ItemTemplate = new FuncDataTemplate<WeatherObject>((x, _) => new TextBlock { Text = x?.DisplayName });
                    box.SelectionChanged += (s, e) => {
                        if (box.SelectedItem is WeatherObject o) w.WeatherId = o.Id;
                    };
                    var remove = new Button { Content = "Remove", Padding = new Thickness(8, 2), IsEnabled = p.Weather.Count > 1 };
                    remove.Click += (s, e) => {
                        p.Weather.Remove(w);
                        FillWeather();
                    };
                    weatherRows.Children.Add(new Border {
                        BorderBrush = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)), BorderThickness = new Thickness(1), Padding = new Thickness(8),
                        Child = new StackPanel {
                            Spacing = 6,
                            Children = {
                                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { box, remove } },
                                new WrapPanel {
                                    ItemSpacing = 8, LineSpacing = 6,
                                    Children = {
                                        Label("Air, °C"), Number(w.BaseAmbientTemperature, 0, 36, v => w.BaseAmbientTemperature = v, 1, "0", 110),
                                        Label("±"), Number(w.AmbientTemperatureVariation, 0, 10, v => w.AmbientTemperatureVariation = v, 1, "0", 100),
                                        Label("Road, °C"), Number(w.BaseRoadTemperature, 0, 50, v => w.BaseRoadTemperature = v, 1, "0", 110),
                                        Label("±"), Number(w.RoadTemperatureVariation, 0, 10, v => w.RoadTemperatureVariation = v, 1, "0", 100),
                                    }
                                },
                                new WrapPanel {
                                    ItemSpacing = 8, LineSpacing = 6,
                                    Children = {
                                        Label("Wind, km/h"), Number(w.WindSpeedMin, 0, 40, v => w.WindSpeedMin = v, 1, "0", 100),
                                        Label("to"), Number(w.WindSpeedMax, 0, 40, v => w.WindSpeedMax = v, 1, "0", 100),
                                        Label("direction, °"), Number(w.WindDirection, 0, 359, v => w.WindDirection = (int)v, 5, "0", 100),
                                        Label("±"), Number(w.WindDirectionVariation, 0, 90, v => w.WindDirectionVariation = (int)v, 5, "0", 100),
                                    }
                                }
                            }
                        }
                    });
                }
            }
            FillWeather();
            var addWeather = new Button { Content = "Add weather" };
            ToolTip.SetTip(addWeather, "With several, the server picks one at random for each session start");
            addWeather.Click += (s, e) => {
                p.Weather?.Add(new ServerWeatherEntry());
                FillWeather();
            };

            var track = p.TrackProperties ?? new Game.TrackProperties();
            if (p.TrackProperties == null) p.TrackProperties = track;
            var dynamic = new StackPanel {
                Spacing = 6, IsEnabled = p.DynamicTrackEnabled,
                Children = {
                    Row("Start grip, %", Number(track.SessionStart ?? 95, 0, 100, v => track.SessionStart = v)),
                    Row("Randomness, %", Number(track.Randomness ?? 2, 0, 100, v => track.Randomness = v)),
                    Row("Laps to gain 1%", Number(track.LapGain ?? 10, 1, 1000, v => track.LapGain = v)),
                    Row("Grip carried over, %", Number(track.SessionTransfer ?? 80, 0, 100, v => track.SessionTransfer = v),
                            "How much of the gained grip the next session keeps")
                }
            };

            return Page(
                    Section("Time",
                            Row("Time of day", time),
                            Row("Time speed", Number(p.TimeMultiplier, 0, 60, v => p.TimeMultiplier = v))),
                    Section("Weather", weatherRows, addWeather),
                    Section("Track grip",
                            Row("", Check("Dynamic track (grip builds up)", p.DynamicTrackEnabled, v => {
                                p.DynamicTrackEnabled = v;
                                dynamic.IsEnabled = v;
                            })),
                            dynamic)
            );
        }

        private static TextBlock Label(string text) => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
        #endregion

        #region Log
        private static Control LogPanel(ServerPresetObject p) {
            var text = new SelectableTextBlock { FontFamily = new FontFamily("monospace"), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            var scroll = new ScrollViewer { Content = text, Margin = new Thickness(0, 8, 16, 16) };
            FirstFloor.ModernUI.BetterObservableCollection<string> attached = null;
            void Render() {
                var log = p.RunningLog;
                text.Text = log == null || log.Count == 0
                        ? "The server isn’t running. Run starts server/acServer with this preset; what it prints shows here, as in CM."
                        : string.Join("\n", log.Skip(Math.Max(0, log.Count - 2000)));
                scroll.ScrollToEnd();
            }
            void Attach() {
                if (attached != null) attached.CollectionChanged -= OnLog;
                attached = p.RunningLog;
                if (attached != null) attached.CollectionChanged += OnLog;
                Render();
            }
            void OnLog(object s, NotifyCollectionChangedEventArgs e) => Dispatcher.UIThread.Post(Render, DispatcherPriority.Background);
            p.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(ServerPresetObject.RunningLog)) Dispatcher.UIThread.Post(Attach);
            };
            Attach();
            return scroll;
        }
        #endregion
    }
}
