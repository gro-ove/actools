using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AcManager.Tools.GameProperties;
using AcManager.Tools.Helpers.AcSettings;
using AcManager.Tools.Helpers.PresetsPerMode;
using AcManager.Tools.Managers.Presets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// CM’s presets per mode: rules like “online → this video preset, these apps”. The rules are kept where CM keeps
    /// them (Values.data, “PresetsPerMode.sd”), and CM’s ModeSpecificPresetsHelper applies them when a race starts and
    /// puts the settings back afterwards — already part of the Linux race start.
    /// </summary>
    public static class PresetsPerModePage {
        /// <summary>CM’s list, editable: saved on every change.</summary>
        private sealed class Rules : PresetsPerModeBase {
            public readonly List<PresetPerMode> Entries = new List<PresetPerMode>();

            public Rules() {
                Saveable.Initialize();
            }

            protected override void SetEntries(IEnumerable<PresetPerMode> entries) {
                Entries.Clear();
                if (entries != null) Entries.AddRange(entries);
            }

            public override IEnumerable<PresetPerMode> GetEntries() => Entries;

            public void Save() => Saveable.SaveLater();
        }

        public static Control Create() {
            var rules = new Rules();
            var list = new StackPanel { Spacing = 10 };
            var root = new StackPanel { Spacing = 8, MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
            root.Children.Add(new TextBlock { Text = "Presets per mode", FontSize = 18, FontWeight = FontWeight.SemiBold });
            root.Children.Add(new TextBlock {
                Text = "Different AC settings for some kinds of sessions: when a race matches a rule, its presets are applied before AC starts and "
                        + "the previous settings come back after. Rules apply in order; later ones win. Presets are made with “Save as…” on the apps "
                        + "page and elsewhere (shared with CM on Windows).",
                TextWrapping = TextWrapping.Wrap, Opacity = 0.65
            });

            void Fill() {
                list.Children.Clear();
                foreach (var rule in rules.Entries.ToList()) list.Children.Add(RuleView(rule, rules, Fill));
                if (rules.Entries.Count == 0) list.Children.Add(new TextBlock { Text = "No rules yet.", Classes = { "dim" } });
            }

            var add = new Button { Content = "Add a rule" };
            add.Click += (s, e) => {
                var first = ModeSpecificPresetsHelper.GetModes().FirstOrDefault();
                var rule = new PresetPerMode { Enabled = true, ConditionId = first?.Id, ConditionFn = first?.Script };
                rules.Entries.Add(rule);
                rules.Save();
                Fill();
            };
            // Test switch (use a test data folder): adds an “online → first app preset” rule.
            if (Environment.GetEnvironmentVariable("ACTOOLS_PPM_TEST") == "1" && rules.Entries.Count == 0) {
                var online = ModeSpecificPresetsHelper.GetModes().FirstOrDefault(x => x.Id == "online");
                var preset = PresetsManager.Instance.GetSavedPresets(AcSettingsHolder.AppsPresetsCategory).FirstOrDefault();
                var rule = new PresetPerMode { Enabled = true, ConditionId = online?.Id, ConditionFn = online?.Script };
                if (preset != null) {
                    rule.Apps.Filename = preset.VirtualFilename;
                    rule.Apps.IsEnabled = true;
                }
                rules.Entries.Add(rule);
                rules.Save();
            }
            Fill();
            root.Children.Add(list);
            root.Children.Add(add);
            return new ScrollViewer { Content = root };
        }

        private static Control RuleView(PresetPerMode rule, Rules rules, Action refresh) {
            void Changed() => rules.Save();

            var modes = ModeSpecificPresetsHelper.GetModes().OrderBy(x => x.Category).ThenBy(x => x.DisplayName).ToList();
            var mode = new ComboBox {
                ItemsSource = modes, MinWidth = 240,
                SelectedItem = modes.FirstOrDefault(x => x.Id == rule.ConditionId) ?? modes.FirstOrDefault(x => x.Script == rule.ConditionFn),
                ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<ModeSpecificPresetsHelper.Mode>((x, _) =>
                        new TextBlock { Text = x == null ? null : (string.IsNullOrEmpty(x.Category) ? "" : x.Category + " › ") + x.DisplayName })
            };
            var param = new TextBox { Width = 200, Text = rule.ScriptParam };
            void UpdateParam() {
                param.PlaceholderText = rule.ScriptParamName;
                param.IsVisible = !string.IsNullOrEmpty(rule.ScriptParamName);
            }
            mode.SelectionChanged += (s, e) => {
                if (mode.SelectedItem is ModeSpecificPresetsHelper.Mode m) {
                    rule.ConditionId = m.Id;
                    rule.ConditionFn = m.Script;
                    UpdateParam();
                    Changed();
                }
            };
            param.LostFocus += (s, e) => {
                rule.ScriptParam = param.Text;
                Changed();
            };
            UpdateParam();

            var enabled = new ToggleSwitch { OnContent = "", OffContent = "", IsChecked = rule.Enabled, Padding = new Thickness(0) };
            enabled.IsCheckedChanged += (s, e) => {
                rule.Enabled = enabled.IsChecked == true;
                Changed();
            };
            var delete = new Button { Content = "Remove" };
            delete.Click += (s, e) => {
                rules.Entries.Remove(rule);
                rules.Save();
                refresh();
            };
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = {
                enabled, new TextBlock { Text = "When", VerticalAlignment = VerticalAlignment.Center }, mode, param, delete
            } };

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*"), RowSpacing = 6, Margin = new Thickness(0, 8, 0, 0) };
            void Row(string label, Control control) {
                var r = grid.RowDefinitions.Count;
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var text = new TextBlock { Text = label, Classes = { "dim" }, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetRow(text, r);
                Grid.SetRow(control, r);
                Grid.SetColumn(control, 1);
                grid.Children.Add(text);
                grid.Children.Add(control);
            }
            Row("Apps", PresetPicker(rule.Apps, AcSettingsHolder.AppsPresetsCategory, Changed));
            Row("Video", PresetPicker(rule.Video, AcSettingsHolder.VideoPresetsCategory, Changed));
            Row("Audio", PresetPicker(rule.Audio, AcSettingsHolder.AudioPresetsCategory, Changed));
            Row("Controls", ControlsPicker(rule.Controls, Changed));

            return new Border {
                Classes = { "panel" }, Padding = new Thickness(14, 10),
                Child = new StackPanel { Children = { header, grid } }
            };
        }

        private sealed class Choice {
            public string Name, Filename;
            public override string ToString() => Name;
        }

        /// <summary>“Keep current” or one of the saved presets of that kind.</summary>
        private static Control Picker(CustomPresetEntryBase entry, IEnumerable<Choice> choices, Action changed) {
            var items = new List<Choice> { new Choice { Name = "keep as it is" } };
            items.AddRange(choices);
            if (entry.Filename != null && items.All(x => !string.Equals(x.Filename, entry.Filename, StringComparison.OrdinalIgnoreCase))) {
                items.Add(new Choice { Name = Path.GetFileNameWithoutExtension(entry.Filename) + " (missing)", Filename = entry.Filename });
            }
            var combo = new ComboBox { ItemsSource = items, MinWidth = 280 };
            combo.SelectedItem = entry.IsEnabled
                    ? items.FirstOrDefault(x => string.Equals(x.Filename, entry.Filename, StringComparison.OrdinalIgnoreCase)) ?? items[0]
                    : items[0];
            combo.SelectionChanged += (s, e) => {
                if (!(combo.SelectedItem is Choice c)) return;
                entry.IsEnabled = c.Filename != null;
                if (c.Filename != null) entry.Filename = c.Filename;
                changed();
            };
            if (items.Count == 1) combo.PlaceholderText = "no saved presets";
            return combo;
        }

        private static Control PresetPicker(CustomPresetEntryBase entry, PresetsCategory category, Action changed) {
            IEnumerable<Choice> choices;
            try {
                choices = PresetsManager.Instance.GetSavedPresets(category).OrderBy(x => x.DisplayName)
                        .Select(x => new Choice { Name = x.DisplayName, Filename = x.VirtualFilename }).ToList();
            } catch (Exception e) {
                Logging.Warning(e);
                choices = new Choice[0];
            }
            return Picker(entry, choices, changed);
        }

        /// <summary>Controls presets are AC’s own saved setups (cfg/controllers/savedsetups).</summary>
        private static Control ControlsPicker(CustomPresetEntryBase entry, Action changed) {
            IEnumerable<Choice> choices;
            try {
                var directory = ControlsSettings.UserPresetsDirectory;
                choices = Directory.Exists(directory)
                        ? Directory.GetFiles(directory, "*.ini", SearchOption.AllDirectories).OrderBy(x => x)
                                .Select(x => new Choice { Name = Path.GetFileNameWithoutExtension(x), Filename = x }).ToList()
                        : new List<Choice>();
            } catch (Exception e) {
                Logging.Warning(e);
                choices = new Choice[0];
            }
            return Picker(entry, choices, changed);
        }
    }
}
