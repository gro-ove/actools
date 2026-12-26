using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Managers;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// “Refresh”: compares AC’s content folders with the lists and adds or removes what changed, without a restart.
    /// Usually CM’s watchers notice changes by themselves; this is for when they don’t (network or fuse drives, too many
    /// folders for the system’s watch limit, something copied in very slowly).
    /// </summary>
    public static class ContentRefresh {
        private static Task<string> _running;

        /// <returns>What changed, for a notification.</returns>
        public static Task<string> RunAsync() {
            return _running?.IsCompleted == false ? _running : _running = RunInnerAsync();
        }

        private static async Task<string> RunInnerAsync() {
            var changes = new List<string>();
            var errors = new List<string>();

            async Task Sync(string name, Func<Task<Tuple<int, int>>> action) {
                try {
                    var result = await action();
                    if (result.Item1 > 0) changes.Add($"{name}: {result.Item1} added");
                    if (result.Item2 > 0) changes.Add($"{name}: {result.Item2} removed");
                } catch (Exception e) {
                    Logging.Error($"{name}: {e}");
                    errors.Add(name.ToLowerInvariant());
                }
            }

            await Sync("Cars", CarsManager.Instance.SyncWithDiskAsync);
            await Sync("Tracks", TracksManager.Instance.SyncWithDiskAsync);
            await Sync("Showrooms", ShowroomsManager.Instance.SyncWithDiskAsync);
            await Sync("Weather", WeatherManager.Instance.SyncWithDiskAsync);
            await Sync("Replays", ReplaysManager.Instance.SyncWithDiskAsync);
            await Sync("Python apps", PythonAppsManager.Instance.SyncWithDiskAsync);
            await Sync("Lua apps", LuaAppsManager.Instance.SyncWithDiskAsync);
            await Sync("Filters", PpFiltersManager.Instance.SyncWithDiskAsync);
            await Sync("Fonts", FontsManager.Instance.SyncWithDiskAsync);
            await Sync("Driver models", DriverModelsManager.Instance.SyncWithDiskAsync);

            // Skins of the cars whose skins were already read; the others are read from disk when first needed.
            await Sync("Skins", async () => {
                int added = 0, removed = 0;
                foreach (var car in CarsManager.Instance.Loaded.Where(x => x.SkinsManager.IsScanned).ToList()) {
                    var result = await car.SkinsManager.SyncWithDiskAsync();
                    added += result.Item1;
                    removed += result.Item2;
                }
                return Tuple.Create(added, removed);
            });

            var message = changes.Count > 0 ? string.Join("\n", changes) : "Nothing new found";
            return errors.Count > 0 ? message + "\nCouldn’t check: " + string.Join(", ", errors) : message;
        }
    }
}
