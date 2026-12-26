using System;
using System.Linq;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// AC’s Python apps and CSP’s Lua apps (CM’s PythonAppsManager and LuaAppsManager): which are shown in the game,
    /// enabling and disabling them (CM moves the folder, as on Windows), and Python apps’ own settings files.
    /// </summary>
    public static class AppsPage {
        public static Control Create() {
            var kind = new TabStrip {
                ItemsSource = new[] { "python apps", "lua apps" }, Margin = new Thickness(0, 0, 0, 8),
                SelectedIndex = Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SUBPAGE") == "lua" ? 1 : 0 // screenshots
            };
            var list = new ListBox { Classes = { "compact" } };
            var filter = new TextBox { PlaceholderText = "Filter: app name", Margin = new Thickness(0, 0, 0, 8) };
            var summary = new TextBlock { FontSize = 12, Margin = new Thickness(2, 6, 0, 0), Classes = { "dim" } };
            var details = new ContentControl();

            void Fill() {
                var lua = kind.SelectedIndex == 1;
                var text = filter.Text?.Trim() ?? "";
                var all = (lua ? LuaAppsManager.Instance.Loaded.Cast<AcCommonObject>() : PythonAppsManager.Instance.Loaded.Cast<AcCommonObject>()).ToList();
                var items = all.Where(x => text.Length == 0 || x.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0)
                        .OrderBy(x => x.Enabled ? 0 : 1).ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                var selectedId = (list.SelectedItem as AcCommonObject)?.Id;
                list.ItemsSource = items;
                list.SelectedItem = items.FirstOrDefault(x => x.Id == selectedId) ?? items.FirstOrDefault();
                summary.Text = $"{all.Count} apps, {all.Count(x => !x.Enabled)} disabled";
            }

            list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<AcCommonObject>((app, _) => {
                var name = new TextBlock { Text = app?.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis };
                if (app?.Enabled == false) name.Opacity = 0.45;
                return name;
            });
            list.SelectionChanged += (s, e) => details.Content = list.SelectedItem is AcCommonObject app ? Details(app) : null;
            kind.SelectionChanged += (s, e) => Fill();
            filter.TextChanged += (s, e) => Fill();
            // Enabling or disabling replaces the object: refresh the list.
            PythonAppsManager.Instance.WrappersList.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            PythonAppsManager.Instance.WrappersList.WrappedValueChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            LuaAppsManager.Instance.WrappersList.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(Fill);
            LuaAppsManager.Instance.WrappersList.WrappedValueChanged += (s, e) => Dispatcher.UIThread.Post(Fill);

            Dispatcher.UIThread.Post(async () => {
                await PythonAppsManager.Instance.EnsureLoadedAsync();
                await LuaAppsManager.Instance.EnsureLoadedAsync();
                Fill();
            });

            var left = new DockPanel();
            DockPanel.SetDock(kind, Dock.Top);
            DockPanel.SetDock(filter, Dock.Top);
            DockPanel.SetDock(summary, Dock.Bottom);
            left.Children.Add(kind);
            left.Children.Add(filter);
            left.Children.Add(summary);
            left.Children.Add(list);

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,16,*") };
            grid.Children.Add(left);
            var scroll = new ScrollViewer { Content = details };
            Grid.SetColumn(scroll, 2);
            grid.Children.Add(scroll);

            // CM’s app presets: which Python apps are on and where their windows sit (python.ini and forms.ini).
            var presets = new Controls.PresetsBar(AcManager.Tools.Helpers.AcSettings.AcSettingsHolder.AppsPresets, "App layout presets") {
                ShareType = AcManager.Tools.Miscellaneous.SharedEntryType.InGameAppsPreset,
                Margin = new Thickness(0, 0, 0, 10)
            };
            var presetTest = Environment.GetEnvironmentVariable("ACTOOLS_PRESET_SAVE_TEST"); // saves a preset (use a test data folder)
            if (!string.IsNullOrEmpty(presetTest)) Dispatcher.UIThread.Post(() => presets.Save(presetTest), DispatcherPriority.Background);
            ToolTip.SetTip(presets, "Which apps are on and where their windows are in the game; shared with CM on Windows");
            var root = new DockPanel();
            DockPanel.SetDock(presets, Dock.Top);
            root.Children.Add(presets);
            root.Children.Add(grid);
            return root;
        }

        private static Control Details(AcCommonObject app) {
            var panel = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 16, 16) };
            var title = new TextBlock { Text = app.DisplayName, FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            string version = null, author = null, description = null;
            if (app is PythonAppObject py) {
                version = py.Version;
                author = py.Author;
                description = py.Description;
            } else if (app is LuaAppObject lua) {
                version = lua.Version;
                author = lua.Author;
                description = lua.Description;
            }
            var subtitle = new TextBlock {
                Text = string.Join(" · ", new[] { app is PythonAppObject ? "Python app" : "Lua app (CSP)", version == null ? null : "v" + version,
                    author == null ? null : "by " + author, app.Id }.Where(x => !string.IsNullOrWhiteSpace(x))),
                TextWrapping = TextWrapping.Wrap, Classes = { "dim" }
            };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var toggle = new Button { Content = app.Enabled ? "Disable" : "Enable", Command = app.ToggleCommand };
            ToolTip.SetTip(toggle, "Moves the app’s folder out of AC’s apps (or back), as CM does on Windows");
            buttons.Children.Add(toggle);
            buttons.Children.Add(new Button { Content = "Open folder", Command = app.ViewInExplorerCommand });

            panel.Children.Add(title);
            panel.Children.Add(subtitle);
            panel.Children.Add(buttons);

            if (app is PythonAppObject python && app.Enabled) {
                // AC’s python.ini (in AC’s cfg folder): which apps the game loads.
                var active = new CheckBox { Content = "Load in the game (AC’s app list, cfg/python.ini)" };
                active.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(PythonAppObject.IsActive)) { Source = python, Mode = BindingMode.TwoWay });
                panel.Children.Add(active);
            }

            var cleaned = ViewModels.ContentText.CleanDescription(description);
            if (!string.IsNullOrWhiteSpace(cleaned)) panel.Children.Add(new TextBlock { Text = cleaned, TextWrapping = TextWrapping.Wrap, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left });

            if (app is PythonAppObject withConfigs && app.Enabled) {
                try {
                    var configs = withConfigs.GetAppConfigs().ToList();
                    foreach (var config in configs) {
                        panel.Children.Add(new Border { Height = 1, Background = Platform.Appearance.Brush("CmSeparatorBrush"), Margin = new Thickness(0, 8) });
                        panel.Children.Add(CspSettingsPage.ConfigView(config, "Settings: " + config.FileNameWithoutExtension, null));
                    }
                } catch (Exception e) {
                    NonfatalError.Notify("Can’t load the app’s settings", e);
                }
            }
            return panel;
        }
    }
}
