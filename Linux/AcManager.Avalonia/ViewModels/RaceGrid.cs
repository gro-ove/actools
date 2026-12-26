using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Presets;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;
using Newtonsoft.Json.Linq;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// One opponent of a hand-made grid (CM’s race grid editor): car, skin, name, nationality, and the values that
    /// otherwise come from Quick Drive’s sliders. Empty skin or name: picked at Go; empty AI level or aggression: the
    /// sliders’ values.
    /// </summary>
    public sealed class RaceGridEntry : NotifyPropertyChanged {
        private CarObject _car;

        public CarObject Car {
            get => _car;
            set {
                if (!Apply(value, ref _car)) return;
                Skin = null;
                LoadSkinsAsync().Ignore();
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private IReadOnlyList<CarSkinObject> _skins = new CarSkinObject[0];

        public IReadOnlyList<CarSkinObject> Skins {
            get => _skins;
            private set => Apply(value, ref _skins);
        }

        private async Task LoadSkinsAsync(string selectId = null) {
            var car = _car;
            if (car == null) {
                Skins = new CarSkinObject[0];
                return;
            }
            await car.SkinsManager.EnsureLoadedAsync();
            if (car != _car) return;
            Skins = car.EnabledOnlySkins.OrderBy(x => x.DisplayName).ToList();
            if (selectId != null) _skin = _skins.FirstOrDefault(x => x.Id == selectId);
            OnPropertyChanged(nameof(Skin));
        }

        private CarSkinObject _skin;

        public CarSkinObject Skin {
            get => _skin;
            set {
                if (Apply(value, ref _skin)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private string _name = "";

        public string Name {
            get => _name;
            set {
                if (Apply(value ?? "", ref _name)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private string _nationality = "";

        public string Nationality {
            get => _nationality;
            set {
                if (Apply(value ?? "", ref _nationality)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private decimal? _aiLevel, _aggression;
        private decimal _ballast, _restrictor;

        public decimal? AiLevel {
            get => _aiLevel;
            set {
                if (Apply(value.HasValue ? Math.Max(0, Math.Min(100, Math.Round(value.Value))) : (decimal?)null, ref _aiLevel)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        public decimal? Aggression {
            get => _aggression;
            set {
                if (Apply(value.HasValue ? Math.Max(0, Math.Min(100, Math.Round(value.Value))) : (decimal?)null, ref _aggression)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Kilograms.</summary>
        public decimal Ballast {
            get => _ballast;
            set {
                if (Apply(Math.Max(0, Math.Round(value)), ref _ballast)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Percent.</summary>
        public decimal Restrictor {
            get => _restrictor;
            set {
                if (Apply(Math.Max(0, Math.Min(100, Math.Round(value))), ref _restrictor)) Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        public event EventHandler Changed;

        public JObject ToJson() {
            return new JObject {
                ["car"] = _car?.Id, ["skin"] = _skin?.Id, ["name"] = _name, ["nationality"] = _nationality,
                ["ai"] = _aiLevel, ["aggression"] = _aggression, ["ballast"] = _ballast, ["restrictor"] = _restrictor
            };
        }

        public static RaceGridEntry FromJson(JObject j) {
            var car = CarsManager.Instance.GetById((string)j["car"] ?? "");
            if (car == null) return null;
            var entry = new RaceGridEntry {
                _car = car, _name = (string)j["name"] ?? "", _nationality = (string)j["nationality"] ?? "",
                _aiLevel = (decimal?)j["ai"], _aggression = (decimal?)j["aggression"],
                _ballast = (decimal?)j["ballast"] ?? 0, _restrictor = (decimal?)j["restrictor"] ?? 0
            };
            entry.LoadSkinsAsync((string)j["skin"]).Ignore();
            return entry;
        }
    }

    /// <summary>
    /// The hand-made grid, saved with Quick Drive’s other values. As a preset it uses CM’s “Race Grids” files, in CM’s
    /// format with mode “custom”, so grids move between this build and CM on Windows.
    /// </summary>
    public sealed class RaceGrid : IUserPresetable {
        private const string Key = "Linux.QuickDrive.Grid";

        public ObservableCollection<RaceGridEntry> Entries { get; } = new ObservableCollection<RaceGridEntry>();

        public event EventHandler Changed;

        public RaceGrid() {
            Import(ValuesStorage.Get<string>(Key));
            Entries.CollectionChanged += (s, e) => {
                foreach (var entry in e.NewItems?.OfType<RaceGridEntry>() ?? Enumerable.Empty<RaceGridEntry>()) entry.Changed += OnEntryChanged;
                OnEntryChanged(null, EventArgs.Empty);
            };
            foreach (var entry in Entries) entry.Changed += OnEntryChanged;
        }

        private void OnEntryChanged(object sender, EventArgs e) {
            ValuesStorage.Set(Key, Export());
            Changed?.Invoke(this, EventArgs.Empty);
        }

        #region CM’s race grid presets (AcManager.Controls’ RaceGridViewModel.SaveableData)
        public const string PresetsKey = "Race Grids";
        private const string CustomModeId = "custom";

        public bool CanBeSaved => Entries.Count > 0;
        public string PresetableKey => PresetsKey;
        public PresetsCategory PresetableCategory { get; } = new PresetsCategory(PresetsKey);

        /// <summary>Set when a preset couldn’t be loaded as it is (CM’s random grid modes); shown by the editor.</summary>
        public string LastImportNote { get; private set; }

        public string ExportToPresetData() {
            var list = Entries.ToList();
            JArray Array<T>(Func<RaceGridEntry, T> fn) => new JArray(list.Select(x => (object)fn(x)));
            var j = new JObject {
                ["ModeId"] = CustomModeId,
                ["FilterValue"] = null,
                ["CarIds"] = Array(x => x.Car?.Id),
                ["OpponentsNumber"] = list.Count,
                // Same conventions as CM: arrays only when something is set; −1 means “not set” for AI values.
                ["AiLevel"] = 95, ["AiLevelMin"] = 85, ["AiLevelArrangeRandom"] = 0.1,
                ["AiAggression"] = 0, ["AiAggressionMin"] = 0, ["AiAggressionArrangeRandom"] = 0.1
            };
            if (list.Any(x => x.AiLevel.HasValue)) j["AiLevels"] = Array(x => (double)(x.AiLevel ?? -1));
            if (list.Any(x => x.Aggression.HasValue)) j["AiAggressions"] = Array(x => (double)(x.Aggression ?? -1));
            if (list.Any(x => x.Ballast != 0)) j["Ballasts"] = Array(x => (double)x.Ballast);
            if (list.Any(x => x.Restrictor != 0)) j["Restrictors"] = Array(x => (double)x.Restrictor);
            if (list.Any(x => !string.IsNullOrEmpty(x.Name))) j["Names"] = Array(x => string.IsNullOrEmpty(x.Name) ? null : x.Name);
            if (list.Any(x => !string.IsNullOrEmpty(x.Nationality))) {
                j["Nationalities"] = Array(x => string.IsNullOrEmpty(x.Nationality) ? null : x.Nationality);
            }
            if (list.Any(x => x.Skin != null)) j["SkinIds"] = Array(x => x.Skin?.Id);
            return j.ToString(Newtonsoft.Json.Formatting.Indented);
        }

        public void ImportFromPresetData(string data) {
            LastImportNote = null;
            JObject j;
            try {
                j = JObject.Parse(data);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t load the grid", e);
                return;
            }

            var mode = (string)j["ModeId"] ?? CustomModeId;
            var carIds = j["CarIds"]?.Select(x => (string)x).ToList() ?? new List<string>();
            if (mode != CustomModeId) {
                // CM’s other modes pick opponents at random from candidates; this grid is a fixed list.
                LastImportNote = $"This grid uses CM’s “{mode}” mode (random opponents from candidates), which only CM on "
                        + "Windows has. " + (carIds.Count > 0 ? "Its candidate cars were added once each." : "Nothing was loaded.");
                if (carIds.Count == 0) return;
            }

            T At<T>(string key, int index) {
                var array = j[key] as JArray;
                return array != null && index < array.Count && array[index].Type != JTokenType.Null ? array[index].ToObject<T>() : default;
            }

            var entries = new List<RaceGridEntry>();
            var missing = 0;
            for (var i = 0; i < carIds.Count; i++) {
                var ai = At<double?>("AiLevels", i);
                var aggression = At<double?>("AiAggressions", i);
                var entry = RaceGridEntry.FromJson(new JObject {
                    ["car"] = carIds[i], ["skin"] = At<string>("SkinIds", i),
                    ["name"] = At<string>("Names", i), ["nationality"] = At<string>("Nationalities", i),
                    ["ai"] = ai >= 0 ? (decimal?)(decimal)ai.Value : null,
                    ["aggression"] = aggression >= 0 ? (decimal?)(decimal)aggression.Value : null,
                    ["ballast"] = (decimal)(At<double?>("Ballasts", i) ?? 0), ["restrictor"] = (decimal)(At<double?>("Restrictors", i) ?? 0)
                });
                if (entry == null) missing++;
                else entries.Add(entry);
            }

            Entries.Clear();
            foreach (var entry in entries) Entries.Add(entry);
            if (missing > 0) {
                LastImportNote = (LastImportNote == null ? "" : LastImportNote + " ")
                        + $"{missing} car{(missing == 1 ? " isn’t" : "s aren’t")} installed and {(missing == 1 ? "was" : "were")} left out.";
            }
        }
        #endregion

        public string Export() => new JArray(Entries.Select(x => x.ToJson())).ToString(Newtonsoft.Json.Formatting.None);

        public void Import(string data) {
            Entries.Clear();
            if (string.IsNullOrWhiteSpace(data)) return;
            try {
                foreach (var entry in JArray.Parse(data).OfType<JObject>().Select(RaceGridEntry.FromJson).Where(x => x != null)) {
                    Entries.Add(entry);
                }
            } catch (Exception e) {
                Logging.Warning(e);
            }
        }
    }
}
