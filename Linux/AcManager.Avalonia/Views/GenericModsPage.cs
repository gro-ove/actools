using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcTools.GenericMods;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CM’s generic mods (JSGME-style): folders in “AC/mods” (or the folder set in CM’s settings) whose files are copied
    /// or hard-linked into the AC folder on enabling, with backups of replaced files restored on disabling. Same shared
    /// GenericModsEnabler and JSGME.ini as on Windows.
    /// </summary>
    public static class GenericModsPage {
        public static Control Create() {
            var host = new ContentControl();
            Dispatcher.UIThread.Post(async () => host.Content = await BuildAsync(host));
            return host;
        }

        private static async Task<Control> BuildAsync(ContentControl host) {
            string modsDirectory;
            try {
                modsDirectory = SettingsHolder.GenericMods.GetModsDirectory();
            } catch (Exception e) {
                return new TextBlock { Text = "AC folder isn’t set: " + e.Message, Classes = { "dim" } };
            }

            if (!Directory.Exists(modsDirectory)) {
                // CM doesn’t create the folder on its own either: only when asked.
                var panel = new StackPanel { Spacing = 10, MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left };
                panel.Children.Add(new TextBlock {
                    Text = $"Generic mods are folders in “{modsDirectory}”. Each one mirrors the AC folder: on enabling, its files are copied "
                            + "(or hard-linked) into AC, and the files they replace are backed up and restored on disabling.",
                    TextWrapping = TextWrapping.Wrap
                });
                var create = new Button { Content = "Create mods folder" };
                create.Click += async (s, e) => {
                    try {
                        Directory.CreateDirectory(modsDirectory);
                        host.Content = await BuildAsync(host);
                    } catch (Exception ex) {
                        NonfatalError.Notify("Can’t create mods folder", ex);
                    }
                };
                panel.Children.Add(create);
                return panel;
            }

            GenericModsEnabler enabler;
            try {
                enabler = await GenericModsEnabler.GetInstanceAsync(AcRootDirectory.Instance.RequireValue, modsDirectory,
                        SettingsHolder.GenericMods.UseHardLinks);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t load generic mods", e);
                return new TextBlock { Text = "Can’t load generic mods: " + e.Message, Classes = { "dim" } };
            }

            var disabled = new ListBox { Classes = { "compact" } };
            var enabled = new ListBox { Classes = { "compact" } };
            var filter = new TextBox { PlaceholderText = "Filter: mod name", Margin = new Thickness(0, 0, 0, 8) };
            var status = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" }, TextWrapping = TextWrapping.Wrap };
            var details = new ContentControl();
            var busy = false;

            void Fill() {
                var text = filter.Text?.Trim() ?? "";
                bool Matches(GenericMod x) => text.Length == 0 || x.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
                var selectedD = (disabled.SelectedItem as GenericMod)?.DisplayName;
                var selectedE = (enabled.SelectedItem as GenericMod)?.DisplayName;
                var d = enabler.Mods.Where(x => !x.IsEnabled && Matches(x)).OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                var en = enabler.Mods.Where(x => x.IsEnabled && Matches(x)).OrderBy(x => x.AppliedOrder).ToList();
                disabled.ItemsSource = d;
                enabled.ItemsSource = en;
                disabled.SelectedItem = d.FirstOrDefault(x => x.DisplayName == selectedD);
                enabled.SelectedItem = en.FirstOrDefault(x => x.DisplayName == selectedE);
                if (!busy) {
                    status.Text = $"{enabler.Mods.Count} mods, {enabler.Mods.Count(x => x.IsEnabled)} enabled · {modsDirectory}"
                            + (SettingsHolder.GenericMods.UseHardLinks ? " · hard links" : " · copies");
                }
            }

            async Task Run(GenericMod mod, bool enable) {
                if (busy || mod == null || mod.IsEnabled == enable) return;
                if (enable) {
                    var conflicts = await enabler.CheckConflictsAsync(mod);
                    if (conflicts.Length > 0 && FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                            conflicts.Select(x => $"• “{Path.GetFileName(x.RelativeName)}” has already been altered by the “{x.ModName}” mod;")
                                    .JoinToString("\n").ToSentence()
                                    + $"\n\nEnabling {mod.DisplayName} may have adverse effects. Are you sure you want to enable this mod?",
                            "Conflict", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) {
                        return;
                    }
                }

                busy = true;
                var progress = new Progress<Tuple<string, double?>>(p => status.Text = (enable ? "Enabling: " : "Disabling: ") + p?.Item1);
                try {
                    if (enable) {
                        await enabler.EnableAsync(mod, progress);
                    } else {
                        await enabler.DisableAsync(mod, progress);
                    }
                } catch (Exception e) {
                    NonfatalError.Notify(enable ? "Can’t enable mod" : "Can’t disable mod", e);
                } finally {
                    busy = false;
                    Fill();
                }
            }

            Control Template(GenericMod mod) {
                var text = new TextBlock { Text = mod?.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis };
                if (mod?.DependsOn?.Length > 0) ToolTip.SetTip(text, "Depends on: " + mod.DisplayDependsOn);
                return text;
            }

            disabled.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<GenericMod>((m, _) => Template(m));
            enabled.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<GenericMod>((m, _) => Template(m));
            disabled.SelectionChanged += (s, e) => {
                if (disabled.SelectedItem is GenericMod m) {
                    enabled.SelectedItem = null;
                    details.Content = Details(m, enabler);
                }
            };
            enabled.SelectionChanged += (s, e) => {
                if (enabled.SelectedItem is GenericMod m) {
                    disabled.SelectedItem = null;
                    details.Content = Details(m, enabler);
                }
            };
            disabled.DoubleTapped += async (s, e) => await Run(disabled.SelectedItem as GenericMod, true);
            enabled.DoubleTapped += async (s, e) => await Run(enabled.SelectedItem as GenericMod, false);
            filter.TextChanged += (s, e) => Fill();
            enabler.Mods.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            enabler.Mods.ItemPropertyChanged += (s, e) => Dispatcher.UIThread.Post(Fill);

            var enableButton = new Button { Content = "Enable →", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            enableButton.Click += async (s, e) => await Run(disabled.SelectedItem as GenericMod, true);
            var disableButton = new Button { Content = "← Disable", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            disableButton.Click += async (s, e) => await Run(enabled.SelectedItem as GenericMod, false);
            var openFolder = new Button { Content = "Open mods folder", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            openFolder.Click += (s, e) => WindowsHelper.ViewDirectory(modsDirectory);
            var reload = new Button { Content = "Reload", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            reload.Click += (s, e) => { enabler.ReloadList(); Fill(); };

            Control Column(string header, ListBox list) {
                var dock = new DockPanel();
                var h = new TextBlock { Text = header, FontSize = 16, Margin = new Thickness(0, 0, 0, 6) };
                DockPanel.SetDock(h, Dock.Top);
                dock.Children.Add(h);
                dock.Children.Add(list);
                return dock;
            }

            var middle = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Width = 150 };
            middle.Children.Add(enableButton);
            middle.Children.Add(disableButton);
            middle.Children.Add(new Border { Height = 12 });
            middle.Children.Add(openFolder);
            middle.Children.Add(reload);

            var lists = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,Auto,12,*") };
            lists.Children.Add(Column("available", disabled));
            Grid.SetColumn(middle, 2);
            lists.Children.Add(middle);
            var right = Column("enabled (in order)", enabled);
            Grid.SetColumn(right, 4);
            lists.Children.Add(right);

            var left = new DockPanel();
            DockPanel.SetDock(filter, Dock.Top);
            DockPanel.SetDock(status, Dock.Bottom);
            left.Children.Add(filter);
            left.Children.Add(status);
            left.Children.Add(lists);

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,16,*") };
            grid.Children.Add(left);
            var scroll = new ScrollViewer { Content = details };
            Grid.SetColumn(scroll, 2);
            grid.Children.Add(scroll);

            Fill();
            var first = (disabled.ItemsSource as System.Collections.Generic.List<GenericMod>)?.FirstOrDefault()
                    ?? (enabled.ItemsSource as System.Collections.Generic.List<GenericMod>)?.FirstOrDefault();
            if (first != null) {
                if (first.IsEnabled) enabled.SelectedItem = first;
                else disabled.SelectedItem = first;
            }

            // Debug switch for checks without clicking: enable (or disable) a mod by name, only in a test AC folder.
            var test = Environment.GetEnvironmentVariable("ACTOOLS_GENERICMOD_TEST");
            if (!string.IsNullOrEmpty(test) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                var mod = enabler.GetByName(test);
                if (mod != null) await Run(mod, !mod.IsEnabled);
            }
            return grid;
        }

        private static Control Details(GenericMod mod, GenericModsEnabler enabler) {
            var panel = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 16, 16) };
            panel.Children.Add(new TextBlock { Text = mod.DisplayName, FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock {
                Text = mod.IsEnabled ? $"Enabled (order {mod.AppliedOrder + 1})" + (mod.DependsOn?.Length > 0 ? " · depends on " + mod.DisplayDependsOn : "") : "Not enabled",
                Classes = { "dim" }, TextWrapping = TextWrapping.Wrap
            });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(new Button { Content = "Open folder", Command = mod.ExploreCommand });
            panel.Children.Add(buttons);

            var description = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left };
            panel.Children.Add(description);
            var files = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Classes = { "dim" } };
            panel.Children.Add(new TextBlock { Text = "Files", FontSize = 16, Margin = new Thickness(0, 6, 0, 0) });
            panel.Children.Add(files);

            Dispatcher.UIThread.Post(async () => {
                try {
                    description.Text = await mod.Description.GetValueAsync();
                    var list = await mod.GetFilesAsync();
                    files.Text = list.Length == 0 ? "No files" : list.Take(200).Select(x => x.RelativeName).JoinToString("\n")
                            + (list.Length > 200 ? $"\n…and {list.Length - 200} more" : "");
                } catch (Exception e) {
                    files.Text = "Can’t read files: " + e.Message;
                }
            });
            return panel;
        }
    }
}
