using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Helpers;
using AcManager.Tools.Helpers.AcSettings;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// AC’s post-processing filters (system/cfg/ppfilters, CM’s PpFiltersManager): list, the ini in a text editor
    /// (Save writes it), clone, enable/disable, delete to the bin, and “Use” to pick it in AC’s video settings.
    /// CM’s “Test” (starting AC with the filter) is left out.
    /// </summary>
    public static class PpFiltersPage {
        public static Control Create() {
            var host = new ContentControl();
            Dispatcher.UIThread.Post(async () => host.Content = await BuildAsync());
            return host;
        }

        private static async Task<Control> BuildAsync() {
            var manager = PpFiltersManager.Instance;
            try {
                await manager.EnsureLoadedAsync();
            } catch (Exception e) {
                return new TextBlock { Text = "Can’t load PP filters: " + e.Message, Classes = { "dim" } };
            }

            var list = new ListBox { Classes = { "compact" } };
            var filter = new TextBox { PlaceholderText = "Filter: name", Margin = new Thickness(0, 0, 0, 8) };
            var summary = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" } };
            var details = new ContentControl();
            var video = AcSettingsHolder.Video;

            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<PpFilterObject>((x, _) => {
                if (x == null) return new TextBlock();
                var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                panel.Children.Add(new TextBlock { Text = x.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis });
                if (string.Equals(x.AcId, video.PostProcessingFilter, StringComparison.OrdinalIgnoreCase)) {
                    var used = new TextBlock { Text = "in use", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
                    Platform.Appearance.Bind(used, TextBlock.ForegroundProperty, "SystemAccentColor");
                    panel.Children.Add(used);
                }
                if (!x.Enabled) panel.Classes.Add("disabled");
                return panel;
            }, true);

            void Fill(PpFilterObject select = null) {
                var text = filter.Text?.Trim() ?? "";
                var selectedId = select?.Id ?? (list.SelectedItem as PpFilterObject)?.Id;
                var all = manager.Loaded.ToList();
                var items = all.Where(x => text.Length == 0 || x.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                        .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                list.ItemsSource = items;
                list.SelectedItem = items.FirstOrDefault(x => x.Id == selectedId) ?? items.FirstOrDefault(x =>
                        string.Equals(x.AcId, video.PostProcessingFilter, StringComparison.OrdinalIgnoreCase)) ?? items.FirstOrDefault();
                summary.Text = items.Count == all.Count ? $"{all.Count} filters, {all.Count(x => !x.Enabled)} disabled" : $"{items.Count} of {all.Count} filters";
            }

            filter.TextChanged += (s, e) => Fill();
            list.SelectionChanged += (s, e) => details.Content = list.SelectedItem is PpFilterObject f ? Details(f, () => Fill()) : null;
            // Enabling or disabling replaces the object (a new one with the same ID), as for cars.
            manager.WrappersList.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(() => Fill());
            Fill();

            var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Width = 300, Margin = new Thickness(0, 0, 16, 0) };
            left.Children.Add(filter);
            Grid.SetRow(list, 1);
            left.Children.Add(list);
            Grid.SetRow(summary, 2);
            left.Children.Add(summary);

            var root = new DockPanel();
            DockPanel.SetDock(left, Dock.Left);
            root.Children.Add(left);
            root.Children.Add(details);

            var test = Environment.GetEnvironmentVariable("ACTOOLS_PPFILTER_TEST"); // saves the selected filter with a comment added (use a test AC folder)
            if (!string.IsNullOrEmpty(test)) {
                DispatcherTimer.RunOnce(async () => {
                    if (list.SelectedItem is PpFilterObject f) {
                        f.PrepareForEditing();
                        f.Content = "; " + test + Environment.NewLine + f.Content;
                        await f.SaveAsync();
                    }
                }, TimeSpan.FromSeconds(2));
            }
            return root;
        }

        private static Control Details(PpFilterObject f, Action refill) {
            f.PrepareForEditing();
            var video = AcSettingsHolder.Video;

            var title = new TextBlock { Text = f.DisplayName, FontSize = 22, FontWeight = FontWeight.Bold };
            var subtitle = new TextBlock { Classes = { "dim" }, Text = f.IsKunosName ? "Kunos filter · " + f.Id : f.Id };

            var save = new Button { Content = "Save", Classes = { "accent" }, Command = f.SaveCommand };
            var use = new Button { Content = "Use", IsEnabled = f.Enabled };
            ToolTip.SetTip(use, "Pick this filter in AC’s video settings");
            use.Click += (s, e) => {
                video.PostProcessingFilter = f.AcId;
                refill();
            };
            var clone = new Button { Content = "Clone" };
            clone.Click += async (s, e) => {
                var unique = FileUtils.EnsureUnique(f.Location);
                var defaultId = System.IO.Path.GetFileName(unique);
                var newId = await Prompt.ShowAsync("New file name:", "Clone PP filter", defaultId, "my_filter.ini");
                if (string.IsNullOrWhiteSpace(newId)) return;
                newId = newId.Trim();
                if (!newId.EndsWith(PpFilterObject.FileExtension, StringComparison.OrdinalIgnoreCase)) newId += PpFilterObject.FileExtension;
                try {
                    await f.CloneAsync(newId);
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t clone PP filter", ex);
                }
            };
            var folder = new Button { Content = "Open folder", Command = f.ViewInExplorerCommand };
            var share = new Button { Content = "Share" };
            ToolTip.SetTip(share, "Upload the filter to CM’s sharing service and get a link");
            share.Click += async (s, e) => {
                try {
                    await Platform.LinuxSharing.ShareAsync(AcManager.Tools.Miscellaneous.SharedEntryType.PpFilter, f.Name, null,
                            f.Content ?? FileUtils.ReadAllText(f.Location));
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t share PP filter", ex);
                }
            };
            var toggle = new Button { Content = f.Enabled ? "Disable" : "Enable", Command = f.ToggleCommand };
            var delete = new Button { Content = "Delete", Command = f.DeleteCommand };
            ToolTip.SetTip(delete, "Moves the file to the bin");

            var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { save, use, clone, share, folder, toggle, delete } };
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(new StackPanel { Children = { title, subtitle } });
            Grid.SetColumn(buttons, 1);
            header.Children.Add(buttons);

            var editor = new TextBox {
                AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap,
                FontFamily = new FontFamily("monospace"), FontSize = 13, DataContext = f
            };
            editor.Bind(TextBox.TextProperty, new Binding(nameof(PpFilterObject.Content)) { Mode = BindingMode.TwoWay });
            global::Avalonia.Automation.AutomationProperties.SetName(editor, "Filter file (ppfilter.ini)");
            editor.KeyDown += (s, e) => {
                if (e.Key == global::Avalonia.Input.Key.S && e.KeyModifiers == global::Avalonia.Input.KeyModifiers.Control && f.SaveCommand.CanExecute()) {
                    f.SaveCommand.Execute();
                    e.Handled = true;
                }
            };

            var note = new TextBlock {
                Text = "The filter’s ini, as AC reads it. Save (Ctrl+S) writes the file; CM’s PP filter documentation lists the keys.",
                Classes = { "dim" }, FontSize = 12, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap
            };

            var panel = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            DockPanel.SetDock(note, Dock.Top);
            panel.Children.Add(header);
            panel.Children.Add(note);
            panel.Children.Add(editor);
            return panel;
        }
    }
}
