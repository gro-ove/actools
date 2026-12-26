using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.DataFile;
using AcTools.Utils;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// The values of one saved setup, as CM’s setup page shows them: the car’s setup.ini items (CM’s CarSetupEntry:
    /// names, ranges, defaults, gear ratios), grouped in tabs, plus the tyres. Edits go to the CarSetupObject in memory;
    /// <see cref="SaveAsync"/> writes the file, <see cref="Revert"/> reloads it.
    /// </summary>
    /// <remarks>
    /// Values are written back with the exact inverse of CarSetupEntry.LoadValue (×0.1 for camber, clicks for items
    /// shown in clicks). CM on Windows passes the shown value through unchanged (CarSetupValues.OnEntryChanged), which
    /// changes camber and click items when saved; the shared code is left as it is.
    /// </remarks>
    public sealed class CarSetupEditorModel : IDisposable {
        public sealed class Tab {
            public string Name { get; set; }
            public IReadOnlyList<CarSetupEntry> Entries { get; set; }
        }

        private readonly CarObject _car;
        private readonly List<CarSetupEntry> _entries;
        private bool _loading;

        public CarSetupObject Setup { get; }
        public IReadOnlyList<Tab> Tabs { get; }
        public IReadOnlyList<SettingEntry> Tyres { get; }

        /// <summary>Why nothing can be edited (no setup.ini in the car’s data), or null.</summary>
        public string Problem { get; }

        public CarSetupEditorModel(CarObject car, CarSetupObject setup) {
            _car = car;
            Setup = setup;
            var data = car.AcdData;
            if (data == null || data.IsEmpty) {
                Problem = "Can’t read this car’s data.";
                _entries = new List<CarSetupEntry>();
                Tabs = new Tab[0];
                Tyres = new SettingEntry[0];
                return;
            }

            _entries = ReadEntries(data, out var locale);
            if (_entries.Count == 0) Problem = "This car has no adjustable setup values (no setup.ini items).";

            Tabs = _entries.GroupBy(x => x.TabKey ?? "?")
                    .Select(x => new Tab {
                        Name = CarSetupObject.FixEntryName(locale?.GetString("TABS", x.Key) ?? x.Key, true),
                        Entries = x.ToList()
                    })
                    .OrderBy(x => x.Name)
                    .ToList();

            Tyres = data.GetIniFile("tyres.ini").GetSections("FRONT", -1)
                    .Select((x, i) => new SettingEntry(i, x.GetPossiblyEmpty("NAME") ?? $"Tyres {i + 1}")).ToList();

            LoadValues();
            foreach (var entry in _entries) entry.PropertyChanged += OnEntryChanged;
        }

        /// <summary>The car’s adjustable items, from its setup.ini, as CM reads them.</summary>
        private static List<CarSetupEntry> ReadEntries(AcTools.DataFile.DataWrapper data, out AcLocaleProvider locale) {
            locale = null;
            try {
                locale = new AcLocaleProvider(AcRootDirectory.Instance.RequireValue, SettingsHolder.Locale.LocaleName, "setup");
            } catch (Exception e) {
                Logging.Warning(e);
            }
            var localeValue = locale;
            return data.GetIniFile("setup.ini")
                    .Where(x => x.Value.ContainsKey("TAB") || x.Value.ContainsKey("RATIOS"))
                    .Select(x => {
                        try {
                            return new CarSetupEntry(x.Key, x.Value, localeValue, data);
                        } catch (Exception e) {
                            Logging.Warning($"{x.Key}: {e.Message}");
                            return null;
                        }
                    })
                    .Where(x => x != null && x.Step != 0d) // as CM
                    .ToList();
        }

        /// <summary>
        /// Writes a new setup with every item at the car’s default (setup.ini’s DEFAULT, or the middle of the range as
        /// CM shows it) and the car’s default tyres, in AC’s format. Returns a problem, or null.
        /// </summary>
        public static string WriteDefaults(CarObject car, string filename) {
            var data = car.AcdData;
            if (data == null || data.IsEmpty) return "Can’t read this car’s data.";
            var entries = ReadEntries(data, out _);
            if (entries.Count == 0) return "This car has no adjustable setup values.";
            if (System.IO.File.Exists(filename)) return "A setup with this name already exists.";

            var ini = new AcTools.DataFile.IniFile();
            foreach (var entry in entries) {
                entry.LoadValue(null);
                ini[SavedKey(entry.Key)].Set("VALUE", (int)Math.Round(ToSaved(entry, entry.Value)));
            }
            ini["CAR"].Set("MODEL", car.Id);
            ini["TYRES"].Set("VALUE", data.GetIniFile("tyres.ini")["COMPOUND_DEFAULT"].GetInt("INDEX", 0));
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(filename) ?? ".");
            ini.Save(filename);
            return null;
        }

        /// <summary>A shown value with its units, for lists and comparisons.</summary>
        public static string DisplayValue(CarSetupEntry entry) {
            if (entry.Values != null && entry.Values.Count > 0) {
                // Gears: Value is the index of the gearbox file’s named ratio.
                var ratio = entry.Values.ElementAtOrDefault((int)Math.Round(entry.Value));
                if (ratio.Key != null) return $"{ratio.Key} ({ratio.Value.ToString("0.000", System.Globalization.CultureInfo.CurrentCulture)})";
            }
            return Controls.CarSetupEditor.Format(entry); // as the editor shows it
        }

        /// <summary>All items, in tab order, for comparisons.</summary>
        public IEnumerable<CarSetupEntry> AllEntries => _entries;

        public SettingEntry SelectedTyres {
            get => Tyres.ElementAtOrDefault(Setup.Tyres ?? 0) ?? Tyres.FirstOrDefault();
            set {
                if (value == null) return;
                Setup.Tyres = value.IntValue ?? 0;
                UpdateMaxSpeed();
            }
        }

        /// <summary>The key a setup file uses for an item (gears are stored as INTERNAL_GEAR_n, one-based).</summary>
        private static string SavedKey(string setupKey) {
            return setupKey.StartsWith("GEAR_") && int.TryParse(setupKey.Substring(5), out var gear) ? $"INTERNAL_GEAR_{gear + 1}" : setupKey;
        }

        /// <summary>Inverse of CarSetupEntry.LoadValue: the number the setup file stores for a shown value.</summary>
        public static double ToSaved(CarSetupEntry entry, double shown) {
            switch (entry.StepsMode) {
                case CarSetupStepsMode.ActualValue:
                    return shown / (entry.Key.Split('_')[0] == "CAMBER" ? 0.1 : 1d);
                case CarSetupStepsMode.StepsNormalized:
                    return shown / entry.Step;
                case CarSetupStepsMode.Steps:
                    return (shown - entry.Minimum) / entry.Step;
                default:
                    return shown;
            }
        }

        private void LoadValues() {
            _loading = true;
            try {
                foreach (var entry in _entries) {
                    var key = SavedKey(entry.Key);
                    entry.LoadValue(Setup.Values.Any(x => x.Key == key) ? Setup.GetValue(key) : null);
                }
            } finally {
                _loading = false;
            }
            UpdateMaxSpeed();
        }

        private void OnEntryChanged(object sender, PropertyChangedEventArgs e) {
            if (_loading || e.PropertyName != nameof(CarSetupEntry.Value)) return;
            var entry = (CarSetupEntry)sender;
            Setup.SetValue(SavedKey(entry.Key), ToSaved(entry, entry.Value));
            if (entry.Key.StartsWith("GEAR_") || entry.Key == "FINAL_GEAR_RATIO") UpdateMaxSpeed();
        }

        private void UpdateMaxSpeed() {
            if (!_entries.Any(x => x.Key.StartsWith("GEAR_")) || _car.AcdData == null) return;
            try {
                CarSetupEntry.UpdateRatioMaxSpeed(_entries, _car.AcdData, SelectedTyres?.IntValue, true);
            } catch (Exception e) {
                Logging.Warning(e);
            }
        }

        public bool IsChanged => Setup.Changed;

        public System.Threading.Tasks.Task SaveAsync() => Setup.SaveAsync();

        /// <summary>Drops the edits: reads the file again.</summary>
        public void Revert() {
            Setup.HandleChangedFile(Setup.Location);
            LoadValues();
        }

        public void Dispose() {
            foreach (var entry in _entries) entry.PropertyChanged -= OnEntryChanged;
        }
    }
}
