using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcTools;
using AcTools.Platform;
using AcTools.Processes;
using AcTools.Utils;

namespace AcToolsCli {
    internal static class Program {
        private static void Usage() {
            Console.WriteLine(@"actools-cli: test tool for the Linux port of Content Manager

  info                         Show detected Steam, AC, prefix and Proton paths
  cars | tracks                List installed cars or tracks
  load [--verbose]             Load all cars and tracks with Content Manager’s own managers (data isn’t saved)
  update-data                  Download Content Manager’s data pack into a temporary data folder (network test)
  controllers [seconds]        List game controllers and show their axes and buttons (CM’s own device code)
  controls                     Load AC’s controls.ini with CM’s ControlsSettings and show which devices and inputs match
  scan <archive or folder>     Show what Content Manager would install from a source (nothing is installed)
  install <archive or folder>  Install everything found in a source into the AC folder (set ACTOOLS_AC_ROOT to test safely)
  pack <car id> <file.zip>     Pack a car the way CM's “Pack” batch action does (only reads the car)
  watch <car id> [seconds]     Print what CM notices when a car’s files change on disk
  car <clone|rename|delete> <id> [new id]   CM’s clone, change ID and trash (needs ACTOOLS_AC_ROOT)
  proton-command [exe]         Print how an AC program (acs.exe, acShowroom.exe…) is started through Proton (runs nothing)
  image <file> [width]         Decode an image the way the app does (DDS/TGA go through Magick.NET)
  drive <car> <track> [layout] Start a practice session through Proton and print the result
        [--skin <id>] [--log]  (--log sets PROTON_LOG=1, written to ~/steam-244210.log)");
        }

        private static async Task<int> Main(string[] args) {
            AcToolsLogging.Logger = (message, member, file, line) => Console.Error.WriteLine($"[actools] {message}");
            AcToolsLogging.NonFatalErrorHandler = (message, commentary, ex, isTimeout) =>
                    Console.Error.WriteLine($"[actools] {message} {commentary} {ex}");

            if (args.Length == 0) {
                Usage();
                return 1;
            }

            var env = ProtonEnvironment.Instance;
            switch (args[0]) {
                case "proton-command": {
                    // Prints how one of AC’s programs would be started through Proton; nothing is run.
                    var info = new ProtonStarter(env).CreateStartInfo(args.Length > 1 ? args[1] : "acs.exe");
                    Console.WriteLine($"cd {info.WorkingDirectory}");
                    foreach (var key in info.Environment.Keys.Where(x => x.StartsWith("STEAM") || x.StartsWith("Steam") || x == "WINEDLLOVERRIDES"
                            || x.StartsWith("PROTON")).OrderBy(x => x)) {
                        Console.WriteLine($"{key}={info.Environment[key]}");
                    }
                    Console.WriteLine(string.Join(" ", new[] { info.FileName }.Concat(info.ArgumentList).Select(x => x.Contains(' ') ? $"\"{x}\"" : x)));
                    return 0;
                }

                case "info":
                    Console.WriteLine(env);
                    Console.WriteLine($"race.ini: {AcPaths.GetRaceIniFilename()}");
                    Console.WriteLine($"AC root check: {(env.AcRoot != null && AcPaths.IsAcRoot(env.AcRoot) ? "ok" : "failed")}");
                    Console.WriteLine("Proton builds: " + string.Join(", ", env.FindProtonBuilds().Keys.OrderBy(x => x)));
                    return 0;

                case "cars":
                case "tracks":
                    if (env.AcRoot == null) return Fail("AC not found");
                    foreach (var dir in Directory.GetDirectories(Path.Combine(env.AcRoot, "content", args[0])).OrderBy(x => x)) {
                        Console.WriteLine(Path.GetFileName(dir));
                    }
                    return 0;

                case "drive":
                    return await Drive(args.Skip(1).ToArray());

                case "update-data": {
                    var dataDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"actools-cli-{Environment.UserName}");
                    AcManager.Tools.Platform.LinuxBootstrap.Initialize(dataDirectory, false);
                    AcManager.Tools.Data.DataUpdater.Initialize();
                    await AcManager.Tools.Data.DataUpdater.Instance.CheckAndUpdateIfNeeded();
                    var u = AcManager.Tools.Data.DataUpdater.Instance;
                    Console.WriteLine($"Installed: {u.InstalledVersion ?? "none"}{(u.LatestError != null ? ", error: " + u.LatestError : "")}");
                    var data = AcManager.Tools.Data.DataProvider.Instance;
                    Console.WriteLine($"Countries: {data.Countries.Count}, nationalities with names: {data.NationalitiesAndNames.Count}, "
                            + $"Kunos DLCs: {data.DlcInformations.Count}, showroom previews: {data.ShowroomsPreviews.Count}");
                    return 0;
                }

                case "controllers": {
                    foreach (var line in AcManager.Tools.Platform.EvdevJoystickProvider.Describe()) Console.WriteLine(line);
                    var seconds = args.Length > 1 && int.TryParse(args[1], out var sec) ? sec : 0;
                    var provider = new AcManager.Tools.Platform.EvdevJoystickProvider();
                    SlimDX.DirectInput.DirectInput.Provider = provider;
                    using var input = new SlimDX.DirectInput.DirectInput();
                    var devices = input.GetDevices(SlimDX.DirectInput.DeviceClass.GameController, SlimDX.DirectInput.DeviceEnumerationFlags.AttachedOnly);
                    var joysticks = devices.Select(x => new SlimDX.DirectInput.Joystick(input, x.InstanceGuid)).ToList();
                    var end = DateTime.Now.AddSeconds(seconds);
                    do {
                        foreach (var j in joysticks) {
                            j.Poll();
                            var st = j.GetCurrentState();
                            var pressed = st.Buttons.Select((b, i) => b ? i.ToString() : null).Where(x => x != null);
                            Console.WriteLine($"{j.Information.ProductName}: X={st.X} Y={st.Y} Z={st.Z} Rx={st.RotationX} Ry={st.RotationY} Rz={st.RotationZ} "
                                    + $"S0={st.Sliders[0]} S1={st.Sliders[1]} POV={st.PointOfViewControllers[0]} buttons=[{string.Join(",", pressed)}]");
                        }
                        if (DateTime.Now < end) await Task.Delay(500);
                    } while (DateTime.Now < end);
                    joysticks.ForEach(x => x.Dispose());
                    return 0;
                }

                case "controls": {
                    var dataDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"actools-cli-{Environment.UserName}");
                    AcManager.Tools.Platform.LinuxBootstrap.Initialize(dataDirectory, false);
                    var controls = AcManager.Tools.Helpers.AcSettings.AcSettingsHolder.Controls;
                    controls.Used++;
                    for (var i = 0; i < 50 && controls.Devices.Count == 0; i++) await Task.Delay(100);
                    Console.WriteLine($"Input method: {controls.InputMethod?.DisplayName}");
                    foreach (var d in controls.Devices) {
                        Console.WriteLine($"Device {d.Index}: {d.DisplayName} (product {d.ProductId}), axes [{string.Join(", ", d.VisibleAxis.Select(x => x.Id))}], "
                                + $"{d.VisibleButtons.Count} buttons");
                    }
                    foreach (var entry in new[] { controls.SteerAxleEntry }.Concat(controls.WheelAxleEntries)) {
                        Console.WriteLine($"  {entry.DisplayName}: {(entry.Input == null ? "not set" : $"{entry.Input.Device.DisplayName}, axis {entry.Input.Id}")}");
                    }
                    foreach (var entry in controls.WheelGearsButtonEntries) {
                        var b = entry.WheelButton.Input;
                        Console.WriteLine($"  {entry.WheelButton.DisplayName}: {(b == null ? "not set" : $"{b.Device.DisplayName}, {b.DisplayName}")}"
                                + $", key {entry.KeyboardButton.Input?.DisplayName ?? "not set"}");
                    }
                    var keys = controls.WheelButtonEntries.Select(x => x.KeyboardButton).Where(x => x != null).ToList();
                    Console.WriteLine($"Keyboard bindings: {keys.Count(x => x.Input != null)} of {keys.Count} set");
                    controls.Used--;
                    return 0;
                }

                case "scan":
                case "install": {
                    if (args.Length < 2) return Fail($"Usage: {args[0]} <archive or folder>");
                    var doInstall = args[0] == "install";
                    var dataDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"actools-cli-{Environment.UserName}");
                    AcManager.Tools.Platform.LinuxBootstrap.Initialize(dataDirectory, false);
                    await AcManager.Tools.Managers.CarsManager.Instance.EnsureLoadedAsync();
                    await AcManager.Tools.Managers.TracksManager.Instance.EnsureLoadedAsync();
                    var manager = AcManager.Tools.ContentInstallation.ContentInstallationManager.Instance;
                    var run = manager.InstallAsync(System.IO.Path.GetFullPath(args[1]), AcManager.Tools.ContentInstallation.AddInstallMode.ForceNewTask,
                            AcManager.Tools.ContentInstallation.ContentInstallationParams.DefaultWithoutExecutables);
                    var entry = manager.DownloadList.Last();
                    for (var i = 0; i < 600 && !entry.WaitingForConfirmation && !run.IsCompleted; i++) await Task.Delay(100);
                    Console.WriteLine($"State: {entry.State}{(entry.FailedMessage != null ? ", " + entry.FailedMessage : "")}");
                    foreach (var found in entry.Entries ?? new AcManager.Tools.ContentInstallation.Entries.ContentEntryBase[0]) {
                        Console.WriteLine($"  {found.GenericModTypeName}: {found.DisplayName} (id {found.DisplayId}, {(found.IsNew ? "new" : "update")}, path {found.DisplayPath})");
                    }
                    if (!doInstall || !entry.WaitingForConfirmation) {
                        entry.CancelCommand.Execute();
                        return 0;
                    }

                    Console.WriteLine($"Installing into {AcManager.Tools.Managers.AcRootDirectory.Instance.Value}…");
                    entry.ConfirmCommand.Execute();
                    var installed = await run;
                    Console.WriteLine($"Result: {(installed ? "installed" : "not installed")}{(entry.FailedMessage != null ? ", " + entry.FailedMessage : "")}");
                    return installed ? 0 : 1;
                }

                case "pack": {
                    if (args.Length < 3) return Fail("Usage: pack <car id> <file.zip>");
                    var dataDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"actools-cli-{Environment.UserName}");
                    AcManager.Tools.Platform.LinuxBootstrap.Initialize(dataDirectory, false);
                    await AcManager.Tools.Managers.CarsManager.Instance.EnsureLoadedAsync();
                    var car = AcManager.Tools.Managers.CarsManager.Instance.GetById(args[1]);
                    if (car == null) return Fail($"Car {args[1]} not found");
                    using (var output = System.IO.File.Create(args[2])) {
                        AcManager.Tools.AcObjectsNew.AcCommonObject.Pack(new[] { car }, output,
                                new AcManager.Tools.Objects.CarObject.CarPackerParams { PackData = true, IncludeTemplates = true },
                                new Progress<string>(x => { }), default);
                    }
                    Console.WriteLine($"Packed {car.DisplayName} into {args[2]} ({new System.IO.FileInfo(args[2]).Length / 1024} KB)");
                    return 0;
                }

                case "image": {
                    if (args.Length < 2) return Fail("Usage: image <file> [width]");
                    var width = args.Length > 2 && int.TryParse(args[2], out var w) ? w : -1;
                    var image = FirstFloor.ModernUI.Windows.Controls.BetterImage.LoadBitmapSourceFromFilename(args[1], width);
                    if (image.ImageSource == null) return Fail($"Can’t decode {args[1]}");
                    Console.WriteLine($"{System.IO.Path.GetFileName(args[1])}: {image.Width}×{image.Height}{(image.Downsized ? " (downsized)" : "")}, "
                            + image.ImageSource.GetType().Name);
                    return 0;
                }

                case "watch":
                    if (args.Length < 2) return Fail("Usage: watch <car id> [seconds]");
                    return await ContentLoader.WatchAsync(args[1], args.Length > 2 && int.TryParse(args[2], out var watchSeconds) ? watchSeconds : 10);

                case "car":
                    if (args.Length < 3) return Fail("Usage: car <clone|rename|delete> <car id> [new id]");
                    return await ContentLoader.CarActionAsync(args[1], args[2], args.Length > 3 ? args[3] : null);

                case "load":
                    return await ContentLoader.RunAsync(args.Contains("--verbose"));

                default:
                    Usage();
                    return 1;
            }
        }

        private static int Fail(string message) {
            Console.Error.WriteLine(message);
            return 2;
        }

        private static async Task<int> Drive(string[] args) {
            string Option(string name) {
                var i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }

            var positional = args.Where((x, i) => !x.StartsWith("--") && (i == 0 || args[i - 1] != "--skin")).ToArray();
            if (positional.Length < 2) return Fail("Usage: drive <car> <track> [layout]");

            var starter = new ProtonStarter { ProtonLog = args.Contains("--log") };
            Console.WriteLine($"Starting {positional[0]} at {positional[1]} via {ProtonEnvironment.Instance.ProtonScript}");

            var properties = new Game.StartProperties(new Game.BasicProperties {
                CarId = positional[0],
                CarSkinId = Option("--skin"),
                TrackId = positional[1],
                TrackConfigurationId = positional.Length > 2 ? positional[2] : null,
                DriverName = Environment.UserName,
            }, null, new Game.ConditionProperties {
                AmbientTemperature = 22,
                RoadTemperature = 28,
                SunAngle = 16,
                TimeMultiplier = 1,
                WeatherName = "3_clear",
            }, Game.GetDefaultTrackPropertiesPreset().Properties, new Game.PracticeProperties());

            var progress = new Progress<Game.ProgressState>(s => Console.WriteLine($"  {s}"));
            var result = await Game.StartAsync(starter, properties, progress, CancellationToken.None);
            if (result == null) {
                Console.WriteLine("No result (game didn’t start, or quit without a session result).");
                return 3;
            }

            Console.WriteLine($"Result: {result}");
            foreach (var session in result.Sessions ?? Array.Empty<Game.ResultSession>()) {
                var best = session.BestLaps?.FirstOrDefault();
                Console.WriteLine($"  {session.Name}: {(best == null ? "no laps" : best.Time.ToString(@"m\:ss\.fff"))}");
            }
            return 0;
        }
    }
}
