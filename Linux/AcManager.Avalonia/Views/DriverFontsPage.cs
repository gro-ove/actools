using System;
using System.Linq;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// AC’s driver models (content/driver/*.kn5) and digital instruments’ fonts (content/fonts/*.txt with a bitmap),
    /// CM’s DriverModelsManager and FontsManager: which cars use each one (CM’s “check usings” scan), enable/disable.
    /// </summary>
    public static class DriverFontsPage {
        public static Control Create() {
            var kind = new TabStrip {
                ItemsSource = new[] { "driver models", "fonts" }, Margin = new Thickness(0, 0, 0, 8),
                SelectedIndex = Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SUBPAGE") == "fonts" ? 1 : 0 // screenshots
            };
            var list = new ListBox { Classes = { "compact" } };
            var filter = new TextBox { PlaceholderText = "Filter: name", Margin = new Thickness(0, 0, 0, 8) };
            var summary = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" } };
            var scan = new Button { Content = "Find which cars use them", Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
            var details = new ContentControl();

            bool Fonts() => kind.SelectedIndex == 1;

            void Fill() {
                var text = filter.Text?.Trim() ?? "";
                var all = (Fonts() ? FontsManager.Instance.Loaded.Cast<AcCommonObject>() : DriverModelsManager.Instance.Loaded.Cast<AcCommonObject>()).ToList();
                var items = all.Where(x => text.Length == 0 || x.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                        .OrderBy(x => x.Enabled ? 0 : 1).ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                var selectedId = (list.SelectedItem as AcCommonObject)?.Id;
                list.ItemsSource = items;
                list.SelectedItem = items.FirstOrDefault(x => x.Id == selectedId) ?? items.FirstOrDefault();
                var used = all.Count(IsUsed);
                summary.Text = $"{all.Count} {(Fonts() ? "fonts" : "driver models")}, {all.Count(x => !x.Enabled)} disabled, {used} used by cars";
            }

            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<AcCommonObject>((obj, _) => {
                var name = new TextBlock { Text = obj?.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis };
                if (obj?.Enabled == false) name.Opacity = 0.45;
                return name;
            });
            list.SelectionChanged += (s, e) => details.Content = list.SelectedItem is AcCommonObject obj ? Details(obj) : null;
            kind.SelectionChanged += (s, e) => Dispatcher.UIThread.Post(async () => {
                if (Fonts()) await FontsManager.Instance.EnsureLoadedAsync();
                else await DriverModelsManager.Instance.EnsureLoadedAsync();
                Fill();
            });
            filter.TextChanged += (s, e) => Fill();
            scan.Click += async (s, e) => {
                scan.IsEnabled = false;
                var label = scan.Content;
                scan.Content = "Scanning cars…";
                try {
                    if (Fonts()) await FontsManager.Instance.UsingsRescan();
                    else await DriverModelsManager.Instance.UsingsRescan();
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t scan cars", ex);
                } finally {
                    scan.Content = label;
                    scan.IsEnabled = true;
                    Fill();
                    details.Content = list.SelectedItem is AcCommonObject obj ? Details(obj) : null;
                }
            };
            DriverModelsManager.Instance.WrappersList.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            DriverModelsManager.Instance.WrappersList.WrappedValueChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            FontsManager.Instance.WrappersList.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            FontsManager.Instance.WrappersList.WrappedValueChanged += (s, e) => Dispatcher.UIThread.Post(Fill);

            Dispatcher.UIThread.Post(async () => {
                await DriverModelsManager.Instance.EnsureLoadedAsync();
                await FontsManager.Instance.EnsureLoadedAsync();
                Fill();
            });
            if (Environment.GetEnvironmentVariable("ACTOOLS_USINGS_SCAN") == "1") {
                // Screenshot checks: run the scan once the lists are loaded.
                Dispatcher.UIThread.Post(async () => {
                    await System.Threading.Tasks.Task.Delay(500);
                    scan.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                }, DispatcherPriority.Background);
            }

            var left = new DockPanel();
            DockPanel.SetDock(kind, Dock.Top);
            DockPanel.SetDock(filter, Dock.Top);
            DockPanel.SetDock(scan, Dock.Bottom);
            DockPanel.SetDock(summary, Dock.Bottom);
            left.Children.Add(kind);
            left.Children.Add(filter);
            left.Children.Add(scan);
            left.Children.Add(summary);
            left.Children.Add(list);

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,16,*") };
            grid.Children.Add(left);
            var scroll = new ScrollViewer { Content = details };
            Grid.SetColumn(scroll, 2);
            grid.Children.Add(scroll);
            return grid;
        }

        private static bool IsUsed(AcCommonObject obj) {
            return obj is DriverModelObject d ? d.IsUsed : obj is FontObject f && f.IsUsed;
        }

        private static Control Details(AcCommonObject obj) {
            var panel = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 16, 16) };
            panel.Children.Add(new TextBlock { Text = obj.DisplayName, FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });

            string author = null;
            string[] usings = null;
            if (obj is DriverModelObject driver) {
                author = driver.Author;
                usings = driver.UsingsCarsIds;
            } else if (obj is FontObject font) {
                author = font.Author;
                usings = font.UsingsCarsIds;
            }
            panel.Children.Add(new TextBlock {
                Text = string.Join(" · ", new[] { obj is FontObject ? "Font" : "Driver model", author, obj.Id, obj.Enabled ? null : "disabled" }
                        .Where(x => !string.IsNullOrWhiteSpace(x))),
                Classes = { "dim" }, TextWrapping = TextWrapping.Wrap
            });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var toggle = new Button { Content = obj.Enabled ? "Disable" : "Enable", Command = obj.ToggleCommand };
            ToolTip.SetTip(toggle, "Moves the file to CM’s disabled folder (or back), as CM does on Windows");
            buttons.Children.Add(toggle);
            buttons.Children.Add(new Button { Content = "Open folder", Command = obj.ViewInExplorerCommand });
            panel.Children.Add(buttons);

            foreach (var error in obj.Errors) {
                panel.Children.Add(new TextBlock { Text = "⚠ " + error.Message, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap });
            }

            if (obj is FontObject withBitmap && withBitmap.FontBitmap != null) {
                try {
                    panel.Children.Add(new Border {
                        Background = new SolidColorBrush(Color.FromRgb(40, 40, 40)) /* font bitmaps are white */, Padding = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left,
                        Child = new Image { Source = new Bitmap(withBitmap.FontBitmap), MaxWidth = 900, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }
                    });
                } catch (Exception e) {
                    panel.Children.Add(new TextBlock { Text = "Can’t show the bitmap: " + e.Message, Classes = { "dim" } });
                }
            }

            panel.Children.Add(new TextBlock { Text = "Used by", FontSize = 16, Margin = new Thickness(0, 6, 0, 0) });
            if (usings == null || usings.Length == 0) {
                panel.Children.Add(new TextBlock { Text = "No cars found (run “Find which cars use them” to check)", Classes = { "dim" } });
            } else {
                panel.Children.Add(new TextBlock {
                    Text = usings.Select(x => CarsManager.Instance.GetWrapperById(x)?.Value.DisplayName ?? x).OrderBy(x => x).JoinToString("\n"),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            return panel;
        }
    }
}
