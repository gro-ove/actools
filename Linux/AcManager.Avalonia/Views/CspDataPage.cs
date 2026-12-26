using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AcManager.Tools.Data;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using FirstFloor.ModernUI.Windows.Converters;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CM’s CSP data lists (Custom Shaders Patch → Data: AcManager/Pages/ShadersPatch/ShadersData*.xaml): cars’ configs,
    /// textures and VAO patches, tracks’ configs and VAO patches, backgrounds, from CM’s server through CM’s own updaters
    /// (PatchBaseDataUpdater and the rest, compiled as they are). Each list shows the entries for installed content, with
    /// version, size, author and notes; entries install or reinstall one by one, or all at once.
    /// </summary>
    public static class CspDataPage {
        private static IReadOnlyList<PatchBaseDataUpdater> Updaters => new PatchBaseDataUpdater[] {
            PatchCarsDataUpdater.Instance, PatchCarsTexturesDataUpdater.Instance, PatchCarsVaoDataUpdater.Instance,
            PatchTracksDataUpdater.Instance, PatchTracksVaoDataUpdater.Instance, PatchBackgroundDataUpdater.Instance
        };

        internal static string[] Names => new[] { "Cars configs", "Cars textures", "Cars VAO", "Tracks configs", "Tracks VAO", "Backgrounds" };

        public static Control Create(int initial = 0) {
            var root = new DockPanel();
            var picker = new ListBox { Width = 180, Margin = new Thickness(0, 0, 16, 0) };
            var names = Names;
            picker.ItemsSource = names.Select(x => new ListBoxItem { Content = x }).ToList();
            DockPanel.SetDock(picker, Dock.Left);
            root.Children.Add(picker);
            var host = new ContentControl();
            root.Children.Add(host);
            var built = new Control[names.Length];
            picker.SelectionChanged += (s, e) => {
                var index = picker.SelectedIndex;
                if (index < 0) return;
                host.Content = built[index] ?? (built[index] = new UpdaterView(Updaters[index]));
            };
            picker.SelectedIndex = Math.Max(0, Math.Min(initial, names.Length - 1));
            return root;
        }

        internal sealed class UpdaterView : DockPanel {
            private readonly PatchBaseDataUpdater _updater;
            private readonly StackPanel _rows = new StackPanel { Spacing = 2 };
            private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
            private readonly Button _fetchAll = new Button(), _unavailable = new Button();
            private readonly CheckBox _automatically = new CheckBox { Content = "Fetch automatically (recommended)" };
            private readonly TextBox _filter = new TextBox { Watermark = "Filter", Width = 220 };
            private bool _refreshQueued;

            internal int Shown { get; private set; }

            public UpdaterView(PatchBaseDataUpdater updater) {
                _updater = updater;

                var top = new StackPanel { Spacing = 6 };
                top.Children.Add(new TextBlock { Text = updater.Title, FontSize = 18, FontWeight = FontWeight.SemiBold });
                top.Children.Add(new TextBlock { Text = BbCodeText.Strip(updater.Description ?? ""), TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12 });

                _automatically.IsChecked = updater.InstallAutomatically.Value;
                _automatically.IsEnabled = PatchUpdater.Instance?.DownloadMissingData.Value != false;
                ToolTip.SetTip(_automatically, "Before a race, fetch what’s missing for the car and track (needs “Download missing data before a race”)");
                _automatically.IsCheckedChanged += (s, e) => updater.InstallAutomatically.Value = _automatically.IsChecked == true;
                _fetchAll.Click += (s, e) => updater.InstallEverythingCommand.ExecuteAsync().Ignore();
                _unavailable.Click += (s, e) => updater.ShowUnavailableEntriesCommand.Execute();
                var folder = new Button { Content = "Open folder" };
                folder.Click += (s, e) => updater.ViewInExplorerCommand.Execute();
                _filter.TextChanged += (s, e) => QueueRefresh();

                var tools = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
                foreach (var c in new Control[] { _filter, _fetchAll, _unavailable, folder, _automatically }) {
                    c.Margin = new Thickness(0, 0, 8, 4);
                    c.VerticalAlignment = VerticalAlignment.Center;
                    tools.Children.Add(c);
                }
                top.Children.Add(tools);
                top.Children.Add(_status);
                SetDock(top, Dock.Top);
                Children.Add(top);
                Children.Add(new ScrollViewer { Content = _rows, Margin = new Thickness(0, 8, 0, 0) });

                updater.PropertyChanged += OnUpdaterChanged;
                DetachedFromVisualTree += (s, e) => updater.PropertyChanged -= OnUpdaterChanged;
                AttachedToVisualTree += (s, e) => {
                    updater.PropertyChanged -= OnUpdaterChanged;
                    updater.PropertyChanged += OnUpdaterChanged;
                    EnsureLoaded();
                };
                Refresh();
            }

            private void OnUpdaterChanged(object sender, PropertyChangedEventArgs e) => QueueRefresh();

            // PatchBaseDataUpdater<T>.EnsureLoadedAsync (the base class doesn’t have it).
            internal Task EnsureLoaded() {
                var method = _updater.GetType().GetMethod("EnsureLoadedAsync", BindingFlags.Public | BindingFlags.Instance);
                var task = method?.Invoke(_updater, null) as Task ?? Task.CompletedTask;
                task.ContinueWith(t => QueueRefresh(), TaskScheduler.Default);
                return task;
            }

            private void QueueRefresh() {
                if (_refreshQueued) return;
                _refreshQueued = true;
                Dispatcher.UIThread.Post(() => {
                    _refreshQueued = false;
                    Refresh();
                }, DispatcherPriority.Background);
            }

            private IEnumerable<PatchDataEntry> Entries() {
                return _updater.View.SourceCollection.OfType<PatchDataEntry>();
            }

            private void Refresh() {
                _fetchAll.Content = PluralizingConverter.PluralizeExt(_updater.AvailableToInstall, "Fetch {0} {entry}");
                _fetchAll.IsVisible = _updater.AvailableToInstall > 0;
                _unavailable.Content = PluralizingConverter.PluralizeExt(_updater.UnavailableCount, "{0} {entry} for missing content");
                _unavailable.IsVisible = _updater.UnavailableCount > 0;

                if (_updater.IsLoading) {
                    _status.Text = "Loading the list from CM’s server…";
                } else if (_updater.ErrorMessage != null) {
                    _status.Text = "Can’t load the list: " + _updater.ErrorMessage;
                } else {
                    _status.Text = null;
                }

                var filter = _filter.Text?.Trim();
                var entries = Entries().Where(x => x.IsAvailable)
                        .Where(x => string.IsNullOrEmpty(filter) || x.DisplayName?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                                || x.Id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                        .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                Shown = entries.Count;
                if (!_updater.IsLoading && _updater.ErrorMessage == null && _updater.IsLoaded) {
                    _status.Text = entries.Count == 0 ? "Nothing for the installed content." : PluralizingConverter.PluralizeExt(entries.Count, "{0} {entry}");
                }

                _rows.Children.Clear();
                foreach (var entry in entries) {
                    _rows.Children.Add(Row(entry));
                }
            }

            private Control Row(PatchDataEntry entry) {
                var state = new TextBlock { Width = 150, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
                var install = new Button { Width = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
                var progress = new ProgressBar { Width = 90, Minimum = 0, Maximum = 1, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };

                void Update() {
                    state.Text = entry.IsNewestInstalled ? $"v{entry.InstalledVersion}, newest"
                            : entry.IsInstalled ? $"v{entry.InstalledVersion} (v{entry.LatestVersion} out)" : $"v{entry.LatestVersion}, not installed";
                    state.Opacity = entry.IsNewestInstalled ? 0.6 : 1d;
                    if (entry.IsInstalled && !entry.IsNewestInstalled) state.Foreground = Brushes.Orange;
                    else state.ClearValue(TextBlock.ForegroundProperty);
                    install.Content = entry.IsInstalled ? (entry.IsNewestInstalled ? "Reinstall" : "Update") : "Install";
                }

                Update();
                entry.PropertyChanged += (s, e) => Dispatcher.UIThread.Post(Update);
                install.Click += async (s, e) => {
                    install.IsVisible = false;
                    progress.IsVisible = true;
                    progress.IsIndeterminate = true;
                    try {
                        await entry.InstallAsync(entry.IsNewestInstalled, new Progress<AsyncProgressEntry>(p => {
                            progress.IsIndeterminate = p.IsIndeterminate;
                            progress.Value = p.Progress ?? 0d;
                        }));
                    } finally {
                        progress.IsVisible = false;
                        install.IsVisible = true;
                    }
                };

                var details = new List<string>();
                if (entry.Author != null) details.Add("by " + entry.Author);
                details.Add(entry.DisplaySize);
                if (entry.DateRelease != null) details.Add(entry.DateRelease);
                if (entry is PatchCarDataEntry car && car.Features?.Length > 0) details.Add(car.DisplayFeatures);
                if (entry is PatchTrackDataEntry track && !string.IsNullOrWhiteSpace(track.LightsCount)) details.Add($"{track.LightsCount} lights");

                var text = new StackPanel {
                    Children = {
                        new TextBlock { Text = entry.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = string.Join(" · ", details), FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                };
                if (!string.IsNullOrWhiteSpace(entry.Notes)) {
                    text.Children.Add(new TextBlock { Text = "Notes: " + BbCodeText.Strip(entry.Notes), FontSize = 11, Opacity = 0.65, TextWrapping = TextWrapping.Wrap });
                }
                ToolTip.SetTip(text, entry.Id);

                var row = new DockPanel { Margin = new Thickness(0, 2) };
                var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { state, install, progress } };
                SetDock(right, Dock.Right);
                row.Children.Add(right);
                row.Children.Add(text);
                return new Border {
                    Child = row, Padding = new Thickness(4, 4), BorderThickness = new Thickness(0, 0, 0, 1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x25, 0x80, 0x80, 0x80))
                };
            }
        }
    }
}
