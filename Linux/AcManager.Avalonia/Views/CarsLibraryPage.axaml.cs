using System;
using System.Linq;
using AcTools.Utils.Helpers;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Helpers;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AcManager.Avalonia.Views {
    public partial class CarsLibraryPage : UserControl {
        public CarsLibraryPage() {
            InitializeComponent();
            // The skins strip is inside the details’ scroll area: picking a skin (or a car’s skins loading) shouldn’t
            // scroll the details down to it.
            SkinsStrip.AddHandler(RequestBringIntoViewEvent, (s, e) => e.Handled = true);
            // CM’s batch actions for several selected items (Ctrl/Shift-click).
            DataContextChanged += (s, e) => {
                if (DataContext is ViewModels.CarsLibraryViewModel vm) {
                    // CM’s selection lists: brands, categories, countries, DLCs, ratings, tags.
                    var filterBy = new Controls.FilterByButton(true, x => vm.Filter = x);
                    DockPanel.SetDock(filterBy, Dock.Right);
                    FilterRow.Children.Insert(0, filterBy);
                    var testFilter = System.Environment.GetEnvironmentVariable("ACTOOLS_FILTER"); // screenshots (filters aren’t saved)
                    if (!string.IsNullOrEmpty(testFilter)) vm.Filter = testFilter;
                    var openTab = System.Environment.GetEnvironmentVariable("ACTOOLS_FILTERBY"); // screenshots
                    if (!string.IsNullOrEmpty(openTab)) {
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => filterBy.Open(openTab), System.TimeSpan.FromMilliseconds(1500));
                    }
                    var editTest = System.Environment.GetEnvironmentVariable("ACTOOLS_CAREDIT_TEST"); // sandbox only: “<car id>”
                    if (!string.IsNullOrEmpty(editTest) && !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(async () => {
                            var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(editTest);
                            var parent = AcManager.Tools.Managers.CarsManager.Instance.Loaded.FirstOrDefault(x => x.Id != editTest && x.ParentId == null);
                            if (car == null || parent == null) return;
                            car.Year = 2004;
                            car.Tags = new AcManager.Tools.Data.TagsCollection(car.Tags.Concat(new[] { "edited on linux" }));
                            car.ParentId = parent.Id;
                            CarEditor.RenderUpgradeIcon("S1", car.UpgradeIcon);
                            await car.SaveAsync();
                            System.Console.WriteLine($"Car edit test: saved {car.Id}, parent {car.ParentId}, upgrade icon {System.IO.File.Exists(car.UpgradeIcon)}");
                        }, System.TimeSpan.FromMilliseconds(1500));
                    }
                    if (System.Environment.GetEnvironmentVariable("ACTOOLS_EDIT") == "1") { // screenshots
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (vm.Selected != null) CarEditor.Show(vm.Selected); }, System.TimeSpan.FromMilliseconds(1500));
                    }
                    BatchHost.Content = new Controls.BatchBar(List, vm.BatchActions, vm.Wrap);
                    Controls.BatchBar.ScrollSelectionIntoView(List);
                    Controls.BatchBar.AddItemMenu(List);
                }
            };
        }

        private void OnEditClick(object sender, RoutedEventArgs e) {
            if (DataContext is CarsLibraryViewModel vm && vm.Selected != null) CarEditor.Show(vm.Selected);
        }

        /// <summary>A menu of the enabled showrooms, the last used one first.</summary>
        private void OnShowroomClick(object sender, RoutedEventArgs e) {
            if (!(DataContext is CarsLibraryViewModel vm)) return;
            var last = FirstFloor.ModernUI.Helpers.ValuesStorage.Get<string>("Linux.Showroom.Last");
            var menu = new MenuFlyout();
            // CM’s own viewer first (the Windows build, through Proton), then AC’s showroom in each installed showroom.
            var why = Platform.CustomShowroom.WhyUnavailable();
            var custom = new MenuItem { Header = "Custom Showroom (CM’s viewer)" };
            if (why != null) ToolTip.SetTip(custom, why);
            custom.Click += (s, a) => {
                if (why != null) {
                    FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(why, "Custom Showroom", System.Windows.MessageBoxButton.OK);
                    return;
                }
                try {
                    Platform.CustomShowroom.Start(vm.Selected.Location);
                } catch (Exception ex) {
                    FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t open Custom Showroom", ex);
                }
            };
            menu.Items.Add(custom);
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = "In AC’s showroom:", IsEnabled = false });
            foreach (var showroom in vm.Showrooms.OrderBy(x => x.Id == last ? 0 : 1)) {
                var item = new MenuItem { Header = showroom.DisplayName };
                item.Click += (s, a) => vm.OpenInShowroomAsync(showroom).Ignore();
                menu.Items.Add(item);
            }
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No showrooms installed", IsEnabled = false });
            menu.ShowAt(ShowroomButton);
        }

        /// <summary>CM’s Custom Previews presets; picking one shoots new previews for every skin (after asking).</summary>
        private void OnPreviewsClick(object sender, RoutedEventArgs e) {
            if (!(DataContext is CarsLibraryViewModel vm) || vm.Selected == null) return;
            var menu = new MenuFlyout();
            var why = Platform.PreviewUpdater.WhyUnavailable();
            if (why != null) {
                menu.Items.Add(new MenuItem { Header = why, IsEnabled = false });
            } else {
                menu.Items.Add(new MenuItem { Header = "New previews for all skins, with:", IsEnabled = false });
                var last = FirstFloor.ModernUI.Helpers.ValuesStorage.Get<string>("Linux.Previews.Preset");
                foreach (var preset in Platform.PreviewUpdater.GetPresets().OrderBy(x => x.DisplayName == last ? 0 : 1)) {
                    var item = new MenuItem { Header = preset.DisplayName + (preset.IsBuiltIn ? "" : " (yours)") };
                    item.Click += (s, a) => UpdatePreviewsAsync(vm, preset).Ignore();
                    menu.Items.Add(item);
                }
                if (menu.Items.Count == 1) menu.Items.Add(new MenuItem { Header = "No presets (they come with CM’s data)", IsEnabled = false });
            }
            menu.ShowAt(PreviewsButton);
        }

        internal static async System.Threading.Tasks.Task UpdatePreviewsAsync(CarsLibraryViewModel vm, AcManager.Tools.Managers.Presets.ISavedPresetEntry preset,
                bool ask = true) {
            var car = vm.Selected;
            if (car == null) return;
            await car.SkinsManager.EnsureLoadedAsync();
            var count = car.SkinsManager.Loaded.Count();
            if (ask && FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                    $"Replace the previews of {count} skin{(count == 1 ? "" : "s")} of {car.DisplayName} with new ones shot with “{preset.DisplayName}”? "
                            + "The current preview.jpg files are overwritten.", "New previews", System.Windows.MessageBoxButton.YesNo)
                    != System.Windows.MessageBoxResult.Yes) return;
            FirstFloor.ModernUI.Helpers.ValuesStorage.Set("Linux.Previews.Preset", preset.DisplayName);
            using (var waiting = new FirstFloor.ModernUI.Dialogs.WaitingDialog("New previews")) {
                waiting.Report($"Shooting {count} skin{(count == 1 ? "" : "s")} of {car.DisplayName}…");
                try {
                    var output = await Platform.PreviewUpdater.UpdateAsync(car.Id, preset, waiting.CancellationToken);
                    System.Console.WriteLine("[previews] " + output.Trim().Replace("\n", " | "));
                } catch (System.OperationCanceledException) {
                } catch (Exception ex) {
                    FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t update previews", ex);
                }
            }
            await vm.RefreshSkinImagesAsync();
        }

        private void OnUrlClick(object sender, RoutedEventArgs e) {
            WindowsHelper.ViewInBrowser((DataContext as CarsLibraryViewModel)?.Selected?.Url);
        }
    }
}
