using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcManager.Tools.Platform;
using AcTools;
using AcTools.Platform;
using FirstFloor.ModernUI.Helpers;

namespace AcToolsCli {
    /// <summary>
    /// Starts Content Manager’s own content managers (the same code the app uses) and loads every car and track, to
    /// check that the shared AcManager.Tools code works on Linux. Settings and caches stay in memory.
    /// </summary>
    internal static class ContentLoader {
        /// <summary>
        /// Clones, renames (changes the ID of) or deletes (to the trash) a car with CM’s own code, as the app’s list menus do.
        /// Only with ACTOOLS_AC_ROOT set, so it can’t touch the real AC folder by accident.
        /// </summary>
        public static async Task<int> CarActionAsync(string action, string carId, string newId) {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                Console.Error.WriteLine("Set ACTOOLS_AC_ROOT to a test AC folder first");
                return 2;
            }
            LinuxBootstrap.Initialize(Path.Combine(Path.GetTempPath(), "actools-cli-data"), false);
            AcManager.Tools.Helpers.SettingsHolder.Content.DeleteConfirmation = false;
            await CarsManager.Instance.EnsureLoadedAsync();
            var car = CarsManager.Instance.GetById(carId);
            if (car == null) {
                Console.Error.WriteLine($"No car {carId}");
                return 2;
            }
            bool ok;
            switch (action) {
                case "clone": ok = await car.CloneAsync(newId); break;
                case "rename": ok = await car.RenameAsync(newId); break;
                case "delete":
                    ok = await car.DeleteAsync() && !Directory.Exists(car.Location);
                    if (!ok) Console.Error.WriteLine("The folder is still there: its file system has no trash (tmpfs, for example)");
                    break;
                default: Console.Error.WriteLine("Action: clone, rename or delete"); return 2;
            }
            await Task.Delay(1500);
            Console.WriteLine($"{action}: {(ok ? "done" : "failed")}; cars now: "
                    + string.Join(", ", CarsManager.Instance.Loaded.Select(x => x.Id).OrderBy(x => x)));
            return ok ? 0 : 1;
        }

        /// <summary>Watches a car for changes made on disk (CM’s content watcher), printing what CM sees.</summary>
        public static async Task<int> WatchAsync(string carId, int seconds) {
            var dataDirectory = Path.Combine(Path.GetTempPath(), "actools-cli-data");
            LinuxBootstrap.Initialize(dataDirectory, false);
            await CarsManager.Instance.EnsureLoadedAsync();
            var car = CarsManager.Instance.GetById(carId);
            if (car == null) {
                // Not there yet: wait for it to be added while running (as when a mod is installed by hand).
                Console.WriteLine($"No car {carId}, waiting for it for {seconds} s");
                for (var i = 0; i < seconds * 5; i++) {
                    await Task.Delay(200);
                    car = CarsManager.Instance.GetWrapperById(carId)?.Value as CarObject;
                    if (car == null || car.HasErrors && i < seconds * 5 - 1) continue;
                    Console.WriteLine($"Appeared: “{car.DisplayName}”");
                    return 0;
                }
                Console.Error.WriteLine($"Car {carId} hasn’t appeared");
                return 2;
            }
            Console.WriteLine($"Watching {car.Location} (“{car.DisplayName}”, {car.Errors.Count} errors) for {seconds} s");
            car.PropertyChanged += (s, e) => {
                if (e.PropertyName == "DisplayName" || e.PropertyName == "HasErrors") {
                    Console.WriteLine($"  {DateTime.Now:T} {e.PropertyName}: “{car.DisplayName}”, {car.Errors.Count} errors");
                }
            };
            // The same kind of watcher CM sets up, without CM’s handling, to tell the two apart.
            using (var raw = new FileSystemWatcher(Path.GetDirectoryName(car.Location)) {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName,
                IncludeSubdirectories = true, EnableRaisingEvents = true
            }) {
                raw.Changed += (s, e) => Console.WriteLine($"  {DateTime.Now:T} raw watcher: {e.ChangeType} {e.FullPath}");
                // ACTOOLS_WATCH_SYNTHETIC=1: renames the car in its ui_car.json and hands CM the change directly (for a test AC folder).
                if (Environment.GetEnvironmentVariable("ACTOOLS_WATCH_SYNTHETIC") == "1" && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                    await Task.Delay(3000);
                    var file = car.JsonFilename;
                    var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file));
                    json["name"] = "Synthetic " + DateTime.Now.ToString("HHmmss");
                    File.WriteAllText(file, json.ToString());
                    Console.WriteLine($"  wrote name {json["name"]}; synthetic Changed for {file}");
                    ((AcManager.Tools.Managers.InnerHelpers.IDirectoryListener)CarsManager.Instance).FileOrDirectoryChanged(null,
                            new FileSystemEventArgs(WatcherChangeTypes.Changed, Path.GetDirectoryName(file), Path.GetFileName(file)));
                }
                await Task.Delay(TimeSpan.FromSeconds(seconds));
            }
            var now = CarsManager.Instance.GetById(carId);
            Console.WriteLine($"After: “{now?.DisplayName}”, {now?.Errors.Count} errors{(now != car ? " (reloaded as a new object)" : "")}");
            return 0;
        }

        public static async Task<int> RunAsync(bool verbose) {
            var env = ProtonEnvironment.Instance;
            if (env.AcRoot == null) {
                Console.Error.WriteLine("AC not found");
                return 2;
            }

            var dataDirectory = Path.Combine(Path.GetTempPath(), $"actools-cli-{Environment.UserName}");
            var stopwatch = Stopwatch.StartNew();
            LinuxBootstrap.Initialize(dataDirectory, false);
            await CarsManager.Instance.EnsureLoadedAsync();
            var carsTime = stopwatch.Elapsed;
            await TracksManager.Instance.EnsureLoadedAsync();
            var tracksTime = stopwatch.Elapsed - carsTime;

            var cars = CarsManager.Instance.Loaded.ToList();
            var tracks = TracksManager.Instance.Loaded.ToList();

            Console.WriteLine($"Cars: {cars.Count} loaded in {carsTime.TotalSeconds:F1} s, {cars.Count(x => x.HasErrors)} with errors, "
                    + $"{cars.Count(x => !x.Enabled)} disabled");
            Console.WriteLine($"Tracks: {tracks.Count} loaded in {tracksTime.TotalSeconds:F1} s ({tracks.Sum(x => x.MultiLayouts?.Count ?? 1)} layouts), "
                    + $"{tracks.Count(x => x.HasErrors)} with errors");
            Console.WriteLine($"Brands: {cars.Select(x => x.Brand).Where(x => x != null).Distinct().Count()}, "
                    + $"countries: {tracks.Select(x => x.Country).Where(x => x != null).Distinct().Count()}");

            var sampleCar = cars.FirstOrDefault(x => x.Id == "ks_mazda_mx5_cup") ?? cars.FirstOrDefault();
            if (sampleCar != null) {
                await sampleCar.SkinsManager.EnsureLoadedAsync();
                Console.WriteLine($"\nSample car: {sampleCar.DisplayName} ({sampleCar.Id})");
                Console.WriteLine($"  Brand: {sampleCar.Brand}, year: {sampleCar.Year}, country: {sampleCar.Country}");
                Console.WriteLine($"  Power: {sampleCar.SpecsBhp}, weight: {sampleCar.SpecsWeight}");
                Console.WriteLine($"  Skins: {sampleCar.SkinsManager.Loaded.Count()}, steer lock: {sampleCar.SteerLock}°");
            }

            var sampleTrack = tracks.FirstOrDefault(x => x.Id == "magione") ?? tracks.FirstOrDefault();
            if (sampleTrack != null) {
                Console.WriteLine($"\nSample track: {sampleTrack.DisplayName} ({sampleTrack.Id})");
                Console.WriteLine($"  City: {sampleTrack.City}, country: {sampleTrack.Country}, length: {sampleTrack.SpecsLength}");
            }

            var broken = cars.Where(x => x.HasErrors).Cast<AcManager.Tools.AcObjectsNew.AcCommonObject>()
                             .Concat(tracks.Where(x => x.HasErrors)).ToList();
            if (broken.Count > 0) {
                Console.WriteLine($"\nContent with errors ({broken.Count}):");
                foreach (var item in broken.Take(verbose ? int.MaxValue : 10)) {
                    Console.WriteLine($"  {item.Id}: {string.Join("; ", item.Errors.Select(x => x.Message))}");
                }
                if (!verbose && broken.Count > 10) Console.WriteLine("  … (--verbose for all)");
            }

            Console.WriteLine($"\nLog: {LinuxBootstrap.LogFilename}");
            // AC’s own settings, as the launcher reads them before a race.
            var video = AcManager.Tools.Helpers.AcSettings.AcSettingsHolder.Video;
            Console.WriteLine($"Video: {video.Resolution?.DisplayName}, camera {video.CameraMode?.Id ?? "(none)"}, "
                    + $"{video.Resolutions.Length - 1} display modes");
            // Remembered layout storage must accept writes.
            var layoutTrack = tracks.FirstOrDefault(x => x.MultiLayouts?.Count > 1);
            if (layoutTrack != null) {
                layoutTrack.SelectedLayout = layoutTrack.MultiLayouts[1];
                Console.WriteLine($"Layout memory: {layoutTrack.DisplayName} → {layoutTrack.SelectedLayout.LayoutName}");
            }
            return 0;
        }
    }
}
