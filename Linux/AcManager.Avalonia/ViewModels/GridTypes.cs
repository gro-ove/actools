using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Miscellaneous;
using AcManager.Tools.Objects;
using AcTools.Utils;
using FirstFloor.ModernUI.Helpers;
using MoonSharp.Interpreter;
using Newtonsoft.Json.Linq;
using StringBasedFilter;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// CM’s extra random grid modes (Data/Grid Types/*.json from CM’s data pack, or the user’s own): a car filter and/or
    /// a Lua script picking cars like the player’s, run with CM’s own Lua environment (LuaHelper), as in CM’s race grid.
    /// </summary>
    public sealed class GridType {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }
        public string Filter { get; set; }
        public string Script { get; set; }
        public bool AffectedByCar { get; set; } = true;
        public bool AffectedByTrack { get; set; }

        public string DisplayName => Group == null ? Name : $"{Group} / {Name}";

        public override string ToString() => DisplayName;

        private static List<GridType> _cache;

        /// <summary>All modes from CM’s Grid Types files (comments and multi-line strings allowed, as CM reads them).</summary>
        public static IReadOnlyList<GridType> Load(bool reload = false) {
            if (_cache != null && !reload) return _cache;
            var result = new List<GridType>();
            try {
                foreach (var entry in FilesStorage.Instance.GetContentFiles(ContentCategory.GridTypes)) {
                    try {
                        var space = entry.Name == "GridTypes" ? null : entry.Name;
                        var array = JArray.Parse(FileUtils.ReadAllText(entry.Filename), new JsonLoadSettings {
                            CommentHandling = CommentHandling.Ignore
                        });
                        foreach (var item in array.OfType<JObject>()) {
                            var name = (string)item["name"] ?? "?";
                            result.Add(new GridType {
                                Id = (string)item["id"] ?? (space == null ? "." : IdFromName(space)) + "/" + IdFromName(name),
                                Name = name,
                                Group = space,
                                Filter = (string)item["filter"],
                                Script = (string)item["script"],
                                AffectedByCar = (bool?)item["affectedByCar"] ?? true,
                                AffectedByTrack = (bool?)item["affectedByTrack"] ?? false
                            });
                        }
                    } catch (Exception e) {
                        Logging.Warning($"Can’t read grid types from {Path.GetFileName(entry.Filename)}: {e.Message}");
                    }
                }
            } catch (Exception e) {
                Logging.Warning(e);
            }
            return _cache = result;
        }

        private static string IdFromName(string name) => Regex.Replace(name, @"[/\\]+", "_").ToLowerInvariant();

        /// <summary>The cars this mode allows, as CM’s race grid picks candidates (CandidatesGridMode).</summary>
        public List<CarObject> GetCandidates(CarObject player, TrackObjectBase track) {
            if (AffectedByCar && player == null) return new List<CarObject>();
            var cars = (IEnumerable<CarObject>)CarsManager.Instance.Enabled.ToList();
            if (!string.IsNullOrWhiteSpace(Filter)) {
                var filter = StringBasedFilter.Filter.Create(CarObjectTester.Instance, Filter);
                cars = cars.Where(filter.Test);
            }
            if (!string.IsNullOrWhiteSpace(Script)) {
                var state = LuaHelper.GetExtended() ?? throw new InformativeException("Can’t run the grid mode’s script", "Lua isn’t available.");
                if (AffectedByCar) state.Globals["selected"] = player;
                if (AffectedByTrack) state.Globals["track"] = track;
                DynValue result;
                try {
                    var script = Script.Trim();
                    result = state.DoString(script.Contains('\n') ? script : $"return function(tested)\nreturn {script}\nend");
                } catch (ScriptRuntimeException e) {
                    throw new InformativeException($"“{Name}” can’t pick cars", e.DecoratedMessage ?? e.Message);
                }
                if (result.Type == DataType.Boolean && !result.Boolean) return new List<CarObject>();
                var fn = result.Function ?? throw new InformativeException($"“{Name}” can’t pick cars", "The script returned no function.");
                cars = cars.Where(x => fn.Call(x).Boolean);
            }
            return cars.ToList();
        }
    }
}
