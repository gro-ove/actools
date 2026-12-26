using System;
using System.IO;
using System.Linq;
using AcManager.Tools.Data;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.GameProperties;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.DataFile;
using AcTools.Processes;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Serialization;
using StringBasedFilter;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// One of Custom Shaders Patch’s new race modes (extension/lua/new-modes/&lt;id&gt;, CM’s NewRaceModeData), with the
    /// rules from its manifest read as CM’s QuickDrive_Custom reads them: the base session, fixed or free AI level,
    /// laps, starting position, penalties, allowed cars and tracks, and forced weather, date or wind.
    /// </summary>
    public sealed class CspNewMode {
        public enum Session { Practice, TrackDay, Race }

        public NewRaceModeData Data { get; }
        public string Id => Data.Id;
        public string DisplayName => Data.DisplayName;
        public string Description { get; }
        public Session BaseSession { get; }

        public int AiLimit { get; }
        public int AiLevel { get; } = -1; // -1: user’s choice
        public int LapsCount { get; } = -1;
        public int StartingPosition { get; } = -1;
        public bool? Penalties { get; }
        public Game.JumpStartPenaltyType? JumpStartPenalty { get; }
        public double SpeedLimit { get; }
        public Game.StartType StartType { get; } = Game.StartType.Pit;

        private readonly string _forceWeather;
        private readonly long? _forceDateTime;
        private readonly Tuple<double, double> _forceWind;
        private readonly string _carsFilterText, _tracksFilterText;
        private readonly IFilter<CarObject> _carsFilter;
        private readonly IFilter<TrackObjectBase> _tracksFilter;

        public CspNewMode(NewRaceModeData data) {
            Data = data;
            var manifest = new IniFile(Path.Combine(data.Location, "manifest.ini"));
            var rules = manifest["RULES"];
            BaseSession = rules.GetNonEmpty("BASE_MODE", "PRACTICE") switch {
                "TRACK_DAY" => Session.TrackDay,
                "RACE" => Session.Race,
                _ => Session.Practice
            };

            _forceWeather = rules.GetNonEmpty("FORCE_WEATHER");
            _forceDateTime = rules.GetNonEmpty("FORCE_DATETIME").As<long?>();
            if (rules.GetNonEmpty("FORCE_WIND")?.Split(',') is string[] wind) {
                _forceWind = Tuple.Create(wind[0].As(0d), wind.ElementAtOrDefault(1).As(0d));
            }

            (_carsFilterText, _carsFilter) = CreateFilter(rules.GetNonEmpty("ALLOWED_CARS"), CarObjectTester.Instance);
            (_tracksFilterText, _tracksFilter) = CreateFilter(rules.GetNonEmpty("ALLOWED_TRACKS"), TrackObjectBaseTester.Instance);

            var penalties = rules.GetInt("PENALTIES", -1);
            if (penalties != -1) Penalties = penalties == 1;

            if (BaseSession == Session.Practice) {
                AiLimit = 0;
                StartType = Game.StartType.Values.GetByIdOrDefault(rules.GetNonEmpty("START_TYPE") ?? "") ?? Game.StartType.Pit;
            } else {
                AiLimit = rules.GetInt("AI_LIMIT", int.MaxValue);
                if (AiLimit > 0) AiLevel = rules.GetInt("AI_LEVEL", -1);
                if (BaseSession == Session.Race) {
                    LapsCount = rules.GetInt("LAPS_COUNT", -1);
                    var jumpStart = rules.GetNonEmpty("JUMP_START_PENALTY");
                    if (jumpStart != null && Enum.TryParse<Game.JumpStartPenaltyType>(jumpStart, true, out var parsed)) JumpStartPenalty = parsed;
                    StartingPosition = rules.GetInt("STARTING_POSITION", -1);
                } else {
                    SpeedLimit = rules.GetDouble("SPEED_LIMIT", 0d);
                }
            }

            Description = data.Description;
            try {
                var details = Path.Combine(data.Location, "description.txt");
                if (File.Exists(details)) Description = File.ReadAllText(details).Trim();
            } catch (Exception e) {
                Logging.Warning(e);
            }
        }

        /// <summary>“filter @ description”, as in CM; “*” means anything.</summary>
        private static (string, IFilter<T>) CreateFilter<T>(string value, ITester<T> tester) {
            if (value == null || value == "*") return (null, null);
            var i = value.IndexOf('@');
            var filter = i == -1 ? value : value.Substring(0, i).TrimEnd();
            var text = i == -1 ? filter : value.Substring(i + 1).TrimStart();
            try {
                return (text, Filter.Create(tester, filter));
            } catch (Exception e) {
                Logging.Warning(e);
                return (text, null);
            }
        }

        public bool HasOpponents => BaseSession != Session.Practice && AiLimit > 0;

        /// <summary>Why the car or track doesn’t fit this mode, or null.</summary>
        public string CheckFits(CarObject car, TrackObjectBase track) {
            if (car != null && _carsFilter?.Test(car) == false) return $"Car is not for this mode (needs: {_carsFilterText})";
            if (track != null && _tracksFilter?.Test(track) == false) return $"Track is not for this mode (needs: {_tracksFilterText})";
            return null;
        }

        public NewModeDetails CreateDetails() => new NewModeDetails(Id, _forceWeather, _forceDateTime, _forceWind);

        #region Settings
        private PythonAppConfig _config;
        private bool _configLoaded;

        /// <summary>
        /// The mode’s settings.ini as an editable config (CM’s InitializeConfig): edits are kept in CM’s storage under
        /// CM’s own key and written to cfg/extension/state/lua/new_modes/&lt;id&gt;__settings.ini at Go, as CM does.
        /// Null for modes without settings.
        /// </summary>
        public PythonAppConfig Config {
            get {
                if (_configLoaded) return _config;
                _configLoaded = true;
                try {
                    _config = new PythonAppConfigs(new PythonAppConfigParams(Data.Location) {
                        FilesRelativeDirectory = AcRootDirectory.Instance.RequireValue,
                        ScanFunc = d => Directory.GetFiles(d, "settings.ini"),
                        ConfigFactory = (p, f) => {
                            try {
                                return new[] { PythonAppConfig.Create(p, f, true, Data.GetUserSettingsFilename()) };
                            } catch (Exception e) {
                                Logging.Warning(e);
                                return null;
                            }
                        },
                        SaveOnlyNonDefault = true,
                    }).FirstOrDefault();
                } catch (Exception e) {
                    Logging.Warning(e);
                }
                if (_config != null) {
                    var key = $@".new-mode.{Id}";
                    var saved = ValuesStorage.Get<string>(key);
                    if (!string.IsNullOrEmpty(saved)) _config.Import(saved);
                    _config.ValueChanged += (s, e) => ValuesStorage.Set(key, _config.Serialize());
                }
                return _config;
            }
        }

        public bool HasSettings => File.Exists(Path.Combine(Data.Location, "settings.ini"));

        /// <summary>At Go, as CM: the settings file CSP reads for this mode. Modes without settings leave it alone.</summary>
        public void PublishSettings() {
            if (Config != null) Data.PublishSettings(Config.Serialize());
        }
        #endregion

        public override string ToString() => DisplayName;
    }
}
