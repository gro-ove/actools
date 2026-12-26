using System;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Helpers;
using AcManager.Tools.Miscellaneous;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Content updates from CM’s CUP registries (CupClient): installed cars, tracks, showrooms, apps and filters that
    /// have a newer version. Updating goes through CM’s installer, which shows the update on the install page to confirm.
    /// </summary>
    public static class UpdatesPage {
        public static Control Create() {
            var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            summary.Classes.Add("dim");
            var check = new Button { Content = "Check for updates" };
            var rows = new StackPanel { Spacing = 10 };

            async Task LoadAsync(bool clearCache) {
                var client = CupClient.Instance;
                if (client == null) return;
                check.IsEnabled = false;
                summary.Text = "Checking registries…";
                try {
                    await client.LoadRegistries(clearCache);
                    // As CM’s “Content updates” tool: creating the managers here, so apps and showrooms are covered too.
                    var list = await Task.Run(() => client.List.Select(x => {
                        var manager = client.GetAssociatedManager(x.Key.Type, true);
                        return manager?.GetObjectById(x.Key.Id) as ICupSupportedObject;
                    }).Where(x => x?.IsCupUpdateAvailable == true).OrderBy(x => x.CupContentType).ThenBy(x => x.Id).ToList());
                    rows.Children.Clear();
                    foreach (var item in list) rows.Children.Add(Card(item, () => rows.Children.Remove(rows.Children.FirstOrDefault(c => c.Tag == item))));
                    summary.Text = list.Count == 0 ? "Everything is up to date." : list.Count == 1 ? "1 update" : $"{list.Count} updates";
                } catch (Exception e) when (!e.IsCancelled()) {
                    summary.Text = $"Can’t check for updates: {e.Message}";
                } finally {
                    check.IsEnabled = true;
                }
            }

            check.Click += (s, e) => LoadAsync(true).Ignore();
            Dispatcher.UIThread.Post(() => LoadAsync(false).Ignore());

            var note = new TextBlock {
                Text = "Updates come from the content registries CM checks (CUP). Update adds the new version to the install page, "
                        + "where you confirm it; “Skip this version” hides it until the next one.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 10), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left
            };
            note.Classes.Add("dim");
            var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 8), Children = { check, summary } };
            var head = new StackPanel { Children = { top, note } };
            var dock = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            dock.Children.Add(head);
            dock.Children.Add(new ScrollViewer { Content = rows });
            return dock;
        }

        private static Control Card(ICupSupportedObject item, Action remove) {
            var info = item.CupUpdateInformation;
            var name = (item as AcManager.Tools.AcObjectsNew.AcObjectNew)?.DisplayName ?? item.Id;
            var title = new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeight.SemiBold };
            var details = new TextBlock {
                Text = $"{TypeName(item.CupContentType)} · installed {item.Version ?? "?"} → {info?.Version}"
                        + (string.IsNullOrWhiteSpace(info?.Author) ? "" : $" · by {info.Author}"),
                TextWrapping = TextWrapping.Wrap
            };
            details.Classes.Add("dim");
            var text = new StackPanel { Spacing = 4, Children = { title, details } };
            if (!string.IsNullOrWhiteSpace(info?.Changelog)) {
                text.Children.Add(new TextBlock { Text = info.Changelog.Trim(), TextWrapping = TextWrapping.Wrap, MaxWidth = 900, FontSize = 13 });
            }
            if (info?.IsToUpdateManually == true) {
                var manual = new TextBlock { Text = "This one is updated by hand: Update opens its page.", FontSize = 12 };
                manual.Classes.Add("dim");
                text.Children.Add(manual);
            }

            var update = new Button { Content = "Update" };
            update.Classes.Add("accent");
            update.Click += async (s, e) => {
                update.IsEnabled = false;
                if (await CupClient.Instance.InstallUpdateAsync(item.CupContentType, item.Id)) MainWindow.Instance?.ShowInstall();
                update.IsEnabled = true;
            };
            var ignore = new Button { Content = "Skip this version" };
            ignore.Click += (s, e) => {
                CupClient.Instance.IgnoreUpdate(item.CupContentType, item.Id);
                remove();
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top, Children = { update, ignore } };
            if (!string.IsNullOrWhiteSpace(info?.InformationUrl)) {
                var page = new Button { Content = "Page" };
                page.Click += (s, e) => WindowsHelper.ViewInBrowser(info.InformationUrl);
                buttons.Children.Add(page);
            }

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(text);
            Grid.SetColumn(buttons, 1);
            grid.Children.Add(buttons);
            var border = new Border { Child = grid, Padding = new Thickness(14, 10), Tag = item };
            border.Classes.Add("panel");
            return border;
        }

        private static string TypeName(CupContentType type) {
            switch (type) {
                case CupContentType.Car: return "Car";
                case CupContentType.Track: return "Track";
                case CupContentType.Showroom: return "Showroom";
                case CupContentType.App: return "Python app";
                case CupContentType.LuaApp: return "Lua app";
                case CupContentType.Filter: return "PP filter";
                default: return type.ToString();
            }
        }
    }
}
