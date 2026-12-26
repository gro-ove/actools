using System.Linq;
using AcManager.Avalonia.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AcManager.Avalonia.Views {
    public partial class QuickDrivePage : UserControl {
        public QuickDrivePage() {
            InitializeComponent();
            Controls.RateMenu.Attach(CarList);
            Controls.RateMenu.Attach(TrackList);
            // Test aid: ACTOOLS_CANDIDATES=<filter>[|<filter>…]: opens the editor and adds the cars each filter shows.
            var candidatesTest = System.Environment.GetEnvironmentVariable("ACTOOLS_CANDIDATES");
            if (!string.IsNullOrEmpty(candidatesTest)) {
                CarList.Loaded += async (s, e) => {
                    await System.Threading.Tasks.Task.Delay(2000);
                    if (!(DataContext is QuickDriveViewModel vm)) return;
                    vm.OpponentsSource = OpponentsSource.Candidates;
                    var editor = ShowCandidatesEditor();
                    await System.Threading.Tasks.Task.Delay(500);
                    foreach (var f in candidatesTest.Split('|')) {
                        editor.Pick(f);
                        await System.Threading.Tasks.Task.Delay(300);
                        editor.AddSelected();
                    }
                    System.Console.WriteLine($"[candidates] {vm.CandidatesSummary}: {vm.CandidatesString}");
                };
            }
            if (System.Environment.GetEnvironmentVariable("ACTOOLS_RATE_MENU") == "1") { // test aid: open the selected car’s menu
                CarList.Loaded += async (s, e) => {
                    await System.Threading.Tasks.Task.Delay(2500);
                    CarList.ScrollIntoView(CarList.SelectedItem);
                    await System.Threading.Tasks.Task.Delay(300);
                    var container = CarList.ContainerFromItem(CarList.SelectedItem);
                    var menu = container?.ContextMenu;
                    if (menu != null) Controls.RateMenu.Fill(menu, container.DataContext as AcManager.Tools.AcObjectsNew.AcObjectNew);
                    menu?.Open(container);
                    await System.Threading.Tasks.Task.Delay(500);
                    if (menu == null || !(CarList.SelectedItem is AcManager.Tools.AcObjectsNew.AcObjectNew car)) return;
                    System.Console.WriteLine("[rate] menu: " + string.Join(" | ", menu.Items.OfType<MenuItem>().Select(x => $"{x.Header}{(x.IsChecked ? " (on)" : "")}")));
                    foreach (var header in new[] { "★★★★☆", "Add to favourites" }) {
                        menu.Items.OfType<MenuItem>().First(x => (string)x.Header == header)
                            .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                    }
                    System.Console.WriteLine($"[rate] {car.Id}: rating {car.Rating}, favourite {car.IsFavourite}");
                    menu.Close();
                    Controls.RateMenu.Fill(menu, car);
                    menu.Open(container);
                    await System.Threading.Tasks.Task.Delay(500);
                    System.Console.WriteLine("[rate] menu: " + string.Join(" | ", menu.Items.OfType<MenuItem>().Select(x => $"{x.Header}{(x.IsChecked ? " (on)" : "")}")));
                    menu.Close();
                };
            }
            // Saved Quick Drive setups (CM’s Presets folder, “Quick Drive (Linux)”).
            DataContextChanged += (s, e) => {
                if (DataContext is QuickDriveViewModel vm) {
                    // CM’s selection lists (brands, categories, countries, DLCs, ratings and favourites, tags), as on the
                    // content pages; they set the search box, so Random picks from what they show.
                    if (CarFilterRow.Children.OfType<Controls.FilterByButton>().FirstOrDefault() == null) {
                        var carsBy = new Controls.FilterByButton(true, x => vm.CarsFilter = x ?? "");
                        var tracksBy = new Controls.FilterByButton(false, x => vm.TracksFilter = x ?? "");
                        DockPanel.SetDock(carsBy, Dock.Right);
                        DockPanel.SetDock(tracksBy, Dock.Right);
                        CarFilterRow.Children.Insert(0, carsBy);
                        TrackFilterRow.Children.Insert(0, tracksBy);
                        var openTab = System.Environment.GetEnvironmentVariable("ACTOOLS_FILTERBY"); // screenshots: “cars:brands”, “tracks:countries”
                        if (!string.IsNullOrEmpty(openTab) && openTab.Contains(':')) {
                            var parts = openTab.Split(':');
                            global::Avalonia.Threading.DispatcherTimer.RunOnce(() => (parts[0] == "tracks" ? tracksBy : carsBy).Open(parts[1]),
                                    System.TimeSpan.FromMilliseconds(1500));
                        }
                    }
                    var bar = new Controls.PresetsBar(new QuickDrivePresets(vm), "");
                    PresetsHost.Content = bar;
                    var test = System.Environment.GetEnvironmentVariable("ACTOOLS_QDPRESET_TEST"); // saves a preset (use a test data folder)
                    if (!string.IsNullOrEmpty(test)) global::Avalonia.Threading.DispatcherTimer.RunOnce(() => bar.Save(test), System.TimeSpan.FromMilliseconds(1500));
                    var subpage = System.Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SUBPAGE");
                    if (subpage == "extended" || subpage == "real") { // screenshots; “real” also looks up real conditions (use a test data folder)
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => {
                            var dateTest = System.Environment.GetEnvironmentVariable("ACTOOLS_DATE_TEST"); // yyyy-mm-dd (saved: test data folder)
                            if (System.DateTime.TryParse(dateTest, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)) {
                                vm.UseSpecificDate = true;
                                vm.SpecificDate = date;
                            }
                            ExtendedButton.Flyout?.ShowAt(ExtendedButton);
                            if (subpage == "real") vm.RealConditionsCommand.Execute();
                        }, System.TimeSpan.FromMilliseconds(1500));
                    }
                    if (subpage == "grid") { // screenshots: the custom grid editor (with ACTOOLS_GRID_TEST=1, filled from a filter; test data folder)
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => {
                            if (System.Environment.GetEnvironmentVariable("ACTOOLS_GRID_TEST") == "1") {
                                vm.OpponentsSource = OpponentsSource.Grid;
                                vm.Grid.Entries.Clear();
                                vm.Grid.Entries.Add(new RaceGridEntry { Car = vm.SelectedCar, Name = "Test Driver", Nationality = "Italy", AiLevel = 92, Ballast = 30 });
                                foreach (var car in AcManager.Tools.Managers.CarsManager.Instance.Enabled.Where(x => x.Id.StartsWith("ks_mazda_mx5")).Take(3)) {
                                    vm.Grid.Entries.Add(new RaceGridEntry { Car = car, Restrictor = 10 });
                                }
                            }
                            var editor = ShowGridEditor();
                            // Grid presets (test data folder): save the grid under a name, or load one.
                            var save = System.Environment.GetEnvironmentVariable("ACTOOLS_GRID_PRESET_SAVE");
                            if (!string.IsNullOrEmpty(save)) editor?.Presets.Save(save);
                            var load = System.Environment.GetEnvironmentVariable("ACTOOLS_GRID_PRESET_LOAD");
                            if (!string.IsNullOrEmpty(load)) {
                                System.Console.Error.WriteLine($"[grid-preset] load {load}: {editor?.Presets.LoadByName(load)}, "
                                        + $"{vm.Grid.Entries.Count} entries; note: {vm.Grid.LastImportNote}");
                            }
                        }, System.TimeSpan.FromMilliseconds(2500));
                    }
                    if (subpage == "cspsettings") { // screenshots: the selected CSP mode’s settings
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(ShowCspSettings, System.TimeSpan.FromMilliseconds(2500));
                    }
                    if (subpage == "trackstate") { // screenshots: “Custom” track state with its values (saved: use a test data folder)
                        vm.SelectedTrackState = vm.TrackStates[vm.TrackStates.Count - 1];
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => {
                            vm.CustomGripStart = 97.5;
                            TrackStateButton.Flyout?.ShowAt(TrackStateButton);
                        }, System.TimeSpan.FromMilliseconds(1500));
                    }
                }
            };
        }

        private void OnAssistsPresetClick(object sender, RoutedEventArgs e) {
            if (sender is Button { DataContext: QuickDriveAssists.Preset preset }) {
                (DataContext as QuickDriveViewModel)?.Assists.ApplyPreset(preset);
            }
        }

        private void OnEditGridClick(object sender, RoutedEventArgs e) => ShowGridEditor();

        private void OnEditCandidatesClick(object sender, RoutedEventArgs e) => ShowCandidatesEditor();

        private Controls.CandidatesEditor ShowCandidatesEditor() {
            if (!(DataContext is QuickDriveViewModel vm)) return null;
            var editor = new Controls.CandidatesEditor(vm, () => MainWindow.Instance?.ShowEditor(null));
            MainWindow.Instance?.ShowEditor(editor);
            return editor;
        }

        private Controls.RaceGridEditor ShowGridEditor() {
            if (!(DataContext is QuickDriveViewModel vm)) return null;
            var editor = new Controls.RaceGridEditor(vm, () => MainWindow.Instance?.ShowEditor(null));
            MainWindow.Instance?.ShowEditor(editor);
            return editor;
        }

        /// <summary>A CSP mode’s own settings (its settings.ini), in the editor overlay.</summary>
        private void OnCspSettingsClick(object sender, RoutedEventArgs e) => ShowCspSettings();

        private void ShowCspSettings() {
            var mode = (DataContext as QuickDriveViewModel)?.SelectedCspMode;
            var config = mode?.Config;
            if (config == null) return;
            var close = new Button { Content = "Close", HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right };
            close.Click += (s, a) => MainWindow.Instance?.ShowEditor(null);
            var panel = new DockPanel();
            DockPanel.SetDock(close, Dock.Bottom);
            panel.Children.Add(close);
            var note = new TextBlock {
                Text = "Saved for this mode and written to its settings file when the race starts, as Content Manager does.",
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, FontSize = 12, Margin = new global::Avalonia.Thickness(0, 0, 0, 8)
            };
            note.Classes.Add("dim");
            DockPanel.SetDock(note, Dock.Bottom);
            panel.Children.Add(note);
            panel.Children.Add(new ScrollViewer { Content = CspSettingsPage.ConfigView(config, mode.DisplayName + " settings", mode.Description) });
            MainWindow.Instance?.ShowEditor(panel);
        }
    }
}
