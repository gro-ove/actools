using System.Linq;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Helpers;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AcManager.Avalonia.Views {
    public partial class TracksLibraryPage : UserControl {
        public TracksLibraryPage() {
            InitializeComponent();
            // CM’s batch actions for several selected items (Ctrl/Shift-click).
            DataContextChanged += (s, e) => {
                if (DataContext is ViewModels.TracksLibraryViewModel vm) {
                    // CM’s selection lists: brands, categories, countries, DLCs, ratings, tags.
                    var filterBy = new Controls.FilterByButton(false, x => vm.Filter = x);
                    DockPanel.SetDock(filterBy, Dock.Right);
                    FilterRow.Children.Insert(0, filterBy);
                    var testFilter = System.Environment.GetEnvironmentVariable("ACTOOLS_FILTER"); // screenshots (filters aren’t saved)
                    if (!string.IsNullOrEmpty(testFilter)) vm.Filter = testFilter;
                    var openTab = System.Environment.GetEnvironmentVariable("ACTOOLS_FILTERBY"); // screenshots
                    if (!string.IsNullOrEmpty(openTab)) {
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => filterBy.Open(openTab), System.TimeSpan.FromMilliseconds(1500));
                    }
                    var editTest = System.Environment.GetEnvironmentVariable("ACTOOLS_TRACKEDIT_TEST"); // sandbox only: “<track id>”
                    if (!string.IsNullOrEmpty(editTest) && !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(async () => {
                            var track = AcManager.Tools.Managers.TracksManager.Instance.GetById(editTest);
                            if (track == null) return;
                            track.City = "Linuxville";
                            track.GeoTags = new AcTools.Utils.Helpers.GeoTagsEntry("43.1", "12.2");
                            track.Tags = new AcManager.Tools.Data.TagsCollection(track.Tags.Concat(new[] { "edited on linux" }));
                            await track.SaveAsync();
                            System.Console.WriteLine($"Track edit test: saved {track.Id}");
                        }, System.TimeSpan.FromMilliseconds(1500));
                    }
                    if (System.Environment.GetEnvironmentVariable("ACTOOLS_EDIT") == "1") { // screenshots
                        global::Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (vm.Selected != null) TrackEditor.Show(vm.Selected, vm.SelectedLayout); },
                                System.TimeSpan.FromMilliseconds(1500));
                    }
                    BatchHost.Content = new Controls.BatchBar(List, vm.BatchActions, vm.Wrap);
                    Controls.BatchBar.ScrollSelectionIntoView(List);
                    Controls.BatchBar.AddItemMenu(List);
                }
            };
        }

        private void OnMapClick(object sender, RoutedEventArgs e) => ShowMapEditor();

        internal Controls.TrackMapEditor ShowMapEditor() {
            if (!(DataContext is TracksLibraryViewModel vm) || vm.SelectedLayout == null) return null;
            var layout = vm.SelectedLayout;
            var editor = new Controls.TrackMapEditor(layout, () => MainWindow.Instance?.ShowEditor(null), () => {
                // New map or outline: pictures from this track reload wherever they’re shown.
                Controls.CachedImage.Forget(layout.MainTrackObject.Location);
            });
            MainWindow.Instance?.ShowEditor(editor);
            return editor;
        }

        private void OnEditClick(object sender, RoutedEventArgs e) {
            if (DataContext is TracksLibraryViewModel vm && vm.Selected != null) TrackEditor.Show(vm.Selected, vm.SelectedLayout);
        }

        private void OnUrlClick(object sender, RoutedEventArgs e) {
            WindowsHelper.ViewInBrowser((DataContext as TracksLibraryViewModel)?.SelectedLayout?.Url);
        }
    }
}
