using System;
using System.IO;
using System.Linq;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers.Presets;
using Avalonia.Controls;
using Avalonia.Layout;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s user presets for anything that can save and load itself (IUserPresetable): a list of saved presets
    /// (CM’s Presets folder, shared with CM on Windows) that loads the picked one, and “Save as…”.
    /// </summary>
    public sealed class PresetsBar : StackPanel {
        private readonly IUserPresetable _presetable;
        private readonly ComboBox _list = new ComboBox { MinWidth = 220, PlaceholderText = "Load a preset" };
        private bool _filling;

        public PresetsBar(IUserPresetable presetable, string label = "Presets") {
            _presetable = presetable;
            Orientation = Orientation.Horizontal;
            Spacing = 8;
            _list.ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<ISavedPresetEntry>((x, _) => new TextBlock { Text = x?.DisplayName });
            _list.DropDownOpened += (s, e) => Fill();
            _list.SelectionChanged += (s, e) => {
                if (!_filling && _list.SelectedItem is ISavedPresetEntry entry) Load(entry);
            };
            var save = new Button { Content = "Save as…" };
            save.Click += async (s, e) => {
                var name = await FirstFloor.ModernUI.Dialogs.Prompt.ShowAsync("Preset name:", "Save preset", (_list.SelectedItem as ISavedPresetEntry)?.DisplayName,
                        "like: Racing, Hotlap");
                if (string.IsNullOrWhiteSpace(name)) return;
                Save(name.Trim());
            };
            if (!string.IsNullOrEmpty(label)) Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } });
            Children.Add(_list);
            Children.Add(save);
            Fill();
        }

        private void Fill() {
            _filling = true;
            try {
                var selected = (_list.SelectedItem as ISavedPresetEntry)?.VirtualFilename;
                var items = PresetsManager.Instance.GetSavedPresets(_presetable.PresetableCategory).OrderBy(x => x.DisplayName).ToList();
                _list.ItemsSource = items;
                _list.SelectedItem = items.FirstOrDefault(x => x.VirtualFilename == selected);
            } catch (Exception e) {
                Logging.Warning(e);
            } finally {
                _filling = false;
            }
        }

        private AcManager.Tools.Miscellaneous.SharedEntryType? _shareType;

        /// <summary>
        /// When set, a “Share” button uploads the current state as this kind of CM preset (CM’s sharing service; the
        /// link opens in CM on Windows and Linux), named after the picked preset.
        /// </summary>
        public AcManager.Tools.Miscellaneous.SharedEntryType? ShareType {
            get => _shareType;
            set {
                if (_shareType.HasValue || !value.HasValue) return;
                _shareType = value;
                var share = new Button { Content = "Share" };
                ToolTip.SetTip(share, "Upload the current settings to CM’s sharing service and get a link");
                share.Click += async (s, e) => {
                    try {
                        var data = _presetable.ExportToPresetData();
                        if (data == null) return;
                        await Platform.LinuxSharing.ShareAsync(value.Value, (_list.SelectedItem as ISavedPresetEntry)?.DisplayName, null, data);
                    } catch (Exception ex) {
                        NonfatalError.Notify("Can’t share preset", ex);
                    }
                };
                Children.Add(share);
            }
        }

        /// <summary>For tests: shares as the Share button does.</summary>
        internal System.Threading.Tasks.Task ShareForTestsAsync() {
            return _shareType.HasValue
                    ? Platform.LinuxSharing.ShareAsync(_shareType.Value, (_list.SelectedItem as ISavedPresetEntry)?.DisplayName, null, _presetable.ExportToPresetData())
                    : System.Threading.Tasks.Task.CompletedTask;
        }

        /// <summary>After a preset was loaded (the owner may show what came of it).</summary>
        public event Action PresetLoaded;

        /// <summary>Loads a saved preset by its name (tests).</summary>
        public bool LoadByName(string name) {
            Fill();
            var entry = (_list.ItemsSource as System.Collections.Generic.IEnumerable<ISavedPresetEntry>)?.FirstOrDefault(x => x.DisplayName == name);
            if (entry == null) return false;
            _list.SelectedItem = entry;
            return true;
        }

        private void Load(ISavedPresetEntry entry) {
            try {
                _presetable.ImportFromPresetData(System.Text.Encoding.UTF8.GetString(entry.ReadBinaryData()));
                PresetLoaded?.Invoke();
            } catch (Exception e) {
                NonfatalError.Notify("Can’t load the preset", e);
            }
        }

        /// <summary>Saves the current state under a name (a file in CM’s Presets folder; same name replaces it).</summary>
        public void Save(string name) {
            try {
                foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
                var filename = PresetsManager.Instance.GetPresetFilename(_presetable.PresetableCategory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(filename) ?? ".");
                File.WriteAllText(filename, _presetable.ExportToPresetData());
                Fill();
                _filling = true;
                _list.SelectedItem = (_list.ItemsSource as System.Collections.Generic.IEnumerable<ISavedPresetEntry>)?.FirstOrDefault(x => x.DisplayName == name);
                _filling = false;
            } catch (Exception e) {
                NonfatalError.Notify("Can’t save the preset", e);
            }
        }
    }
}
