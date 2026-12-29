using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AcManager.Tools.ContentInstallation;
using AcManager.Tools.Managers.Plugins;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Windows;
using FirstFloor.ModernUI.Windows.Media;
using JetBrains.Annotations;

namespace AcManager.UserControls {
    public partial class InstallAdditionalContentList {
        public ListCollectionView DownloadListView { get; }

        public InstallAdditionalContentList() {
            DownloadListView = new BetterListCollectionView(ContentInstallationManager.Instance.DownloadList);
            DownloadListView.SortDescriptions.Add(new SortDescription(nameof(ContentInstallationEntry.AddedDateTime), ListSortDirection.Descending));

            DataContext = this;
            InitializeComponent();

            this.AddWidthCondition(x => (x - 104).Clamp(120, 240)).Add(x => Resources[@"ButtonsRowWidth"] = x);
        }

        /// <summary>
        /// Show only active or failed installations fitting the filter. Successfully finished ones are getting hidden.
        /// </summary>
        public void SetActiveFilter([NotNull] Func<ContentInstallationEntry, bool> filter) {
            if (DownloadListView.IsLiveFiltering != true) {
                DownloadListView.LiveFilteringProperties.Add(nameof(ContentInstallationEntry.State));
                DownloadListView.LiveFilteringProperties.Add(nameof(ContentInstallationEntry.IsFailed));
                DownloadListView.LiveFilteringProperties.Add(nameof(ContentInstallationEntry.IsEmpty));
                DownloadListView.IsLiveFiltering = true;
            }

            DownloadListView.Filter = o => o is ContentInstallationEntry entry
                    && (entry.State != ContentInstallationEntryState.Finished || entry.IsFailed || entry.IsEmpty)
                    && filter(entry);
        }

        // Static, because the requirement is shared between lists and shouldn’t keep them alive
        private static async void OnPluginsReady(object sender, EventArgs e) {
            var list = ContentInstallationManager.Instance.DownloadList.Where(
                    x => x.RetryCommand.IsAbleToExecute && (x.State == ContentInstallationEntryState.WaitingForConfirmation || x.IsFailed)).ToList();
            Logging.Debug(list.Count);

            await Task.Yield();
            foreach (var entry in list) {
                Logging.Debug(entry.DisplayName);
                entry.RetryCommand.ExecuteAsync().Ignore();
            }
        }

        private static PluginsRequirement _requirement;
        public PluginsRequirement Plugins => _requirement ?? (_requirement = CreateRequirement());

        private static PluginsRequirement CreateRequirement() {
            var requirement = new PluginsRequirement(KnownPlugins.SevenZip);
            requirement.Ready += OnPluginsReady;
            return requirement;
        }

        private void OnPasswordBoxKeyDown(object sender, KeyEventArgs e) {
            if (e.Key == Key.Enter) {
                e.Handled = true;
                (((FrameworkElement)sender).DataContext as ContentInstallationEntry)?.ApplyPasswordCommand.Execute();
            }
        }

        private void OnItemMouseUp(object sender, MouseButtonEventArgs e) {
            if (((FrameworkElement)sender).DataContext is ContentInstallationEntry item && !ReferenceEquals(ItemsListBox.SelectedItem, item)) {
                var control = ItemsListBox.GetItemVisual(item);
                if (control != null) {
                    var button = control.FindVisualChildren<Button>().FirstOrDefault(x => x.IsMouseOverElement());
                    button?.Command?.Execute(button.CommandParameter);
                }

                ItemsListBox.SelectedItem = item;
            }
        }

        private void OnItemMouseDown(object sender, MouseButtonEventArgs e) { }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e) {
            var scrollViewer = ((FrameworkElement)sender).FindVisualChild<ScrollViewer>();
            if (scrollViewer == null) return;
            e.Handled = true;

            if (scrollViewer.ScrollableHeight > 0d) {
                scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta);
            } else {
                // Nothing to scroll here, but the list might be a part of a scrollable page
                (Parent as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) {
                    RoutedEvent = MouseWheelEvent,
                    Source = sender
                });
            }
        }
    }
}