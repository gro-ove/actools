using System;
using System.Linq;
using AcManager.Tools.Miscellaneous;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CSP’s own settings, from CM’s PatchSettingsModel: every module CSP describes in extension/config (lights,
    /// WeatherFX, graphics adjustments…), with the types CSP declares (switches, sliders, choices, text). Values are
    /// written by CM’s config code to Documents/Assetto Corsa/cfg/extension, as on Windows.
    /// </summary>
    public static class CspSettingsPage {
        private static PatchSettingsModel _model;

        public static Control Create() {
            _model ??= PatchSettingsModel.Create().SetupWatcher();
            var pages = _model.Pages.Where(x => x.Config != null).ToList();
            if (pages.Count == 0) {
                return new TextBlock { Text = "No CSP settings found (is Custom Shaders Patch installed?)", Margin = new Thickness(0, 8) };
            }

            var host = new ContentControl();
            var list = new ListBox {
                ItemsSource = pages,
                Width = 260,
                ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<PatchSettingsModel.PatchPage>((page, _) => page == null ? new TextBlock() :
                        new StackPanel {
                            Spacing = 1,
                            Children = {
                                new TextBlock { Text = page.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis },
                                Dim(page.Group, 11)
                            }
                        })
            };
            list.Classes.Add("compact");
            list.SelectionChanged += (s, e) => {
                if (list.SelectedItem is PatchSettingsModel.PatchPage page && page.Config != null) {
                    host.Content = ConfigView(page);
                    FirstFloor.ModernUI.Helpers.ValuesStorage.Set("Linux.Csp.SelectedPage", page.Id);
                }
            };
            var stored = Environment.GetEnvironmentVariable("ACTOOLS_CSP_PAGE") ?? FirstFloor.ModernUI.Helpers.ValuesStorage.Get<string>("Linux.Csp.SelectedPage");
            list.SelectedItem = pages.FirstOrDefault(x => x.Id == stored || System.IO.Path.GetFileName(x.Id) == stored) ?? pages.FirstOrDefault();

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,16,*") };
            var scroll = new ScrollViewer { Content = host };
            Grid.SetColumn(scroll, 2);
            grid.Children.Add(list);
            grid.Children.Add(scroll);

            // CM’s CSP presets (“Custom Shaders Patch Presets”, .ini files shared with CM on Windows): every module’s
            // values at once. Loading one rewrites CSP’s settings files, then the shown page is rebuilt.
            var presets = new Controls.PresetsBar(_model.Presets, "Presets") { Margin = new Thickness(0, 0, 0, 10), ShareType = AcManager.Tools.Miscellaneous.SharedEntryType.CspSettings };
            presets.PresetLoaded += () => {
                if (list.SelectedItem is PatchSettingsModel.PatchPage page && page.Config != null) host.Content = ConfigView(page);
            };
            var save = Environment.GetEnvironmentVariable("ACTOOLS_CSP_PRESET_SAVE"); // tests: test data folder
            if (!string.IsNullOrEmpty(save)) presets.Save(save);
            var load = Environment.GetEnvironmentVariable("ACTOOLS_CSP_PRESET_LOAD"); // tests: test AC folder and prefix only
            if (!string.IsNullOrEmpty(load)) Console.Error.WriteLine($"[csp-preset] load {load}: {presets.LoadByName(load)}");
            DockPanel.SetDock(presets, Dock.Top);
            return new DockPanel { Children = { presets, grid } };
        }

        private static TextBlock Dim(string text, double size = 12) {
            var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
            block.Classes.Add("dim");
            return block;
        }

        private static Control ConfigView(PatchSettingsModel.PatchPage page) {
            return ConfigView(page.Config, page.DisplayName, page.Description);
        }

        /// <summary>Editor for any of CM’s app configs (CSP modules, Python apps’ settings).</summary>
        public static Control ConfigView(PythonAppConfig config, string displayName, string fallbackDescription) {
            var panel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 16, 16) };
            var title = new DockPanel();
            var reset = new Button { Content = "Reset to defaults", Command = config.ResetCommand, IsVisible = config.IsResettable };
            DockPanel.SetDock(reset, Dock.Right);
            title.Children.Add(reset);
            title.Children.Add(new TextBlock { Text = displayName, FontSize = 20, FontWeight = FontWeight.SemiBold });
            panel.Children.Add(title);
            var description = AcManager.Avalonia.ViewModels.ContentText.CleanDescription(config.Description) ?? fallbackDescription;
            if (!string.IsNullOrWhiteSpace(description)) panel.Children.Add(Dim(description));

            foreach (var section in config.SectionsDisplay) {
                if (section.Key == "ℹ") continue; // the module’s own description (name, preview, order), shown above
                if (!config.IsSingleSection) {
                    panel.Children.Add(new TextBlock {
                        Text = section.DisplayName, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 14, 0, 2)
                    });
                }
                if (!string.IsNullOrWhiteSpace(section.HintTop)) panel.Children.Add(Dim(section.HintTop));
                foreach (var value in section.OfType<PythonAppConfigValue>()) {
                    var row = ValueRow(value);
                    if (row != null) panel.Children.Add(row);
                }
                if (!string.IsNullOrWhiteSpace(section.HintBottom)) panel.Children.Add(Dim(section.HintBottom));
            }
            return panel;
        }

        private static Binding Bind(object source, string path, BindingMode mode = BindingMode.OneWay) {
            return new Binding(path) { Source = source, Mode = mode };
        }

        private static Control ValueRow(PythonAppConfigValue value) {
            Control editor;
            switch (value) {
                case PythonAppConfigBoolValue b: {
                    var toggle = new ToggleSwitch { OnContent = null, OffContent = null };
                    toggle.Bind(ToggleButton.IsCheckedProperty, Bind(b, nameof(b.Value), BindingMode.TwoWay));
                    editor = toggle;
                    break;
                }
                case PythonAppConfigRangeValue r: {
                    var slider = new Slider {
                        Minimum = r.Minimum.Value, Maximum = r.Maximum.Value, Width = 280,
                        SmallChange = r.Tick > 0 ? r.Tick : 1, TickFrequency = r.Tick > 0 ? r.Tick : 0,
                        IsSnapToTickEnabled = r.Tick > 0, VerticalAlignment = VerticalAlignment.Center
                    };
                    slider.Bind(RangeBase.ValueProperty, Bind(r, nameof(r.Value), BindingMode.TwoWay));
                    var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 60 };
                    text.Bind(TextBlock.TextProperty, Bind(r, nameof(r.DisplayValueString)));
                    editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { slider, text } };
                    break;
                }
                case PythonAppConfigNumberValue n: {
                    var number = new NumericUpDown { Width = 160, FormatString = "0.###" };
                    number.Bind(NumericUpDown.ValueProperty, new Binding(nameof(n.Value)) {
                        Source = n, Mode = BindingMode.TwoWay,
                        Converter = new global::Avalonia.Data.Converters.FuncValueConverter<double, decimal?>(x => (decimal)x)
                    });
                    number.ValueChanged += (s, e) => { if (e.NewValue is decimal d) n.Value = (double)d; };
                    editor = number;
                    break;
                }
                case PythonAppConfigOptionsValue o: {
                    var combo = new ComboBox { ItemsSource = o.Values, MinWidth = 220, DisplayMemberBinding = new Binding("DisplayName") };
                    combo.Bind(SelectingItemsControl.SelectedItemProperty, Bind(o, nameof(o.Value), BindingMode.TwoWay));
                    editor = combo;
                    break;
                }
                case PythonAppConfigKeyValue k: {
                    editor = KeyEditor(k);
                    break;
                }
                case PythonAppConfigPluginValue plugin: {
                    // CM’s plugin choice: plugins found next to the config (their manifest names), with folder and pack.
                    var combo = new ComboBox { ItemsSource = plugin.Plugins, MinWidth = 220 };
                    combo.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<PythonAppConfigPluginInfo>((x, _) => x == null ? new TextBlock() : new StackPanel {
                        Children = {
                            new TextBlock { Text = x.DisplayName },
                            new TextBlock { Text = x.AuthorVersionLine ?? x.Description ?? "", FontSize = 11, Opacity = 0.65, IsVisible = (x.AuthorVersionLine ?? x.Description) != null }
                        }
                    });
                    combo.Bind(SelectingItemsControl.SelectedItemProperty, Bind(plugin, nameof(plugin.SelectedPlugin), BindingMode.TwoWay));
                    var folder = new Button { Content = "Open folder" };
                    folder.Click += (s, e) => plugin.SelectedPlugin?.ViewInExplorerCommand.Execute();
                    var pack = new Button { Content = "Pack" };
                    global::Avalonia.Controls.ToolTip.SetTip(pack, "Pack the selected plugin to share it (CM’s generic mod archive)");
                    pack.Click += (s, e) => plugin.SelectedPlugin?.PackCommand.ExecuteAsync().Ignore();
                    editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { combo, folder, pack } };
                    break;
                }
                default: {
                    if (value.GetType() != typeof(PythonAppConfigValue) && !(value is PythonAppConfigFileValue)) {
                        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                        text.Bind(TextBlock.TextProperty, Bind(value, nameof(value.DisplayValueString)));
                        editor = text;
                    } else {
                        var box = new TextBox { Width = 320 };
                        box.Bind(TextBox.TextProperty, Bind(value, nameof(value.Value), BindingMode.TwoWay));
                        if (value is PythonAppConfigFileValue file) {
                            // CM’s file or folder picker for the value (relative to the app or config, as CM keeps it).
                            var browse = new Button { Content = "…" };
                            global::Avalonia.Controls.ToolTip.SetTip(browse, file.DirectoryMode ? "Select folder" : "Select file");
                            browse.Click += (s, e) => file.ChangeFileCommand.Execute();
                            editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { box, browse } };
                        } else {
                            editor = box;
                        }
                    }
                    break;
                }
            }

            editor.HorizontalAlignment = HorizontalAlignment.Left;
            var label = new TextBlock { Text = value.DisplayName, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Width = 260 };
            var row = new DockPanel { Children = { label, editor }, Margin = new Thickness(0, 2) };
            DockPanel.SetDock(label, Dock.Left);
            if (!string.IsNullOrWhiteSpace(value.ToolTip)) global::Avalonia.Controls.ToolTip.SetTip(row, value.ToolTip);
            row.Bind(Visual.IsVisibleProperty, Bind(value, nameof(value.IsHidden), BindingMode.OneWay).WithConverter(x => !(bool)x));
            row.Bind(global::Avalonia.Input.InputElement.IsEnabledProperty, Bind(value, nameof(value.IsEnabled)));
            return row;
        }

        /// <summary>
        /// CM’s key binding input for CSP’s keys: “Assign” waits for the next key (Escape cancels), “Clear” removes it. The
        /// value is the Windows virtual key code, as CSP and CM keep it.
        /// </summary>
        private static Control KeyEditor(PythonAppConfigKeyValue k) {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 120 };
            var assign = new Button { Content = "Assign" };
            var clear = new Button { Content = "Clear" };
            void Update() {
                text.Text = k.IsWaiting ? "Press a key…" : k.Value == System.Windows.Forms.Keys.None ? "None" : k.DisplayValue;
                text.Opacity = k.Value == System.Windows.Forms.Keys.None && !k.IsWaiting ? 0.6 : 1d;
                assign.Content = k.IsWaiting ? "Cancel" : "Assign";
            }
            k.PropertyChanged += (s, e) => global::Avalonia.Threading.Dispatcher.UIThread.Post(Update);

            EventHandler<global::Avalonia.Input.KeyEventArgs> handler = null;
            void Stop(TopLevel top) {
                if (handler != null && top != null) top.RemoveHandler(global::Avalonia.Input.InputElement.KeyDownEvent, handler);
                handler = null;
                k.IsWaiting = false;
            }
            assign.Click += (s, e) => {
                var top = TopLevel.GetTopLevel(assign);
                if (k.IsWaiting) {
                    Stop(top);
                    return;
                }
                if (top == null) return;
                k.IsWaiting = true;
                handler = (o, args) => {
                    args.Handled = true;
                    if (args.Key != global::Avalonia.Input.Key.Escape) {
                        var vk = MainWindow.ToVirtualKey(args.Key);
                        if (vk.HasValue) k.Value = vk.Value;
                    }
                    Stop(top);
                };
                top.AddHandler(global::Avalonia.Input.InputElement.KeyDownEvent, handler, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            };
            clear.Click += (s, e) => k.ClearCommand.Execute();
            Update();
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { text, assign, clear } };
        }

        private static Binding WithConverter(this Binding binding, Func<object, object> convert) {
            binding.Converter = new global::Avalonia.Data.Converters.FuncValueConverter<object, object>(convert);
            return binding;
        }
    }
}
