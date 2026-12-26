using System;
using System.Linq;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Presets;
using AcTools.Processes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// Quick Drive presets: the whole setup (car, skin, track, mode and its options, conditions, opponents, assists)
    /// as JSON in CM’s Presets folder. Kept apart from CM’s own “Quick Drive” presets on Windows, whose format follows
    /// CM’s WPF view models; a folder of their own keeps either side from misreading the other’s.
    /// </summary>
    public sealed class QuickDrivePresets : IUserPresetable {
        public static readonly PresetsCategory Category = new PresetsCategory("Quick Drive (Linux)");

        private readonly QuickDriveViewModel _model;

        public QuickDrivePresets(QuickDriveViewModel model) {
            _model = model;
        }

        public bool CanBeSaved => true;
        public string PresetableKey => Category.DirectoryName;
        public PresetsCategory PresetableCategory => Category;
        public event EventHandler Changed { add { } remove { } }

        public string ExportToPresetData() {
            var m = _model;
            return new JObject {
                ["car"] = m.SelectedCar?.Id,
                ["skin"] = m.SelectedSkin?.Id,
                ["track"] = m.SelectedLayout?.IdWithLayout ?? m.SelectedTrack?.IdWithLayout,
                ["mode"] = m.Mode.ToString(),
                ["time"] = m.Time,
                ["temperature"] = m.Temperature,
                ["weather"] = m.SelectedWeather?.Id,
                ["trackState"] = m.SelectedTrackState?.Name,
                ["trackStateCustom"] = new JArray(m.CustomGripStart, m.CustomGripTransfer, m.CustomGripRandomness, m.CustomLapGain),
                ["penalties"] = m.Penalties,
                ["jumpStartPenalty"] = m.JumpStartPenalty.ToString(),
                ["ghostCar"] = m.GhostCar,
                ["timeMultiplier"] = m.TimeMultiplier,
                ["windSpeedMin"] = m.WindSpeedMin,
                ["windSpeedMax"] = m.WindSpeedMax,
                ["windDirection"] = m.WindDirection,
                ["windRandomDirection"] = m.WindRandomDirection,
                ["randomWeather"] = m.RandomWeather,
                ["useSpecificDate"] = m.UseSpecificDate,
                ["specificDate"] = m.SpecificDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ["practiceDuration"] = m.PracticeDuration,
                ["qualificationDuration"] = m.QualificationDuration,
                ["dragMatches"] = m.DragMatches,
                ["driftStartType"] = m.DriftStartType?.Id,
                ["opponents"] = m.Opponents,
                ["opponentsSource"] = m.OpponentsSource.ToString(),
                ["opponentsFilter"] = m.OpponentsFilter,
                ["gridType"] = m.SelectedGridType?.Id,
                ["grid"] = m.Grid.Export(),
                ["candidates"] = m.CandidatesString,
                ["aiLevel"] = m.AiLevel,
                ["aiLevelMin"] = m.AiLevelMin,
                ["aiLevelReverse"] = m.AiLevelReverse,
                ["aiLevelPowerRatio"] = m.AiLevelPowerRatio,
                ["aiLevelRandom"] = m.AiLevelRandom,
                ["aiAggression"] = m.AiAggression,
                ["aiLevelRange"] = m.AiLevelRange,
                ["aiAggressionMin"] = m.AiAggressionMin,
                ["aiAggressionRange"] = m.AiAggressionRange,
                ["aiAggressionReverse"] = m.AiAggressionReverse,
                ["aiAggressionRandom"] = m.AiAggressionRandom,
                ["laps"] = m.Laps,
                ["startingPosition"] = m.StartingPosition,
                ["assists"] = m.Assists.Export()
            }.ToString(Formatting.Indented);
        }

        /// <summary>
        /// Takes in a Quick Drive preset in CM’s Windows format (QuickDrive.SaveableData: shared presets, “Quick Drive”
        /// folder): the car, track, mode, conditions and assists. Mode-specific details (ModeData, as CM’s mode pages
        /// keep them) aren’t read; the current values for those stay.
        /// </summary>
        public void ImportFromCmPreset(string data) {
            var j = JObject.Parse(data);
            var m = _model;
            var car = CarsManager.Instance.GetById((string)j["CarId"] ?? "");
            if (car != null) m.SelectedCar = car;
            var track = (string)j["TrackId"];
            if (track != null) {
                var main = TracksManager.Instance.GetById(track.Split('/')[0]);
                if (main != null) {
                    m.SelectedTrack = main;
                    var layout = m.Layouts?.FirstOrDefault(x => x.IdWithLayout == track);
                    if (layout != null) m.SelectedLayout = layout;
                }
            }
            var mode = ((string)j["Mode"])?.Split('/').LastOrDefault()?.Replace("QuickDrive_", "").Replace(".xaml", "");
            if (mode != null && Enum.TryParse<QuickDriveMode>(mode, true, out var parsedMode)) m.Mode = parsedMode;
            if (j["Time"] != null) m.Time = (int)j["Time"];
            if (j["Temperature"] != null) m.Temperature = (double)j["Temperature"];
            if (j["TimeMultipler"] != null) m.TimeMultiplier = Math.Max((double)j["TimeMultipler"], 1d);
            if (j["wsf"] != null) m.WindSpeedMin = (double)j["wsf"];
            if (j["wst"] != null) m.WindSpeedMax = (double)j["wst"];
            if (j["wd"] != null) m.WindDirection = (double)j["wd"];
            if (j["rwd"] != null) m.WindRandomDirection = (bool)j["rwd"];
            var weatherId = (string)j["WeatherId"];
            var weather = weatherId == null ? null : m.Weathers.FirstOrDefault(x => x.Id == weatherId);
            if (weather != null) {
                m.RandomWeather = false;
                m.SelectedWeather = weather;
            }
            if ((bool?)j["udt"] == true && j["dtv"]?.Type == JTokenType.Date) {
                m.UseSpecificDate = true;
                m.SpecificDate = (DateTime)j["dtv"];
            } else if (j["udt"] != null) {
                m.UseSpecificDate = false;
            }
            var assists = (string)j["AssistsData"];
            if (!string.IsNullOrEmpty(assists)) m.Assists.Import(assists);
        }

        public void ImportFromPresetData(string data) {
            var j = JObject.Parse(data);
            var m = _model;
            T Get<T>(string key, T fallback) {
                var token = j[key];
                if (token == null || token.Type == JTokenType.Null) return fallback;
                try {
                    return token.ToObject<T>();
                } catch (Exception) {
                    return fallback;
                }
            }
            TEnum GetEnum<TEnum>(string key, TEnum fallback) where TEnum : struct
                    => Enum.TryParse<TEnum>(Get<string>(key, null), out var value) ? value : fallback;

            var car = CarsManager.Instance.GetById(Get<string>("car", null) ?? "");
            if (car != null) {
                m.SelectedCar = car;
                var skin = Get<string>("skin", null);
                var skinObject = m.Skins?.FirstOrDefault(x => x.Id == skin);
                if (skinObject != null) m.SelectedSkin = skinObject;
            }
            var track = Get<string>("track", null);
            if (track != null) {
                var main = TracksManager.Instance.GetById(track.Split('/')[0]);
                if (main != null) {
                    m.SelectedTrack = main;
                    var layout = m.Layouts?.FirstOrDefault(x => x.IdWithLayout == track);
                    if (layout != null) m.SelectedLayout = layout;
                }
            }
            m.Mode = GetEnum("mode", m.Mode);
            m.Time = Get("time", m.Time);
            m.Temperature = Get("temperature", m.Temperature);
            var weather = m.Weathers.FirstOrDefault(x => x.Id == Get<string>("weather", null));
            if (weather != null) m.SelectedWeather = weather;
            if (j["trackStateCustom"] is JArray custom && custom.Count == 4) {
                m.CustomGripStart = (double)custom[0];
                m.CustomGripTransfer = (double)custom[1];
                m.CustomGripRandomness = (double)custom[2];
                m.CustomLapGain = (double)custom[3];
            }
            var state = m.TrackStates.FirstOrDefault(x => x.Name == Get<string>("trackState", null));
            if (state != null) m.SelectedTrackState = state;
            m.Penalties = Get("penalties", m.Penalties);
            m.JumpStartPenalty = GetEnum("jumpStartPenalty", m.JumpStartPenalty);
            m.GhostCar = Get("ghostCar", m.GhostCar);
            m.TimeMultiplier = Get("timeMultiplier", 1d);
            m.WindSpeedMax = Get("windSpeedMax", 0d);
            m.WindSpeedMin = Get("windSpeedMin", 0d);
            m.WindDirection = Get("windDirection", 0d);
            m.WindRandomDirection = Get("windRandomDirection", false);
            m.RandomWeather = Get("randomWeather", false);
            m.UseSpecificDate = Get("useSpecificDate", false);
            if (DateTime.TryParseExact(Get<string>("specificDate", null), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var date)) m.SpecificDate = date;
            m.PracticeDuration = Get("practiceDuration", m.PracticeDuration);
            m.QualificationDuration = Get("qualificationDuration", m.QualificationDuration);
            m.DragMatches = Get("dragMatches", m.DragMatches);
            var drift = m.DriftStartTypes.FirstOrDefault(x => x.Id == Get<string>("driftStartType", null));
            if (drift != null) m.DriftStartType = drift;
            m.OpponentsSource = GetEnum("opponentsSource", m.OpponentsSource);
            m.OpponentsFilter = Get("opponentsFilter", m.OpponentsFilter);
            var gridType = Get("gridType", (string)null);
            if (gridType != null) m.SelectedGridType = m.GridTypes.FirstOrDefault(x => x.Id == gridType) ?? m.SelectedGridType;
            if (j["grid"] != null) m.Grid.Import((string)j["grid"]);
            m.Opponents = Get("opponents", m.Opponents);
            if (j["candidates"] != null) m.CandidatesString = Get("candidates", "");
            m.AiLevel = Get("aiLevel", m.AiLevel);
            m.AiLevelMin = Get("aiLevelMin", m.AiLevel);
            m.AiLevelRange = Get("aiLevelRange", j["aiLevelMin"] != null); // older presets: a fixed strength
            m.AiLevelReverse = Get("aiLevelReverse", false);
            m.AiLevelPowerRatio = Get("aiLevelPowerRatio", false);
            m.AiLevelRandom = Get("aiLevelRandom", 0.1);
            m.AiAggression = Get("aiAggression", m.AiAggression);
            m.AiAggressionMin = Get("aiAggressionMin", m.AiAggression);
            m.AiAggressionRange = Get("aiAggressionRange", false);
            m.AiAggressionReverse = Get("aiAggressionReverse", false);
            m.AiAggressionRandom = Get("aiAggressionRandom", 0.1);
            m.Laps = Get("laps", m.Laps);
            m.StartingPosition = Get("startingPosition", m.StartingPosition);
            m.Assists.Import(Get<string>("assists", null));
        }
    }
}
