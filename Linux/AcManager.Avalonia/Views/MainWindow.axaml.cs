using Avalonia;
using Avalonia.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using AcManager.Avalonia.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Interactivity;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Windows;

namespace AcManager.Avalonia.Views {
    public partial class MainWindow : Window {
        private WindowNotificationManager _notifications;
        private readonly List<WaitingDialog> _waiting = new List<WaitingDialog>();

        /// <summary>The open window, for pages that need to switch tabs.</summary>
        public static MainWindow Instance { get; private set; }

        // Window size, position and state, in a file of its own: CM’s settings storage loads after the window opens.
        private static string PlacementFilename => System.IO.Path.Combine(AcManager.Tools.Platform.LinuxBootstrap.DefaultDataDirectory, "Linux Window.txt");

        private bool _closeConfirmed;

        /// <summary>As CM on Windows: unsaved changes to content (from batch actions or editors) are listed on closing.</summary>
        private void AskAboutUnsavedChanges(WindowClosingEventArgs e) {
            if (_closeConfirmed || e.Cancel || AcManager.Tools.Managers.Superintendent.Instance == null) return;
            var unsaved = AcManager.Tools.Managers.Superintendent.Instance.UnsavedChanges();
            if (unsaved.Count == 0) return;
            e.Cancel = true;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(async () => {
                var result = FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                        "Save changes to these before closing?\n\n" + string.Join("\n", unsaved.OrderBy(x => x).Select(x => " • " + x)),
                        "Unsaved changes", System.Windows.MessageBoxButton.YesNoCancel);
                if (result == System.Windows.MessageBoxResult.Cancel) return;
                if (result == System.Windows.MessageBoxResult.Yes) {
                    try {
                        await AcManager.Tools.Managers.Superintendent.Instance.SaveAllAsync();
                    } catch (Exception ex) {
                        FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t save changes", ex);
                        return;
                    }
                }
                _closeConfirmed = true;
                Close();
            });
        }

        private void RestorePlacement() {
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT"))) return; // Screenshots keep the default size.
            Closing += (s, e) => SavePlacement();
            try {
                if (!System.IO.File.Exists(PlacementFilename)) return;
                var v = System.IO.File.ReadAllText(PlacementFilename).Split(' ').Select(x => int.TryParse(x, out var i) ? i : (int?)null).ToArray();
                if (v.Length < 5 || v.Any(x => x == null)) return;
                if (v[2] >= MinWidth && v[3] >= MinHeight) {
                    Width = v[2].Value;
                    Height = v[3].Value;
                }
                if (v[0] != int.MinValue) {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Position = new PixelPoint(v[0].Value, v[1].Value);
                }
                if (v[4] == 1) WindowState = WindowState.Maximized;
            } catch (System.Exception e) {
                System.Console.Error.WriteLine($"Can’t restore the window placement: {e.Message}");
            }
        }

        private void SavePlacement() {
            try {
                var maximized = WindowState == WindowState.Maximized;
                // While maximized, the remembered size is the last normal one (from the file), so un-maximizing works.
                var size = maximized && System.IO.File.Exists(PlacementFilename)
                        ? System.IO.File.ReadAllText(PlacementFilename).Split(' ').Skip(2).Take(2).ToArray() : new[] { ((int)Width).ToString(), ((int)Height).ToString() };
                // Wayland doesn’t tell windows where they are: no position then, the compositor places it.
                var position = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) || Position != default
                        ? $"{Position.X} {Position.Y}" : $"{int.MinValue} 0";
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PlacementFilename));
                System.IO.File.WriteAllText(PlacementFilename, $"{position} {string.Join(" ", size)} {(maximized ? 1 : 0)}");
            } catch (System.Exception e) {
                System.Console.Error.WriteLine($"Can’t save the window placement: {e.Message}");
            }
        }

        private QuickDriveViewModel _quickDrive;

        /// <summary>Quick Drive’s assists: the ones other modes (championships) start with, as in CM.</summary>
        public QuickDriveAssists QuickDriveAssists => _quickDrive?.Assists;

        /// <summary>Shows an editor over the window (null hides it).</summary>
        public void ShowEditor(Control editor) {
            EditorHost.Content = editor;
            EditorOverlay.IsVisible = editor != null;
        }

        /// <summary>Interface scale and background image from the appearance settings, kept up to date.</summary>
        internal void ApplyAppearance() {
            var appearance = Platform.Appearance.Instance;
            if (!(Content is Panel root)) return;
            Content = null;
            var scaler = new LayoutTransformControl { Child = root };
            Content = scaler;
            void Scale() {
                var s = appearance.Scale / 100d;
                scaler.LayoutTransform = Math.Abs(s - 1) < 0.001 ? null : new global::Avalonia.Media.ScaleTransform(s, s);
            }
            void Background() => root.Background = appearance.CreateBackgroundBrush();
            Scale();
            Background();
            appearance.ScaleChanged += (s, e) => Scale();
            appearance.BackgroundChanged += (s, e) => Background();
        }

        public MainWindow() {
            Instance = this;
            InitializeComponent();
            RestorePlacement();
            Closing += (s, e) => AskAboutUnsavedChanges(e);
            // Keys for CM’s controls code: key state (no global keyboard state on Linux) and keyboard bindings.
            AddHandler(KeyDownEvent, OnAnyKeyDown, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            AddHandler(KeyUpEvent, OnAnyKeyUp, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Deactivated += (s, e) => AcTools.Windows.LinuxKeyboardState.Clear();
            // Archives or folders dropped onto the window are installed (scanned first, then confirmed).
            AddHandler(DragDrop.DragOverEvent, (s, e) => {
                e.DragEffects = e.DataTransfer.Contains(global::Avalonia.Input.DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
            });
            AddHandler(DragDrop.DropEvent, (s, e) => {
                var files = e.DataTransfer.TryGetFiles()?.Select(x => global::Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(x)).Where(x => x != null).ToList();
                if (files == null || files.Count == 0) return;
                InstallViewModel.Add(files);
                ShowInstall();
            });
        }

        protected override void OnOpened(EventArgs e) {
            base.OnOpened(e);
            _notifications = new WindowNotificationManager(this) { Position = NotificationPosition.BottomRight, MaxItems = 4 };

            // WPF re-checks every command’s CanExecute after input; CM’s commands rely on that.
            AddHandler(PointerReleasedEvent, (s, a) => System.Windows.Input.CommandManager.InvalidateRequerySuggested(),
                    global::Avalonia.Interactivity.RoutingStrategies.Tunnel | global::Avalonia.Interactivity.RoutingStrategies.Bubble, true);
            AddHandler(KeyUpEvent, (s, a) => System.Windows.Input.CommandManager.InvalidateRequerySuggested(),
                    global::Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        }

        private readonly List<Controls.SettingsSearch.Page> _settingsPages = new List<Controls.SettingsSearch.Page>();

        private void CreateOnFirstOpen(TabItem tab, ContentControl host, Func<Control> create) {
            if (tab.Parent == SettingsNavigation) _settingsPages.Add(new Controls.SettingsSearch.Page { Tab = tab, Host = host, Create = create });
            void Create() {
                if (host.Content == null && tab.IsSelected) host.Content = create();
            }
            tab.PropertyChanged += (s, e) => {
                if (e.Property == TabItem.IsSelectedProperty) Create();
            };
            Create();
        }

        public void SetLoading(string message) {
            LoadingText.Text = message;
        }

        /// <summary>Content is loaded: create the pages and show them.</summary>
        public void ShowContent() {
            _quickDrive = new QuickDriveViewModel();
            DrivePage.Content = new QuickDrivePage { DataContext = _quickDrive };
            CarsPage.Content = new CarsLibraryPage { DataContext = new CarsLibraryViewModel() };
            TracksPage.Content = new TracksLibraryPage { DataContext = new TracksLibraryViewModel() };
            // Pages for content not loaded at start-up are created when first opened.
            CreateOnFirstOpen(SkinsTab, SkinsPage, () => new SkinsLibraryPage { DataContext = new SkinsLibraryViewModel() });
            CreateOnFirstOpen(ShowroomsTab, ShowroomsPage, () => new ShowroomsLibraryPage { DataContext = new ShowroomsLibraryViewModel() });
            CreateOnFirstOpen(WeatherTab, WeatherPage, () => new WeatherLibraryPage { DataContext = new WeatherLibraryViewModel() });
            CreateOnFirstOpen(ReplaysTab, ReplaysPage, () => new ReplaysLibraryPage { DataContext = new ReplaysLibraryViewModel() });
            CreateOnFirstOpen(OnlineTab, OnlinePageHost, () => new OnlinePage { DataContext = new OnlineViewModel() });
            CreateOnFirstOpen(LapTimesTab, LapTimesPageHost, LapTimesPage.Create);
            CreateOnFirstOpen(UpdatesTab, UpdatesPageHost, UpdatesPage.Create);
            CreateOnFirstOpen(ServerPresetsTab, ServerPresetsPageHost, ServerPresetsPage.Create);
            CreateOnFirstOpen(ContentToolsTab, ContentToolsPageHost, () => ContentToolsPage.Create(Environment.GetEnvironmentVariable("ACTOOLS_CONTENT_TOOL")));
            CreateOnFirstOpen(AppsTab, AppsPageHost, AppsPage.Create);
            CreateOnFirstOpen(RaceResultsTab, RaceResultsPageHost, RaceResultsPage.Create);
            CreateOnFirstOpen(GenericModsTab, GenericModsPageHost, GenericModsPage.Create);
            CreateOnFirstOpen(PpFiltersTab, PpFiltersPageHost, PpFiltersPage.Create);
            CreateOnFirstOpen(CareerTab, CareerPageHost, CareerPage.Create);
            CreateOnFirstOpen(SpecialEventsTab, SpecialEventsPageHost, SpecialEventsPage.Create);
            CreateOnFirstOpen(ChampionshipsTab, ChampionshipsPageHost, ChampionshipsPage.Create);
            CreateOnFirstOpen(DriverFontsTab, DriverFontsPageHost, DriverFontsPage.Create);
            CreateOnFirstOpen(ScreenshotsTab, ScreenshotsPageHost, ScreenshotsPage.Create);
            CreateOnFirstOpen(InstallTab, InstallPageHost, () => new InstallPage { DataContext = new InstallViewModel() });
            CreateOnFirstOpen(SettingsCmTab, SettingsCmPage, SettingsPages.ContentManager);
            CreateOnFirstOpen(SettingsProtonTab, SettingsProtonPage, SettingsPages.Proton);
            CreateOnFirstOpen(SettingsControlsTab, SettingsControlsPage, ControlsPage.Create);
            CreateOnFirstOpen(SettingsCspTab, SettingsCspPage, CspPage.Create);
            CreateOnFirstOpen(SettingsAboutTab, SettingsAboutPage, AboutPage.Create);
            CreateOnFirstOpen(SettingsVideoTab, SettingsVideoPage, SettingsPages.Video);
            CreateOnFirstOpen(SettingsAudioTab, SettingsAudioPage, SettingsPages.Audio);
            CreateOnFirstOpen(SettingsGameplayTab, SettingsGameplayPage, SettingsPages.Gameplay);
            CreateOnFirstOpen(SettingsCamerasTab, SettingsCamerasPage, SettingsPages.Cameras);
            CreateOnFirstOpen(SettingsAppearanceTab, SettingsAppearancePage, SettingsPages.Appearance);
            CreateOnFirstOpen(SettingsInGameTab, SettingsInGamePage, SettingsPages.InGame);
            CreateOnFirstOpen(SettingsPresetsPerModeTab, SettingsPresetsPerModePage, PresetsPerModePage.Create);
            var search = new Controls.SettingsSearch(() => SettingsNavigation.Items.OfType<TabItem>()
                    .Select(t => _settingsPages.FirstOrDefault(p => p.Tab == t)).Where(p => p != null), tab => {
                        Navigation.SelectedItem = SettingsTab;
                        SettingsNavigation.SelectedItem = tab;
                    });
            SettingsSearchHost.Content = search;
            var quickSwitches = new Controls.QuickSwitches();
            QuickSwitchesHost.Content = quickSwitches;
            if (Environment.GetEnvironmentVariable("ACTOOLS_QUICK_SWITCHES") == "1") { // screenshots (sandbox prefix, test data)
                AcManager.Tools.Helpers.SettingsHolder.Drive.QuickSwitches = true;
                global::Avalonia.Threading.DispatcherTimer.RunOnce(() => quickSwitches.Open(), TimeSpan.FromMilliseconds(2000));
            }
            RefreshButton.Click += (s, e) => _ = RefreshContentAsync();
            void ShowSearch() {
                SettingsSearchHost.IsVisible = Navigation.IsVisible && Navigation.SelectedItem == SettingsTab;
                RefreshButton.IsVisible = Navigation.IsVisible && (Navigation.SelectedItem == ContentTab || Navigation.SelectedItem == DriveTab);
            }
            Navigation.SelectionChanged += (s, e) => ShowSearch();
            Navigation.SelectionChanged += (s, e) => UpdateDiscordPage();
            DriveNavigation.SelectionChanged += (s, e) => UpdateDiscordPage();
            Navigation.PropertyChanged += (s, e) => {
                if (e.Property == IsVisibleProperty) ShowSearch();
            };
            ShowSearch();
            LoadingOverlay.IsVisible = false;
            Navigation.IsVisible = true;
            SaveScreenshotIfRequested();
        }

        /// <summary>Debugging aid: ACTOOLS_SCREENSHOT=/path/to/file.png renders this window to a file once content is shown.</summary>
        private async void SaveScreenshotIfRequested() {
            var path = Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT");
            if (string.IsNullOrEmpty(path)) return;
            var page = Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_PAGE") ?? "";
            var windowSize = Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SIZE")?.Split('x'); // e.g. 2560x1440
            if (windowSize?.Length == 2 && double.TryParse(windowSize[0], out var sw) && double.TryParse(windowSize[1], out var sh)) {
                WindowState = WindowState.Normal;
                Width = sw;
                Height = sh;
            }
            var raceIniDump = Environment.GetEnvironmentVariable("ACTOOLS_RACE_INI_DUMP");
            // “race” or “mode-<name>” (mode-weekend, mode-drift…): Quick Drive in that mode. The saved mode is put back afterwards.
            var originalMode = _quickDrive?.Mode;
            if (_quickDrive != null) {
                if (page == "race") _quickDrive.Mode = QuickDriveMode.Race;
                else if (page.StartsWith("mode-") && Enum.TryParse<QuickDriveMode>(page.Substring(5), true, out var mode)) _quickDrive.Mode = mode;
                var cspMode = Environment.GetEnvironmentVariable("ACTOOLS_CSP_MODE"); // with mode-csp: which CSP mode (saved: test data folder)
                if (!string.IsNullOrEmpty(cspMode)) {
                    await System.Threading.Tasks.Task.Delay(1000); // CM scans the modes in the background
                    _quickDrive.SelectedCspMode = _quickDrive.CspModes.FirstOrDefault(x => x.Id == cspMode) ?? _quickDrive.SelectedCspMode;
                }
            }
            if (Environment.GetEnvironmentVariable("ACTOOLS_UNITS_TEST") == "1") { // °C and °F, 12-hour time (saved: use a test data folder)
                AcManager.Tools.Helpers.SettingsHolder.Common.TemperatureUnitMode = AcManager.Tools.Helpers.TemperatureUnitMode.Both;
                AcManager.Tools.Helpers.SettingsHolder.Common.Use12HrTimeFormat = true;
            }
            var setupTest = Environment.GetEnvironmentVariable("ACTOOLS_SETUP_DRIVE"); // “<car id>” : as “Drive” on its first saved setup
            if (!string.IsNullOrEmpty(setupTest) && _quickDrive != null) {
                var setupCar = AcManager.Tools.Managers.CarsManager.Instance.GetById(setupTest);
                if (setupCar != null) {
                    await setupCar.SetupsManager.EnsureLoadedAsync();
                    var setup = setupCar.SetupsManager.Loaded.FirstOrDefault();
                    if (setup != null) Drive(setupCar, null, setup.Track, setup);
                    await System.Threading.Tasks.Task.Delay(500);
                }
            }
            var presetLoad = Environment.GetEnvironmentVariable("ACTOOLS_QDPRESET_LOAD"); // loads a Quick Drive preset by name (use a test data folder)
            if (!string.IsNullOrEmpty(presetLoad) && _quickDrive != null) {
                var file = AcManager.Tools.Managers.Presets.PresetsManager.Instance.GetPresetFilename(QuickDrivePresets.Category, presetLoad);
                if (System.IO.File.Exists(file)) new QuickDrivePresets(_quickDrive).ImportFromPresetData(System.IO.File.ReadAllText(file));
            }
            // Test aid (sandbox AC only): ACTOOLS_APPS_TEST=<car id> runs the apps’ updates GameWrapper runs before a race.
            var appsTest = Environment.GetEnvironmentVariable("ACTOOLS_APPS_TEST");
            if (!string.IsNullOrEmpty(appsTest) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                await AcManager.Tools.Managers.CarsManager.Instance.EnsureLoadedAsync();
                await System.Threading.Tasks.Task.Run(() => {
                    AcManager.Tools.Helpers.CamberExtravaganzaHelper.UpdateDatabase(appsTest);
                    AcManager.Tools.Helpers.SidekickHelper.UpdateSidekickDatabase(appsTest);
                    AcManager.Tools.Helpers.RaceEssentialsHelper.UpdateRaceEssentialsDatabase(appsTest, false);
                });
                Console.WriteLine("[apps-test] done");
            }
            // Test aid: ACTOOLS_QD_OPPONENTS=<OpponentsSource>[:<grid mode id>] before the race.ini dump.
            var qdOpponents = Environment.GetEnvironmentVariable("ACTOOLS_QD_OPPONENTS");
            if (!string.IsNullOrEmpty(qdOpponents) && _quickDrive != null) {
                var parts = qdOpponents.Split(':', 2);
                _quickDrive.OpponentsSource = Enum.Parse<OpponentsSource>(parts[0], true);
                if (parts.Length > 1) _quickDrive.SelectedGridType = _quickDrive.GridTypes.FirstOrDefault(x => x.Id == parts[1]);
                Console.WriteLine($"[qd] opponents: {_quickDrive.OpponentsSource}, mode {_quickDrive.SelectedGridType?.Id ?? "-"}, "
                        + $"{_quickDrive.GridTypes.Count} grid modes");
                try {
                    var player = _quickDrive.SelectedCar;
                    var pool = _quickDrive.GetOpponentsPool(player);
                    Console.WriteLine($"[qd] player {player?.Id}; pool {pool.Count}: {string.Join(", ", pool.Take(8).Select(x => x.Id))}");
                } catch (Exception e) {
                    Console.WriteLine("[qd] pool: " + e.Message + (e is FirstFloor.ModernUI.Helpers.InformativeException i ? ": " + i.SolutionCommentary : ""));
                }
            }
            // Test aid: ACTOOLS_CUSTOM_SHOWROOM_TEST=<car id> opens that car in Custom Showroom (use ACTOOLS_COMPAT_DATA for a test prefix).
            var customShowroomTest = Environment.GetEnvironmentVariable("ACTOOLS_CUSTOM_SHOWROOM_TEST");
            if (!string.IsNullOrEmpty(customShowroomTest)) {
                Console.WriteLine($"[custom-showroom] exe {Platform.CustomShowroom.FindExecutable() ?? "-"}, why not: {Platform.CustomShowroom.WhyUnavailable() ?? "-"}");
                try {
                    var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(customShowroomTest);
                    var process = Platform.CustomShowroom.Start(car.Location);
                    Console.WriteLine($"[custom-showroom] started {process?.Id}");
                } catch (Exception e) {
                    Console.WriteLine("[custom-showroom] " + e.Message);
                }
            }
            // Test aid: ACTOOLS_QD_CAR=<car id> selects that car in Quick Drive.
            var qdCar = Environment.GetEnvironmentVariable("ACTOOLS_QD_CAR");
            if (!string.IsNullOrEmpty(qdCar) && _quickDrive != null) {
                _quickDrive.SelectedCar = AcManager.Tools.Managers.CarsManager.Instance.GetById(qdCar) ?? _quickDrive.SelectedCar;
                await System.Threading.Tasks.Task.Delay(1000);
                Console.WriteLine($"[qd] car {_quickDrive.SelectedCar?.Id}, {_quickDrive.Skins?.Count} skins");
            }
            // Test aid: ACTOOLS_AI_RANGE=<min>-<max>[:rev][:pw][:rnd=<0–1>][:n=<opponents>][:off][:aggr=<min>-<max>[,rev]] before the race.ini dump.
            var aiRange = Environment.GetEnvironmentVariable("ACTOOLS_AI_RANGE");
            if (!string.IsNullOrEmpty(aiRange) && _quickDrive != null) {
                var parts = aiRange.Split(':');
                var mm = parts[0].Split('-');
                _quickDrive.AiLevel = double.Parse(mm[1]);
                _quickDrive.AiLevelMin = double.Parse(mm[0]);
                _quickDrive.AiLevelReverse = parts.Contains("rev");
                _quickDrive.AiLevelPowerRatio = parts.Contains("pw");
                _quickDrive.AiLevelRandom = parts.Where(x => x.StartsWith("rnd=")).Select(x => double.Parse(x.Substring(4))).DefaultIfEmpty(0).First();
                foreach (var n in parts.Where(x => x.StartsWith("n="))) _quickDrive.Opponents = int.Parse(n.Substring(2));
                _quickDrive.AiLevelRange = !parts.Contains("off");
                foreach (var a in parts.Where(x => x.StartsWith("aggr="))) { // aggr=<min>-<max>[,rev]
                    var v = a.Substring(5).Split(',');
                    var am = v[0].Split('-');
                    _quickDrive.AiAggression = double.Parse(am[1]);
                    _quickDrive.AiAggressionMin = double.Parse(am[0]);
                    _quickDrive.AiAggressionRange = true;
                    _quickDrive.AiAggressionReverse = v.Contains("rev");
                    _quickDrive.AiAggressionRandom = 0;
                }
                Console.WriteLine($"[ai] {_quickDrive.DisplayAiLevel}, aggression {_quickDrive.DisplayAiAggression}, opponents {_quickDrive.Opponents}");
            }
            if (!string.IsNullOrEmpty(raceIniDump) && _quickDrive != null) {
                try {
                    System.IO.File.WriteAllText(raceIniDump, await _quickDrive.PreviewRaceIniAsync());
                } catch (Exception e) {
                    Console.Error.WriteLine("[race-ini] " + e.Message + (e is FirstFloor.ModernUI.Helpers.InformativeException i ? ": " + i.SolutionCommentary : ""));
                }
            }
            switch (page) {
                case "championships": {
                    Navigation.SelectedItem = DriveTab;
                    DriveNavigation.SelectedItem = ChampionshipsTab;
                    // Debugging aid (no AC start): the race.ini the next round would get.
                    var champDump = Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_INI_DUMP");
                    if (!string.IsNullOrEmpty(champDump)) {
                        await AcManager.Tools.Managers.UserChampionshipsManager.Instance.EnsureLoadedAsync();
                        var champId = Environment.GetEnvironmentVariable("ACTOOLS_CHAMP");
                        var champ = AcManager.Tools.Managers.UserChampionshipsManager.Instance.Enabled
                                .FirstOrDefault(x => champId == null || x.Id == champId || x.Id == champId + ".champ");
                        try {
                            var p = ChampionshipsPage.CreateStartProperties(champ, _quickDrive?.Assists.ToGameProperties());
                            var ini = new AcTools.DataFile.IniFile();
                            p.BasicProperties?.Set(ini);
                            p.ModeProperties?.Set(ini);
                            p.ConditionProperties?.Set(ini);
                            p.TrackProperties?.Set(ini);
                            System.IO.File.WriteAllText(champDump, ini.ToString());
                            // Test aid: a made-up race result (car indices by place, 0 = player) through CM’s own
                            // GameWrapper.Finished handler, which awards the points; AC isn’t started.
                            var fakeFinish = Environment.GetEnvironmentVariable("ACTOOLS_CHAMP_FAKE_FINISH");
                            if (!string.IsNullOrEmpty(fakeFinish)) {
                                var order = fakeFinish.Split(',').Select(int.Parse).ToArray();
                                var result = new AcTools.Processes.Game.Result {
                                    NumberOfSessions = 1,
                                    Sessions = new[] {
                                        new AcTools.Processes.Game.ResultSession {
                                            Name = "Race", Type = AcTools.Processes.Game.SessionType.Race, CarPerTakenPlace = order
                                        }
                                    }
                                };
                                var field = typeof(AcManager.Tools.SemiGui.GameWrapper).GetField("Finished",
                                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                                (field?.GetValue(null) as EventHandler<AcManager.Tools.SemiGui.GameFinishedArgs>)?.Invoke(null,
                                        new AcManager.Tools.SemiGui.GameFinishedArgs(p, result));
                                await System.Threading.Tasks.Task.Delay(1500);
                                Console.WriteLine($"[champ] after fake finish: {champ.CompletedEvents} done, P{champ.ChampionshipPlace}, {champ.ChampionshipPoints} pts; "
                                        + string.Join(", ", champ.Drivers.Select(x => $"{x.Name}={x.Points}")));
                            }
                        } catch (Exception e) {
                            Console.Error.WriteLine("[champ] " + e.Message);
                        }
                    }
                    break;
                }
                case "career":
                case "specialevents":
                    Navigation.SelectedItem = DriveTab;
                    DriveNavigation.SelectedItem = page == "career" ? CareerTab : SpecialEventsTab;
                    break;
                case "cars":
                    Navigation.SelectedItem = ContentTab;
                    break;
                case "tracks":
                    Navigation.SelectedItem = ContentTab;
                    ContentNavigation.SelectedItem = TracksTab;
                    break;
                case "online":
                    Navigation.SelectedItem = OnlineTab;
                    break;
                case "settings-cm":
                case "settings-proton":
                case "settings-video":
                case "settings-audio":
                case "settings-gameplay":
                case "settings-cameras":
                case "settings-appearance":
                case "settings-ingame":
                case "settings-presetspermode":
                case "settings-controls":
                case "settings-about":
                case "settings-csp":
                case "settings-csp-config":
                case "settings-csp-data":
                    if (page == "settings-csp-config") {
                        CspPage.OpenSettings = true;
                        page = "settings-csp";
                    } else if (page == "settings-csp-data") {
                        // ACTOOLS_CSP_DATA_LIST: which list (0–5: cars configs, textures, VAO, tracks configs, VAO, backgrounds).
                        CspPage.OpenData = int.TryParse(Environment.GetEnvironmentVariable("ACTOOLS_CSP_DATA_LIST"), out var list) ? list : 0;
                        page = "settings-csp";
                    }
                    Navigation.SelectedItem = SettingsTab;
                    var name = page.Substring(9);
                    SettingsNavigation.SelectedItem = this.FindControl<TabItem>("Settings" + (name == "cm" ? "Cm" : name == "ingame" ? "InGame" : name == "presetspermode" ? "PresetsPerMode" : char.ToUpper(name[0]) + name.Substring(1)) + "Tab");
                    var searchQuery = Environment.GetEnvironmentVariable("ACTOOLS_SETTINGS_SEARCH");
                    if (!string.IsNullOrEmpty(searchQuery) && SettingsSearchHost.Content is Controls.SettingsSearch searchBox) {
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => searchBox.SearchNow(searchQuery,
                                Environment.GetEnvironmentVariable("ACTOOLS_SETTINGS_SEARCH_GO") == "1"), TimeSpan.FromMilliseconds(1200));
                    }
                    break;
                case "skins":
                case "showrooms":
                case "weather":
                case "replays":
                case "install":
                case "updates":
                case "contenttools":
                case "serverpresets":
                case "apps":
                case "genericmods":
                case "ppfilters":
                case "raceresults":
                case "driverfonts":
                case "screenshots":
                case "laptimes":
                    if (page == "laptimes") page = "lapTimes";
                    if (page == "genericmods") page = "genericMods";
                    if (page == "ppfilters") page = "ppFilters";
                    if (page == "raceresults") page = "raceResults";
                    if (page == "driverfonts") page = "driverFonts";
                    if (page == "contenttools") page = "contentTools";
                    if (page == "serverpresets") page = "serverPresets";
                    Navigation.SelectedItem = ContentTab;
                    ContentNavigation.SelectedItem = this.FindControl<TabItem>(char.ToUpper(page[0]) + page.Substring(1) + "Tab");
                    break;
            }
            // Race UI checks without starting AC: the overlay in its “AC is running” state, or the results window for a
            // race_out.json-style file given in ACTOOLS_RACE_RESULT.
            Window target = this;
            if ((page == "race-running" || page == "race-result") && _quickDrive?.SelectedCar != null && _quickDrive.SelectedLayout != null) {
                var properties = new AcTools.Processes.Game.StartProperties(new AcTools.Processes.Game.BasicProperties {
                    CarId = _quickDrive.SelectedCar.Id,
                    TrackId = _quickDrive.SelectedLayout.MainTrackObject.Id,
                    TrackConfigurationId = _quickDrive.SelectedLayout.LayoutId
                }, null, null, null, new AcTools.Processes.Game.RaceProperties());
                if (page == "race-running") {
                    var ui = new Platform.AvaloniaGameUi();
                    ui.Show(properties, AcManager.Tools.SemiGui.GameMode.Race);
                    ui.OnProgress(AcTools.Processes.Game.ProgressState.Waiting);
                } else {
                    var file = Environment.GetEnvironmentVariable("ACTOOLS_RACE_RESULT");
                    var result = file == null ? null
                            : Newtonsoft.Json.JsonConvert.DeserializeObject<AcTools.Processes.Game.Result>(System.IO.File.ReadAllText(file));
                    RaceResultWindow.Show(properties, result, null);
                    target = RaceResultWindow.Last;
                }
            }

            // Batch check: select every item of the visible content list; with a test AC folder, apply one action.
            if (Environment.GetEnvironmentVariable("ACTOOLS_SELECT_ALL") == "1") {
                await System.Threading.Tasks.Task.Delay(1500);
                var list = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<ListBox>()
                        .FirstOrDefault(x => x.Name == "List" && x.IsEffectivelyVisible);
                list?.SelectAll();
                var batchTest = Environment.GetEnvironmentVariable("ACTOOLS_BATCH_TEST");
                if (!string.IsNullOrEmpty(batchTest) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                    await System.Threading.Tasks.Task.Delay(500);
                    var bar = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<Controls.BatchBar>()
                            .FirstOrDefault(x => x.IsEffectivelyVisible);
                    if (Environment.GetEnvironmentVariable("ACTOOLS_ANALYZER_TEST")?.Contains("ratings") == true) AcManager.Tools.Helpers.SettingsHolder.Content.RateCars = true;
                    if (bar != null) await bar.ApplyByIdAsync(batchTest);
                }
            }

            // Update preview check (only with a test AC folder): “track:<id>[/<layout>]:<image>” or “weather:<id>:<image>”. The
            // race is replaced by printing the race.ini it would use; the image stands in for the shot taken in it.
            var previewShotTest = Environment.GetEnvironmentVariable("ACTOOLS_PREVIEW_SHOT_TEST");
            if (!string.IsNullOrEmpty(previewShotTest) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT")) && _quickDrive != null) {
                var parts = previewShotTest.Split(new[] { ':' }, 3);
                Platform.PreviewShots.TestShot = parts[2];
                _quickDrive.RunWithOverride = async () => {
                    var ini = await _quickDrive.PreviewRaceIniAsync();
                    Console.WriteLine("[preview-shot] race.ini: " + string.Join(" ", ini.Split('\n').Select(x => x.Trim())
                            .Where(x => x.StartsWith("TRACK=") || x.StartsWith("CONFIG_TRACK=") || x.StartsWith("NAME=") && x.Length < 40)));
                };
                if (parts[0] == "track") {
                    var ids = parts[1].Split('/');
                    var track = await AcManager.Tools.Managers.TracksManager.Instance.GetByIdAsync(ids[0]);
                    var layout = ids.Length > 1 ? track?.GetLayoutByLayoutId(ids[1]) : track;
                    if (layout != null) {
                        await Platform.PreviewShots.ShotAndApplyAsync(layout.PreviewImage, true, Platform.PreviewShots.KeyTrack, () => _quickDrive.RunWithAsync(layout, null));
                        Console.WriteLine($"[preview-shot] {layout.PreviewImage}: " + (System.IO.File.Exists(layout.PreviewImage) ? new System.IO.FileInfo(layout.PreviewImage).Length + " bytes" : "missing"));
                    }
                } else {
                    var weather = await AcManager.Tools.Managers.WeatherManager.Instance.GetByIdAsync(parts[1]);
                    if (weather != null) {
                        await Platform.PreviewShots.ShotAndApplyAsync(weather.PreviewImage, false, Platform.PreviewShots.KeyWeather, () => _quickDrive.RunWithAsync(null, weather));
                        Console.WriteLine($"[preview-shot] {weather.PreviewImage}: " + (System.IO.File.Exists(weather.PreviewImage) ? new System.IO.FileInfo(weather.PreviewImage).Length + " bytes" : "missing"));
                    }
                }
                Console.WriteLine("[preview-shot] quick drive after: " + _quickDrive.SelectedLayout?.IdWithLayout + ", " + _quickDrive.SelectedWeather?.Id);
            }

            // Key binding editor check (only with a test AC folder): presses “Assign” on the first key setting shown, then the
            // given key (an Avalonia key name, e.g. F9).
            if (Environment.GetEnvironmentVariable("ACTOOLS_SHARE_TEST") != null) { // the page’s first Share button, stopping before the upload
                await System.Threading.Tasks.Task.Delay(1500);
                var bar = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<Controls.PresetsBar>().FirstOrDefault(x => x.ShareType != null);
                if (bar != null) await bar.ShareForTestsAsync();
                else Console.WriteLine("[share] no presets bar with sharing on this page");
            }
            var keyAssignTest = Environment.GetEnvironmentVariable("ACTOOLS_KEY_ASSIGN_TEST");
            if (!string.IsNullOrEmpty(keyAssignTest) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))
                    && Enum.TryParse<global::Avalonia.Input.Key>(keyAssignTest, out var testKey)) {
                await System.Threading.Tasks.Task.Delay(1000);
                var assign = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<Button>()
                        .FirstOrDefault(x => x.IsEffectivelyVisible && Equals(x.Content, "Assign"));
                if (assign == null) {
                    Console.Error.WriteLine("[key-assign] no Assign button");
                } else {
                    assign.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await System.Threading.Tasks.Task.Delay(200);
                    Console.WriteLine("[key-assign] waiting: " + Equals(assign.Content, "Cancel"));
                    RaiseEvent(new global::Avalonia.Input.KeyEventArgs { RoutedEvent = global::Avalonia.Input.InputElement.KeyDownEvent, Key = testKey, Source = this });
                    await System.Threading.Tasks.Task.Delay(1500);
                    Console.WriteLine("[key-assign] done, button: " + assign.Content);
                }
            }

            // Car analyzer check (after ACTOOLS_BATCH_TEST=Analyze): prints what was found; with a test AC folder,
            // “fix=<name>” applies the first fix of that issue (“donor=<car>” and “loss=<0…0.95>” answer its dialogs).
            var analyzerTest = Environment.GetEnvironmentVariable("ACTOOLS_ANALYZER_TEST");
            if (!string.IsNullOrEmpty(analyzerTest)) {
                Controls.CarAnalyzerView analyzer = null;
                for (var i = 0; i < 600 && analyzer?.Loaded != true; i++) {
                    await System.Threading.Tasks.Task.Delay(200);
                    analyzer = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<Controls.CarAnalyzerView>().FirstOrDefault();
                }
                if (analyzer?.Loaded != true) {
                    Console.Error.WriteLine("[analyzer] not loaded");
                } else {
                    foreach (var details in analyzer.Found) {
                        Console.WriteLine($"[analyzer] {details.Car.Id}: " + string.Join(" | ", details.Aspects.Select(x => x.DisplayName + " → "
                                + string.Join(", ", x.Fixes.Select(y => y.FixCaption ?? "Fix it")))));
                    }
                    var parts = analyzerTest.Split(';').Select(x => x.Split(new[] { '=' }, 2)).ToDictionary(x => x[0], x => x.Length > 1 ? x[1] : "");
                    if (parts.TryGetValue("donor", out var donor)) AcManager.Pages.Dialogs.SelectCarDialog.AutoAnswer = donor;
                    if (parts.TryGetValue("loss", out var loss)) AcManager.Pages.Dialogs.CarTransmissionLossSelector.AutoAnswer = double.Parse(loss, System.Globalization.CultureInfo.InvariantCulture);
                    if (parts.TryGetValue("fix", out var fixName) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                        Console.WriteLine($"[analyzer] fix “{fixName}”: " + await analyzer.FixByNameAsync(fixName));
                    }
                    if (parts.ContainsKey("ratings")) {
                        for (var i = 0; i < 300 && analyzer.Found.Any(x => x.RatingMode && (x.Ratings == null || x.RatingLoading)); i++) {
                            await System.Threading.Tasks.Task.Delay(200);
                        }
                        foreach (var details in analyzer.Found.Where(x => x.Ratings != null)) {
                            Console.WriteLine($"[analyzer] {details.Car.Id} ratings: " + string.Join(" | ",
                                    details.Ratings.Select(x => $"{Controls.CarAnalyzerView.RatingText(x.Rate)} {x.Message}")));
                        }
                    }
                    await System.Threading.Tasks.Task.Delay(500);
                }
            }

            // Content error fixes: lists the solutions for the first error shown; with a test AC folder, runs the one given.
            var fixTest = Environment.GetEnvironmentVariable("ACTOOLS_FIX_TEST");
            if (!string.IsNullOrEmpty(fixTest)) {
                await System.Threading.Tasks.Task.Delay(800);
                var row = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this).OfType<Controls.ErrorRow>().FirstOrDefault(x => x.IsEffectivelyVisible);
                var sandbox = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"));
                if (row == null) Console.Error.WriteLine("[fix-test] no error shown");
                else await row.TestAsync(sandbox && int.TryParse(fixTest, out var index) ? index : (int?)null);
            }

            // Previews check (only with a test AC folder): lists CM’s preview presets, then shoots the selected car’s skins
            // with the one named, through the same path as the Previews menu (without the question).
            var previewsTest = Environment.GetEnvironmentVariable("ACTOOLS_PREVIEWS_TEST");
            if (!string.IsNullOrEmpty(previewsTest) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))
                    && CarsPage.Content is CarsLibraryPage { DataContext: CarsLibraryViewModel carsVm }) {
                var presets = Platform.PreviewUpdater.GetPresets();
                Console.WriteLine("[previews] presets: " + string.Join(", ", presets.Select(x => x.DisplayName + (x.IsBuiltIn ? "" : "*"))));
                Console.WriteLine("[previews] unavailable: " + (Platform.PreviewUpdater.WhyUnavailable() ?? "-"));
                var preset = presets.FirstOrDefault(x => x.DisplayName == previewsTest);
                if (carsVm.Selected == null) await System.Threading.Tasks.Task.Delay(1000);
                if (preset != null && carsVm.Selected != null) {
                    var started = DateTime.Now;
                    await CarsLibraryPage.UpdatePreviewsAsync(carsVm, preset, false);
                    Console.WriteLine($"[previews] done in {(DateTime.Now - started).TotalSeconds:F0} s");
                }
            }

            // Map and outline check: ACTOOLS_TRACK_MAP_TEST=<track id>:<outline rotation>[:save] renders both in the editor
            // for that track; “save” (only with a test AC folder) saves them too.
            var trackMapTest = Environment.GetEnvironmentVariable("ACTOOLS_TRACK_MAP_TEST")?.Split(':');
            if (trackMapTest != null && TracksPage.Content is TracksLibraryPage { DataContext: TracksLibraryViewModel tracksVm } tracksPage) {
                var track = AcManager.Tools.Managers.TracksManager.Instance.GetById(trackMapTest[0]);
                if (track != null) {
                    tracksVm.Selected = track;
                    await System.Threading.Tasks.Task.Delay(500);
                    var editor = tracksPage.ShowMapEditor();
                    if (editor != null) {
                        await editor.RenderMapAsync();
                        if (trackMapTest.Length > 1 && double.TryParse(trackMapTest[1], out var rotation)) editor.SetOutline(rotation);
                        await editor.RenderOutlineAsync();
                        if (trackMapTest.Length > 2 && trackMapTest[2] == "save" && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                            editor.SaveBoth();
                        }
                        Console.WriteLine("[track-map] done");
                    }
                }
            }

            // Car race textures check (only with a test AC folder): ACTOOLS_RACE_TEXTURES_TEST=<car id>:<track id>:<weather id>
            // runs the car’s cm_textures.json/.lua as before a race (26 °C, wind 12 km/h from 200°); textures go into its skins.
            var texturesTest = Environment.GetEnvironmentVariable("ACTOOLS_RACE_TEXTURES_TEST")?.Split(':');
            if (texturesTest?.Length >= 2 && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(texturesTest[0]);
                var track = AcManager.Tools.Managers.TracksManager.Instance.GetById(texturesTest[1]);
                var weather = texturesTest.Length > 2 ? AcManager.Tools.Managers.WeatherManager.Instance.GetById(texturesTest[2]) : null;
                if (car != null) {
                    await car.SkinsManager.EnsureLoadedAsync();
                    await System.Threading.Tasks.Task.Run(() => car.PrepareRaceTextures(new AcManager.Tools.Objects.CarObject.RaceTexturesContext {
                        Track = track, Weather = weather, Temperature = 26, Wind = 12, WindDirection = 200
                    }));
                    Console.WriteLine($"[race-textures] done for {car.Id} (track {track?.Id ?? "-"}, weather {weather?.Id ?? "-"})");
                }
            }

            // Livery icon check: ACTOOLS_LIVERY_TEST=<car id>:<skin id>[:<style>:<shape>][:save|:saveall] opens the editor for that
            // skin (on the skins page); saving only with a test AC folder.
            var liveryTest = Environment.GetEnvironmentVariable("ACTOOLS_LIVERY_TEST")?.Split(':');
            for (var i = 0; liveryTest != null && i < 30 && SkinsPage.Content == null; i++) await System.Threading.Tasks.Task.Delay(100);
            if (liveryTest?.Length >= 2 && SkinsPage.Content is SkinsLibraryPage { DataContext: SkinsLibraryViewModel skinsVm } skinsPage) {
                var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(liveryTest[0]);
                if (car != null) {
                    skinsVm.Cars.Selected = car;
                    await car.SkinsManager.EnsureLoadedAsync();
                    await System.Threading.Tasks.Task.Delay(500);
                    skinsVm.Selected = car.SkinsManager.GetById(liveryTest[1]);
                    var editor = skinsPage.ShowLiveryEditor();
                    if (editor != null && liveryTest.Length >= 4) editor.Choose(liveryTest[2], liveryTest[3]);
                    var sandbox = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"));
                    if (editor != null && sandbox && liveryTest.Last() == "save") editor.SaveCurrent();
                    if (editor != null && sandbox && liveryTest.Last() == "saveall") await editor.SaveAll(false);
                    Console.WriteLine("[livery] editor shown");
                }
            }

            // Paint shop check: ACTOOLS_PAINTSHOP_TEST=<car id>:<skin id>[:enable=<item>][:color=<RRGGBB>][:number=<n>][:flag=<country>][:texture=<name>]
            // [:save|:savenew=<id>|:close] opens the paint shop for that skin (on the skins page), lists the items, applies the
            // changes and, only with a test AC folder, saves.
            var paintShopTest = Environment.GetEnvironmentVariable("ACTOOLS_PAINTSHOP_TEST")?.Split(':');
            for (var i = 0; paintShopTest != null && i < 30 && SkinsPage.Content == null; i++) await System.Threading.Tasks.Task.Delay(100);
            if (paintShopTest?.Length >= 2 && SkinsPage.Content is SkinsLibraryPage { DataContext: SkinsLibraryViewModel psVm } psPage) {
                var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(paintShopTest[0]);
                if (car != null) {
                    psVm.Cars.Selected = car;
                    await car.SkinsManager.EnsureLoadedAsync();
                    await System.Threading.Tasks.Task.Delay(500);
                    psVm.Selected = car.SkinsManager.GetById(paintShopTest[1]);
                    var editor = psPage.ShowPaintShop();
                    if (editor != null && await editor.Loaded) {
                        foreach (var item in editor.Items) {
                            Console.WriteLine($"[paintshop] {item.GetType().Name} “{item.DisplayName}” enabled={item.Enabled} guessed={item.Guessed} "
                                    + $"textures={string.Join(",", item.GetAffectedTextures())}");
                        }
                        foreach (var arg in paintShopTest.Skip(2)) {
                            var kv = arg.Split(new[] { '=' }, 2);
                            var value = kv.Length > 1 ? kv[1] : null;
                            switch (kv[0]) {
                                case "enable":
                                    var toEnable = editor.Items.FirstOrDefault(x => x.DisplayName == value);
                                    if (toEnable != null) toEnable.Enabled = true;
                                    break;
                                case "color":
                                    var paint = editor.Items.OfType<AcManager.PaintShop.CarPaint>().FirstOrDefault(x => x.Enabled)
                                            ?? editor.Items.OfType<AcManager.PaintShop.CarPaint>().FirstOrDefault();
                                    if (paint != null) {
                                        paint.Enabled = true;
                                        var c = global::Avalonia.Media.Color.Parse("#" + value);
                                        paint.Color = System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);
                                    }
                                    break;
                                case "number":
                                    editor.SkinNumber = int.Parse(value ?? "1");
                                    break;
                                case "flag":
                                    editor.SkinFlagCountry = value;
                                    break;
                            }
                            await System.Threading.Tasks.Task.Delay(300);
                        }
                        editor.RefreshPersonal();
                        var texture = paintShopTest.FirstOrDefault(x => x.StartsWith("texture="))?.Substring(8);
                        if (texture != null) editor.SelectTexture(texture);
                        var sandbox = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"));
                        var last = paintShopTest.Last();
                        if (sandbox && (last == "save" || last.StartsWith("savenew="))) {
                            if (last.StartsWith("savenew=")) editor.SetSaveAsNew(true, last.Substring(8));
                            await editor.SaveAsync();
                            Console.WriteLine("[paintshop] saved");
                        }
                        if (last == "close") {
                            editor.Close();
                            Console.WriteLine("[paintshop] closed");
                        }
                    }
                    Console.WriteLine("[paintshop] editor shown");
                }
            }

            // Refresh button check: “refresh” presses it once the file with this name exists.
            var refreshTest = Environment.GetEnvironmentVariable("ACTOOLS_REFRESH_TEST");
            if (!string.IsNullOrEmpty(refreshTest)) {
                for (var i = 0; i < 100 && !System.IO.File.Exists(refreshTest); i++) await System.Threading.Tasks.Task.Delay(200);
                await RefreshContentAsync();
            }

            // Install page check: scans the given source and stops at “choose what to install” (never confirms).
            var installTest = Environment.GetEnvironmentVariable("ACTOOLS_INSTALL_TEST");
            if (page == "install" && !string.IsNullOrEmpty(installTest)) InstallViewModel.Add(new[] { installTest });

            await System.Threading.Tasks.Task.Delay(int.TryParse(Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_DELAY"), out var delay) ? delay : 3000);
            if (Environment.GetEnvironmentVariable("ACTOOLS_A11Y_DUMP") == "1") Controls.AccessibleNames.Dump(this);
            if (Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SCROLL") == "end") {
                // Scrolls every visible scroll viewer to the bottom, to check parts of long pages.
                foreach (var viewer in global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(this)
                        .OfType<ScrollViewer>().Where(x => x.IsEffectivelyVisible)) {
                    viewer.ScrollToEnd();
                }
                await System.Threading.Tasks.Task.Delay(500);
            }
            var size = new global::Avalonia.PixelSize((int)target.Bounds.Width, (int)target.Bounds.Height);
            using var bitmap = new global::Avalonia.Media.Imaging.RenderTargetBitmap(size);
            bitmap.Render(target);
            bitmap.Save(path);
            if (originalMode.HasValue) _quickDrive.Mode = originalMode.Value;
        }

        /// <summary>Switches to Quick Drive with the given car (and skin) or track layout selected.</summary>
        /// <summary>A race with the current Quick Drive choices but this layout or weather (for new previews).</summary>
        internal System.Threading.Tasks.Task RunQuickDriveWithAsync(AcManager.Tools.Objects.TrackObjectBase layout, AcManager.Tools.Objects.WeatherObject weather) {
            return _quickDrive?.RunWithAsync(layout, weather) ?? System.Threading.Tasks.Task.CompletedTask;
        }

        internal QuickDriveViewModel QuickDriveForTests => _quickDrive;

        public void Drive(AcManager.Tools.Objects.CarObject car, AcManager.Tools.Objects.CarSkinObject skin,
                AcManager.Tools.Objects.TrackObjectBase layout, AcManager.Tools.Objects.CarSetupObject setup = null) {
            if (_quickDrive == null) return;
            if (car != null) {
                if (skin != null) car.SelectedSkin = skin;
                _quickDrive.SelectedCar = car;
                if (skin != null && _quickDrive.Skins.Contains(skin)) _quickDrive.SelectedSkin = skin;
            }
            if (layout != null) {
                _quickDrive.SelectedTrack = layout.MainTrackObject;
                _quickDrive.SelectedLayout = layout;
            }
            if (setup != null) _quickDrive.CarSetup = setup;
            Navigation.SelectedItem = DriveTab;
        }

        internal static System.Windows.Forms.Keys? ToVirtualKey(global::Avalonia.Input.Key key) {
            return System.Enum.TryParse<System.Windows.Input.Key>(key.ToString(), out var wpf)
                    ? (System.Windows.Forms.Keys)System.Windows.Input.KeyInterop.VirtualKeyFromKey(wpf) : (System.Windows.Forms.Keys?)null;
        }

        private void OnAnyKeyDown(object sender, KeyEventArgs e) {
            if (ToVirtualKey(e.Key) is System.Windows.Forms.Keys vk) AcTools.Windows.LinuxKeyboardState.Set(vk, true);
            if (ControlsPage.OnKeyDown(e.Key)) {
                e.Handled = true;
            } else if ((e.Key == global::Avalonia.Input.Key.F5 || e.Key == global::Avalonia.Input.Key.Enter) && e.KeyModifiers == global::Avalonia.Input.KeyModifiers.None
                    && FocusManager?.GetFocusedElement() is Control focused
                    && (focused as ListBox ?? global::Avalonia.LogicalTree.LogicalExtensions.FindLogicalAncestorOfType<ListBox>(focused)) is ListBox list
                    && list.SelectedItem is AcManager.Tools.AcObjectsNew.AcCommonObject selected) {
                // F5 reloads the selected item; Enter opens Quick Drive with it (cars and tracks; nothing is started).
                if (e.Key == global::Avalonia.Input.Key.F5) {
                    selected.ReloadCommand.Execute(null);
                    e.Handled = true;
                } else if (list.DataContext?.GetType().GetProperty("DriveCommand")?.GetValue(list.DataContext) is System.Windows.Input.ICommand drive
                        && drive.CanExecute(null)) {
                    drive.Execute(null);
                    e.Handled = true;
                }
            } else if (e.Key == global::Avalonia.Input.Key.R && e.KeyModifiers == global::Avalonia.Input.KeyModifiers.Control && RefreshButton.IsVisible) {
                _ = RefreshContentAsync();
                e.Handled = true;
            } else if (e.Key == global::Avalonia.Input.Key.F && e.KeyModifiers == global::Avalonia.Input.KeyModifiers.Control) {
                // Ctrl+F: the filter box of the page on screen.
                var filter = FindVisibleFilter(Navigation);
                if (filter != null) {
                    filter.Focus();
                    filter.SelectAll();
                    e.Handled = true;
                }
            }
        }

        /// <summary>Refresh button and Ctrl+R: content added or removed outside of the app.</summary>
        internal async System.Threading.Tasks.Task RefreshContentAsync() {
            if (!RefreshButton.IsEnabled) return;
            RefreshButton.IsEnabled = false;
            RefreshButton.Content = "Refreshing…";
            try {
                var message = await Platform.ContentRefresh.RunAsync();
                Console.WriteLine("[refresh] " + message.Replace("\n", "; "));
                Notify("Content refreshed", message, NotificationType.Information);
            } catch (Exception e) {
                FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t refresh content", e);
            } finally {
                RefreshButton.Content = "Refresh";
                RefreshButton.IsEnabled = true;
            }
        }

        private static TextBox FindVisibleFilter(global::Avalonia.Visual root) {
            foreach (var child in global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root)) {
                if (child is TextBox box && box.IsEffectivelyVisible && box.PlaceholderText?.StartsWith("Filter") == true) return box;
            }
            return null;
        }

        private void OnAnyKeyUp(object sender, KeyEventArgs e) {
            if (ToVirtualKey(e.Key) is System.Windows.Forms.Keys vk) AcTools.Windows.LinuxKeyboardState.Set(vk, false);
        }

        private Action _raceCancel, _raceSubCancel;

        /// <summary>Race overlay, driven by AvaloniaGameUi.</summary>
        public void ShowRace(string title, string details, Action cancel) {
            _raceCancel = cancel;
            _raceSubCancel = null;
            RaceTitle.Text = title;
            RaceDetails.Text = details ?? "";
            RaceDetails.IsVisible = !string.IsNullOrEmpty(details);
            RaceCancel.Content = "Cancel";
            RaceCancel.IsEnabled = true;
            RaceOverlay.IsVisible = true;
            Title = "Content Manager (in game)";
        }

        public void UpdateRace(string message, FirstFloor.ModernUI.Dialogs.AsyncProgressEntry? sub, Action subCancel, string cancelLabel = null) {
            RaceMessage.Text = message ?? "";
            _raceSubCancel = subCancel;
            var progress = sub?.Progress;
            RaceProgress.IsIndeterminate = sub == null || sub.Value.IsIndeterminate || progress == null;
            if (progress.HasValue) RaceProgress.Value = progress.Value;
            RaceSubMessage.Text = sub?.Message ?? "";
            RaceSubMessage.IsVisible = !string.IsNullOrEmpty(sub?.Message);
            RaceCancel.Content = cancelLabel ?? "Cancel";
        }

        public void HideRace() {
            if (!RaceOverlay.IsVisible) return;
            RaceOverlay.IsVisible = false;
            _raceCancel = _raceSubCancel = null;
            Title = "Content Manager";
        }

        private void OnRaceCancel(object sender, global::Avalonia.Interactivity.RoutedEventArgs e) {
            if (_raceSubCancel != null) {
                _raceSubCancel();
                _raceSubCancel = null;
                return;
            }
            RaceCancel.IsEnabled = false;
            RaceMessage.Text = "Stopping…";
            _raceCancel?.Invoke();
        }

        /// <summary>Content → install, for archives and links passed to the app.</summary>
        public void ShowInstall() {
            Navigation.SelectedItem = ContentTab;
            ContentNavigation.SelectedItem = InstallTab;
        }

        public void ShowOnline() {
            Navigation.SelectedItem = OnlineTab;
        }

        /// <summary>As CM’s pages: Discord shows “Preparing to race” with the page while one of the race pages is open.</summary>
        internal void UpdateDiscordPage() {
            string details = null;
            if (Navigation.SelectedItem == OnlineTab) {
                details = "Online";
            } else if (Navigation.SelectedItem == DriveTab) {
                details = DriveNavigation.SelectedItem == QuickDriveTab ? "Quick Drive"
                        : DriveNavigation.SelectedItem == CareerTab ? "Career"
                        : DriveNavigation.SelectedItem == SpecialEventsTab ? "Challenges"
                        : DriveNavigation.SelectedItem == ChampionshipsTab ? "Championships" : null;
            }
            Platform.LinuxDiscord.SetPage(details);
        }

        public void ShowQuickDrive() {
            Navigation.SelectedItem = DriveTab;
            DriveNavigation.SelectedItem = QuickDriveTab;
        }

        public void BringToFront() {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        public void Notify(string title, string message, NotificationType type, Action click = null) {
            _notifications?.Show(new Notification(title, message, type, TimeSpan.FromSeconds(type == NotificationType.Error ? 10 : 5), click));
        }

        public void ShowWaiting(WaitingDialog dialog) {
            _waiting.Add(dialog);
            UpdateWaiting();
        }

        public void HideWaiting(WaitingDialog dialog) {
            _waiting.Remove(dialog);
            UpdateWaiting();
        }

        private void UpdateWaiting() {
            var top = _waiting.Count > 0 ? _waiting[_waiting.Count - 1] : null;
            WaitingOverlay.DataContext = top;
            WaitingOverlay.IsVisible = top != null;
        }

        private void OnWaitingCancel(object sender, RoutedEventArgs e) {
            (WaitingOverlay.DataContext as WaitingDialog)?.Cancel();
        }

        public void SetTaskbarProgress(TaskbarState state, double value) {
            Title = state == TaskbarState.NoProgress || state == TaskbarState.Paused
                    ? "Content Manager"
                    : state == TaskbarState.Indeterminate ? "Content Manager (working…)" : $"Content Manager ({value:P0})";
        }
    }
}
