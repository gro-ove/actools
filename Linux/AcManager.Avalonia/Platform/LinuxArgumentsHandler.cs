using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Avalonia.ViewModels;
using AcManager.Avalonia.Views;
using AcManager.Tools.ContentInstallation;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Helpers.Loaders;
using AcManager.Tools.SemiGui;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Dialogs;
using Avalonia.Controls.Notifications;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// What Content Manager does with its command line on Linux: files and folders (archives, content folders) go
    /// to the installer, and acmanager:// links are handled the way CM’s ArgumentsHandler does for the parts the
    /// Linux port has (install, launch); other links get a note instead of failing silently.
    /// </summary>
    public static class LinuxArgumentsHandler {
        public static async Task ProcessAsync(IReadOnlyList<string> args) {
            var toInstall = new List<string>();
            foreach (var arg in args.Select(x => x.Trim()).Where(x => x.Length > 0)) {
                if (arg.StartsWith("acmanager:", StringComparison.OrdinalIgnoreCase)) {
                    await ProcessUriAsync(arg);
                } else if (File.Exists(arg) && arg.EndsWith(".acreplay", StringComparison.OrdinalIgnoreCase)) {
                    // As CM: a replay file opened with Content Manager plays in AC.
                    await StartReplayAsync(Path.GetFullPath(arg));
                } else if (File.Exists(arg) && LinuxSharedEntries.IsPresetFile(arg)) {
                    // As CM: a .cmpreset file opened with Content Manager asks whether to apply or save it.
                    await LinuxSharedEntries.ProcessFileAsync(Path.GetFullPath(arg));
                } else if (File.Exists(arg) || Directory.Exists(arg)) {
                    toInstall.Add(Path.GetFullPath(arg));
                } else if (ContentInstallationManager.IsRemoteSource(arg)) {
                    toInstall.Add(arg);
                } else if (!arg.StartsWith("-")) {
                    Logging.Warning("Unknown argument: " + arg);
                }
            }

            if (toInstall.Count > 0) {
                MainWindow.Instance?.ShowInstall();
                InstallViewModel.Add(toInstall);
            }
        }

        private static Task ProcessUriAsync(string uri) {
            CustomUriRequest request;
            try {
                request = CustomUriRequest.Parse(uri);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t process the link", e);
                return Task.CompletedTask;
            }

            switch (request.Path.ToLowerInvariant()) {
                case "launch":
                    return Task.CompletedTask;

                case "install": {
                    var urls = request.Params.GetValues("url") ?? new string[0];
                    MainWindow.Instance?.ShowInstall();
                    foreach (var url in urls) {
                        // Same parameters as CM on Windows: links from websites may install apps, and can name the car
                        // a skin is for.
                        ContentInstallationManager.Instance.InstallAsync(url, AddInstallMode.ForceNewTask, new ContentInstallationParams(true) {
                            CarId = request.Params.Get("car")
                        }).ContinueWith(t => {
                            if (t.Exception != null) NonfatalError.Notify("Can’t install content", t.Exception.InnerException ?? t.Exception);
                        });
                    }
                    return Task.CompletedTask;
                }

                case "race/online": {
                    // CM joins straight away with the given car; here the server opens in the online tab, joining
                    // stays a click (as for race/online/join).
                    var ip = request.Params.Get("ip");
                    if (string.IsNullOrWhiteSpace(ip)) {
                        NonfatalError.Notify("Can’t process the link", "IP is missing");
                        return Task.CompletedTask;
                    }
                    int.TryParse(request.Params.Get("httpPort"), out var onlinePort);
                    OnlineViewModel.Select(ip.Trim(), onlinePort > 0 ? onlinePort : (int?)null, request.Params.Get("plainPassword"));
                    MainWindow.Instance?.ShowOnline();
                    return Task.CompletedTask;
                }

                case "race/online/join": {
                    // As in CM: the server is shown with its details, joining is left to the Join button.
                    var ip = request.Params.Get("ip");
                    if (string.IsNullOrWhiteSpace(ip)) return Task.CompletedTask;
                    int.TryParse(request.Params.Get("httpPort"), out var port);
                    OnlineViewModel.Select(ip.Trim(), port > 0 ? port : (int?)null, request.Params.Get("plainPassword"));
                    MainWindow.Instance?.ShowOnline();
                    return Task.CompletedTask;
                }

                case "cup/registry": {
                    // As CM: a website offers its update registry; it’s added only after asking.
                    var url = request.Params.Get("url")?.Trim();
                    if (url == null || !(url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) {
                        NonfatalError.Notify("Can’t process the link", "Parameter url should be a link");
                        return Task.CompletedTask;
                    }
                    Logging.Write($"CUP registry link: {url}");
                    var content = AcManager.Tools.Helpers.SettingsHolder.Content;
                    if (content.CupRegistriesList.Contains(url)) {
                        MainWindow.Instance?.Notify("Nothing to import", "This CUP registry is already added", NotificationType.Information);
                    } else if (FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                            $"Do you want to add “{url}” to the list of CUP registries? Content Manager will use it to check and download latest updates for installed mods.",
                            "New CUP registry", System.Windows.MessageBoxButton.YesNo) == System.Windows.MessageBoxResult.Yes) {
                        content.CupRegistriesList = content.CupRegistriesList.Append(url).ToArray();
                        MainWindow.Instance?.Notify("New CUP registry", "New CUP registry has been added", NotificationType.Success);
                    }
                    return Task.CompletedTask;
                }

                case "csp/install":
                    return ProcessCspInstallAsync(request.Params.Get("version")?.Trim());

                case "csp/preview":
                    return ProcessCspPreviewAsync(request.Params.Get("url")?.Trim(), request.Params.Get("version")?.Trim(),
                            int.TryParse(request.Params.Get("build"), out var build) ? build : 0);

                case "shared": {
                    var go = request.Params.GetValues("go") != null;
                    return Task.WhenAll((request.Params.GetValues("id") ?? new string[0]).Select(id => LinuxSharedEntries.ProcessByIdAsync(id, go)));
                }

                case "race/quick":
                    return ProcessRaceQuickAsync(request);

                case "race/config":
                    return ProcessRaceConfigAsync(request);

                case "replay":
                    return ProcessReplayAsync(request.Params.Get("url")?.Trim(), request.Params.Get("uncompressed") == null);

                default:
                    MainWindow.Instance?.Notify("Link not supported on Linux yet",
                            $"“{request.Path}” links (shared presets, quick races…) come with later parts of the port.",
                            NotificationType.Warning);
                    return Task.CompletedTask;
            }
        }
        /// <summary>For tests (ACTOOLS_LINK_TEST): answers CM’s questions with Yes and stops before anything is installed or started.</summary>
        internal static bool DryRun;

        private static bool Ask(string text, string title) {
            if (DryRun) {
                Console.WriteLine($"[link] asked: {title}: {text}");
                return true;
            }
            return FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(text, title, System.Windows.MessageBoxButton.YesNo)
                    == System.Windows.MessageBoxResult.Yes;
        }

        // CM’s ProcessCspInstall: the version (a build number, “latest” or “recommended”) from CSP’s manifest, installed
        // the way the CSP page does, then CSP switched on.
        private static async Task ProcessCspInstallAsync(string versionString) {
            try {
                if (string.IsNullOrEmpty(versionString)) throw new Exception("Parameter version is missing");
                if (PatchUpdater.Instance == null) throw new Exception("CSP support is turned off");
                if (!Ask($"Do you want to install v{versionString} of Custom Shaders Patch?", "CSP Installation")) return;

                using (var waiting = new WaitingDialog("Installing CSP…")) {
                    var versions = await PatchVersionInfo.GetPatchManifestAsync(null, waiting.CancellationToken);
                    if (waiting.CancellationToken.IsCancellationRequested) return;

                    PatchVersionInfo info;
                    if (versionString == "latest") {
                        info = versions.MaxEntry(x => x.Build);
                    } else if (versionString == "recommended") {
                        info = versions.Where(x => x.Tags?.Contains("recommended") == true).MaxEntry(x => x.Build);
                    } else {
                        int.TryParse(versionString, out var version);
                        if (version == 0) throw new Exception($"Wrong parameter: version={versionString}, number expected");
                        info = versions.FirstOrDefault(x => x.Build == version);
                    }
                    if (info == null) throw new Exception($"Wrong parameter: version={versionString}, no such version");
                    if (DryRun) {
                        Console.WriteLine($"[link] would install CSP {info.Version} (build {info.Build})");
                        return;
                    }

                    await PatchUpdater.Instance.InstallAsync(info, waiting.CancellationToken);
                    EnableCsp();
                    MainWindow.Instance?.Notify("CSP Updated", $"CSP has been updated to v{info.Version}", NotificationType.Success);
                }
            } catch (Exception e) when (e.IsCancelled()) {
            } catch (Exception e) {
                NonfatalError.Notify("Can’t install CSP", e);
            }
        }

        // CM’s ProcessShadersPatchBuild: a preview build from CM’s file server.
        private static async Task ProcessCspPreviewAsync(string url, string version, int build) {
            try {
                if (build <= 0) throw new Exception("Invalid build ID");
                if (string.IsNullOrEmpty(version)) throw new Exception("Parameter version is missing");
                if (url == null || url.GetDomainNameFromUrl() != "files.acstuff.ru" && url.GetDomainNameFromUrl() != "files.acstuff.club") {
                    throw new Exception("This URL is not supported");
                }
                if (PatchUpdater.Instance == null) throw new Exception("CSP support is turned off");
                if (!Ask($"Do you want to install a preview build v{version} of Custom Shaders Patch?", "CSP Installation")) return;

                using (var waiting = new WaitingDialog("Installing CSP preview…")) {
                    PatchVersionInfo.RegisterPreviewBuild(build, version, url);
                    var versions = await PatchVersionInfo.GetPatchManifestAsync(null, waiting.CancellationToken);
                    if (waiting.CancellationToken.IsCancellationRequested) return;
                    var info = versions.FirstOrDefault(x => x.Version == version);
                    if (info == null) throw new Exception($"Wrong parameter: version={version}, no such version");
                    if (DryRun) {
                        Console.WriteLine($"[link] would install CSP preview {info.Version} (build {info.Build})");
                        return;
                    }

                    await PatchUpdater.Instance.InstallAsync(info, waiting.CancellationToken);
                    EnableCsp();
                    MainWindow.Instance?.Notify("CSP Updated", $"CSP has been updated to v{version}", NotificationType.Success);
                }
            } catch (Exception e) when (e.IsCancelled()) {
            } catch (Exception e) {
                NonfatalError.Notify("Can’t install CSP", e);
            }
        }

        private static void EnableCsp() {
            using (var model = AcManager.Tools.Miscellaneous.PatchSettingsModel.Create()) {
                var item = model.Configs?.FirstOrDefault(x => x.FileNameWithoutExtension == "general")?.SectionsOwn.GetByIdOrDefault("BASIC")?
                        .GetByIdOrDefault("ENABLED");
                if (item != null) item.Value = "1";
            }
        }

        // CM’s ProcessReplay: the replay (zipped, unless “uncompressed”) is downloaded through CM’s loaders and played.
        private static async Task ProcessReplayAsync(string url, bool compressed) {
            string path = null, extracted = null;
            try {
                if (string.IsNullOrEmpty(url)) throw new Exception("Parameter url is missing");
                if (DryRun) {
                    Console.WriteLine($"[link] would download replay {url} (compressed: {compressed}) and play it");
                    return;
                }

                using (var waiting = new WaitingDialog("Loading…")) {
                    path = await FlexibleLoader.LoadAsyncTo(new FlexibleLoader.LoaderParams(url), (u, information) =>
                            new FlexibleLoaderDestination(Path.Combine(SettingsHolder.Content.TemporaryFilesLocationValue,
                                    "replay" + (compressed ? ".zip" : ".acreplay")), true), null, information => {
                                if (information.FileName != null) waiting.Title = $"Loading {information.FileName}…";
                            }, null, waiting, waiting.CancellationToken);
                }
                if (path == null || !File.Exists(path)) return;

                if (!compressed) {
                    await StartReplayAsync(path);
                    return;
                }

                extracted = FileUtils.GetTempFileName(Path.GetTempPath(), ".acreplay");
                using (var archive = SharpCompress.Archives.Zip.ZipArchive.Open(path)) {
                    var entry = archive.Entries.FirstOrDefault(x => !x.IsDirectory && !string.Equals(x.Key, "ReadMe.txt", StringComparison.OrdinalIgnoreCase));
                    if (entry == null) throw new Exception("No replay in the archive");
                    using (var stream = entry.OpenEntryStream())
                    using (var output = new FileStream(extracted, FileMode.CreateNew)) {
                        await stream.CopyToAsync(output);
                    }
                }
                await StartReplayAsync(extracted);
            } catch (Exception e) when (e.IsCancelled()) {
            } catch (Exception e) {
                NonfatalError.Notify("Can’t load the replay", e);
            } finally {
                if (extracted != null) FileUtils.TryToDelete(extracted);
                if (path != null) FileUtils.TryToDelete(path);
            }
        }

        private static async Task StartReplayAsync(string filename) {
            if (DryRun) {
                Console.WriteLine($"[link] would play replay {filename}");
                return;
            }
            await GameWrapper.StartReplayAsync(new AcTools.Processes.Game.StartProperties(new AcTools.Processes.Game.ReplayProperties {
                Filename = filename
            }));
        }
        // CM’s GetSettings: inline (…Data, cut base64), a local file (…File) or plain text.
        private static string GetSettings(System.Collections.Specialized.NameValueCollection p, string key) {
            var data = p.Get(key + "Data");
            var file = p.Get(key + "File");
            return data != null ? data.FromCutBase64()?.ToUtf8String() : file != null ? File.ReadAllText(file) : p.Get(key);
        }

        // CM’s GetFlag: the key is there, empty or 1/yes/ok/on/true.
        private static bool GetFlag(System.Collections.Specialized.NameValueCollection p, string key) {
            return p.AllKeys.Contains(key) && System.Text.RegularExpressions.Regex.IsMatch(p.Get(key) ?? "on", "^(1|yes|ok|on|true)$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private static void ImportAssists(System.Collections.Specialized.NameValueCollection p) {
            var assists = GetSettings(p, "assists");
            if (assists != null) MainWindow.Instance?.QuickDriveAssists?.Import(assists);
        }

        // CM’s ProcessRaceQuick: a Quick Drive preset in CM’s format, shown (loadPreset) or started.
        private static async Task ProcessRaceQuickAsync(CustomUriRequest request) {
            try {
                var preset = GetSettings(request.Params, "preset") ?? throw new Exception("Settings are not specified");
                var quickDrive = MainWindow.Instance?.QuickDriveForTests ?? throw new Exception("Quick Drive isn’t ready");
                new QuickDrivePresets(quickDrive).ImportFromCmPreset(preset);
                ImportAssists(request.Params);
                MainWindow.Instance.ShowQuickDrive();
                if (GetFlag(request.Params, "loadPreset")) return;
                if (DryRun) {
                    Console.WriteLine($"[link] would start Quick Drive: {quickDrive.SelectedCar?.Id} at {quickDrive.SelectedLayout?.IdWithLayout}, {quickDrive.Mode}");
                    return;
                }
                await quickDrive.GoAsync();
            } catch (Exception e) when (e.IsCancelled()) {
            } catch (Exception e) {
                NonfatalError.Notify("Can’t start the race", e);
            }
        }

        // CM’s ProcessRaceConfig: a prepared race.ini, started as it is.
        private static async Task ProcessRaceConfigAsync(CustomUriRequest request) {
            try {
                var config = GetSettings(request.Params, "config") ?? throw new Exception("Settings are not specified");
                ImportAssists(request.Params);
                var ini = AcTools.DataFile.IniFile.Parse(config);
                if (DryRun) {
                    Console.WriteLine($"[link] would start AC with a prepared race.ini: {ini["RACE"].GetNonEmpty("MODEL")} at {ini["RACE"].GetNonEmpty("TRACK")}");
                    return;
                }
                await GameWrapper.StartAsync(new AcTools.Processes.Game.StartProperties { PreparedConfig = ini });
            } catch (Exception e) when (e.IsCancelled()) {
            } catch (Exception e) {
                NonfatalError.Notify("Can’t start the race", e);
            }
        }
    }
}
