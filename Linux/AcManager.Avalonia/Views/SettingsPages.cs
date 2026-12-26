using System.Collections.Generic;
using Avalonia.Threading;
using AcManager.Tools.Data;
using System;
using System.Linq;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Avalonia.Input;
using AcManager.Avalonia.Controls;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Helpers;
using AcManager.Tools.Helpers.AcSettings;
using AcManager.Tools.Managers;
using AcManager.Tools.Platform;
using AcTools.Platform;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Settings pages, bound to the same settings objects as CM on Windows: SettingsHolder for CM’s own options and
    /// AcSettingsHolder for AC’s ini files (Documents/Assetto Corsa/cfg inside the Proton prefix).
    /// </summary>
    public static class SettingsPages {
        public static Control ContentManager() {
            var drive = SettingsHolder.Drive;
            return new SettingsForm()
                    .Section("Driver")
                    .Text("Name", drive, nameof(drive.PlayerName))
                    .Text("Nationality", drive, nameof(drive.PlayerNationality), "Three-letter code, e.g. GBR")
                    .Toggle("Different name online", drive, nameof(drive.DifferentPlayerNameOnline))
                    .Text("Online name", drive, nameof(drive.PlayerNameOnline))

                    .Section("Race start")
                    .Toggle("Skip the start menu (start immediately)", drive, nameof(drive.ImmediateStart),
                            "Starts driving right away instead of in AC’s pits menu")
                    .Toggle("Escape key exits immediately", drive, nameof(drive.ImmediateCancel))
                    .Toggle("Continue after Escape", drive, nameof(drive.ContinueOnEscape))
                    .Toggle("Weather-specific clouds", drive, nameof(drive.WeatherSpecificClouds))
                    .Toggle("Weather-specific post-processing", drive, nameof(drive.WeatherSpecificPpFilter))
                    .Toggle("Weather-specific tyre smoke", drive, nameof(drive.WeatherSpecificTyreSmoke))

                    .Section("Replays")
                    .Toggle("Save replays automatically", drive, nameof(drive.AutoSaveReplays))
                    .Toggle("Add .acreplay extension", drive, nameof(drive.AutoAddReplaysExtension))

                    .Section("Quick switches", "A “Switches” button by the tabs with a few AC settings at hand. Same list as CM on Windows.")
                    .Toggle("Show quick switches", drive, nameof(drive.QuickSwitches))
                    .Custom("Switches shown", Controls.QuickSwitches.Chooser())

                    .Section("Apps in AC", "Python apps CM can fill in before a race starts (when they’re installed in AC’s apps folder).")
                    .Toggle("Camber Extravaganza: add missing tyres information", drive, nameof(drive.CamberExtravaganzaIntegration))
                    .Toggle("Sidekick: extend tyres information if needed", drive, nameof(drive.SidekickIntegration))
                    .Toggle("Sidekick: update entries for Kunos cars if different", drive, nameof(drive.SidekickUpdateExistingKunos),
                            enabledSource: drive, enabledPath: nameof(drive.SidekickIntegration))
                    .Toggle("Sidekick: update entries for mods if different", drive, nameof(drive.SidekickUpdateExistingMods),
                            enabledSource: drive, enabledPath: nameof(drive.SidekickIntegration))
                    .Toggle("Sidekick: import driven distance if bigger", drive, nameof(drive.SidekickOdometerImportValues))
                    .Toggle("Sidekick: export driven distance if bigger", drive, nameof(drive.SidekickOdometerExportValues))
                    .Custom("Sidekick odometer", ImportButton("Import now", () => AcManager.Tools.Helpers.SidekickHelper.OdometerImportAll()))
                    .Toggle("RaceEssentials: extend tyres information if needed", drive, nameof(drive.RaceEssentialsIntegration))
                    .Toggle("RaceEssentials: update entries for Kunos cars if different", drive, nameof(drive.RaceEssentialsUpdateExistingKunos),
                            enabledSource: drive, enabledPath: nameof(drive.RaceEssentialsIntegration))
                    .Toggle("RaceEssentials: update entries for mods if different", drive, nameof(drive.RaceEssentialsUpdateExistingMods),
                            enabledSource: drive, enabledPath: nameof(drive.RaceEssentialsIntegration))
                    .Toggle("Odometer by Stereo: import driven distance if bigger", drive, nameof(drive.StereoOdometerImportValues),
                            "Odometer counts the distance wheels turned; CM stores the distance the car moved. Unticking removes imported values.")
                    .Toggle("Odometer by Stereo: export driven distance if bigger", drive, nameof(drive.StereoOdometerExportValues))
                    .Custom("Stereo odometer", ImportButton("Import now", () => AcManager.Tools.Helpers.StereoOdometerHelper.ImportAll()))

                    .Section("Commands", "Run with /bin/sh in AC’s documents folder, before AC starts and after it closes (up to 3 seconds "
                            + "each). CM’s variables work, like {car} and {track}.")
                    .Text("Before a race", drive, nameof(drive.PreCommand), "like: notify-send \"Racing {car}\"", width: 460)
                    .Text("After a race", drive, nameof(drive.PostCommand), null, width: 460)
                    .Text("Before a replay", drive, nameof(drive.PreReplayCommand), null, width: 460)
                    .Text("After a replay", drive, nameof(drive.PostReplayCommand), null, width: 460)

                    .Section("Online", "The server list (online tab).")
                    .Combo("Server list source", SettingsHolder.Online, nameof(SettingsHolder.Online.OnlineServers), nameof(SettingsHolder.Online.OnlineServer))
                    .Combo("Refresh list", SettingsHolder.Online, nameof(SettingsHolder.Online.RefreshPeriods), nameof(SettingsHolder.Online.RefreshPeriod))
                    .Toggle("Use CM’s caching server", SettingsHolder.Online, nameof(SettingsHolder.Online.UseCachingServer), "Faster lists; falls back to Kunos’ when it’s down")
                    .Toggle("Compact list", SettingsHolder.Online, nameof(SettingsHolder.Online.CompactUi))
                    .Toggle("Brand badges in the list", SettingsHolder.Online, nameof(SettingsHolder.Online.ShowBrandBadges))
                    .Combo("Clean up server names", SettingsHolder.Online, nameof(SettingsHolder.Online.FixNamesModes), nameof(SettingsHolder.Online.FixNamesMode))
                    .Toggle("Remember passwords", SettingsHolder.Online, nameof(SettingsHolder.Online.RememberPasswords))
                    .Toggle("Show servers with content you don’t have", SettingsHolder.Online, nameof(SettingsHolder.Online.LoadServersWithMissingContent))
                    .Toggle("Load details straight from servers", SettingsHolder.Online, nameof(SettingsHolder.Online.LoadServerInformationDirectly))
                    .Toggle("Pause pinging during a race", SettingsHolder.Online, nameof(SettingsHolder.Online.PausePingingInRace))
                    .Toggle("Ping each server only once", SettingsHolder.Online, nameof(SettingsHolder.Online.PingOnlyOnce))
                    .Slider("Servers pinged at once", SettingsHolder.Online, nameof(SettingsHolder.Online.PingConcurrency), 1, 100, 1)
                    .Slider("Ping timeout", SettingsHolder.Online, nameof(SettingsHolder.Online.PingTimeout), 100, 5000, 100, "0", " ms")
                    .Text("LAN ports to scan", SettingsHolder.Online, nameof(SettingsHolder.Online.LanPortsEnumeration), "like 9456-9458, 9600")

                    .Section("Sharing", "Sharing links to setups, presets and other things (CM’s sharing service).")
                    .Toggle("Share anonymously", SettingsHolder.Sharing, nameof(SettingsHolder.Sharing.ShareAnonymously))
                    .Text("Name shown on shared things", SettingsHolder.Sharing, nameof(SettingsHolder.Sharing.SharingName), "your name", width: 260)
                    .Toggle("Copy the link after sharing", SettingsHolder.Sharing, nameof(SettingsHolder.Sharing.CopyLinkToClipboard))
                    .Toggle("Check before sharing", SettingsHolder.Sharing, nameof(SettingsHolder.Sharing.VerifyBeforeSharing))

                    .Section("Discord", "What you’re doing in CM and in the race, shown on your Discord profile (car, track, session), "
                            + "and invitations to online races, as CM on Windows. Needs the Discord app running; restart to apply.")
                    .Toggle("Rich presence", SettingsHolder.Integrated, nameof(SettingsHolder.Integrated.DiscordIntegration))

                    .Section("Assetto Corsa folder", "Content Manager finds AC in your Steam libraries. Pick another copy here; restart to apply.")
                    .Custom("Folder", AcFolderPicker())

                    .Section("Content Manager data", "Countries, driver names, Kunos content lists and other data, downloaded from "
                            + "Content Manager’s server every few days.")
                    .Custom("Data pack", DataPackStatus())
                    .Toggle("Download showroom previews", SettingsHolder.Content, nameof(SettingsHolder.Content.DownloadShowroomPreviews),
                            "Saves preview.jpg into showroom folders that don’t have one")

                    .Section("Content", "Content Manager’s own content options, shared with CM on Windows.")
                    .Toggle("Ask before moving to the trash", SettingsHolder.Content, nameof(SettingsHolder.Content.DeleteConfirmation))
                    .Toggle("Clean up car names", SettingsHolder.Content, nameof(SettingsHolder.Content.CarsDisplayNameCleanUp), "Removes doubled brand names and similar clutter from display names")
                    .Toggle("Add the year to car names", SettingsHolder.Content, nameof(SettingsHolder.Content.CarsYearPostfix))
                    .Toggle("Fix car specs when loading", SettingsHolder.Content, nameof(SettingsHolder.Content.CarsFixSpecs), "Fills in power/weight and fixes common unit mistakes in ui_car.json")
                    .Toggle("Change brand badge with the brand", SettingsHolder.Content, nameof(SettingsHolder.Content.ChangeBrandIconAutomatically))
                    .Toggle("Mark Kunos content", SettingsHolder.Content, nameof(SettingsHolder.Content.MarkKunosContent))
                    .Toggle("Mention CM in packed content", SettingsHolder.Content, nameof(SettingsHolder.Content.MentionCmInPackedContent))
                    .Toggle("While analyzing, check some extra cars’ details", SettingsHolder.Content, nameof(SettingsHolder.Content.RateCars),
                            "Car analyzer: grades for LODs, triangles, skins’ size and data similar to other cars (CM’s developer option). Might help to check quality of modded cars")
                    .Slider("Loading threads", SettingsHolder.Content, nameof(SettingsHolder.Content.LoadingConcurrency), 1, 32, 1, "0", null)
                    .Text("Temporary files", SettingsHolder.Content, nameof(SettingsHolder.Content.TemporaryFilesLocation), "System temporary folder")
                    .Text("Content updates registries (CUP)", SettingsHolder.Content, nameof(SettingsHolder.Content.CupRegistries), null, true, 480);
        }

        /// <summary>A button running one of CM’s importers in the background, with a short result beside it.</summary>
        private static Control ImportButton(string text, Action import) {
            var button = new Button { Content = text };
            var result = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } };
            button.Click += async (s, e) => {
                button.IsEnabled = false;
                result.Text = "Importing…";
                try {
                    await System.Threading.Tasks.Task.Run(import);
                    result.Text = "Done";
                } catch (Exception ex) {
                    result.Text = "Can’t import: " + ex.Message;
                } finally {
                    button.IsEnabled = true;
                }
            };
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { button, result } };
        }

        private static Control DataPackStatus() {
            var updater = DataUpdater.Instance;
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var check = new Button { Content = "Check now" };
            void Refresh() {
                text.Text = updater == null ? "not available"
                        : updater.IsGetting ? "checking…"
                        : $"version {updater.InstalledVersion ?? "none"}{(updater.LatestError != null ? " · " + updater.LatestError : "")}";
                check.IsEnabled = updater != null && !updater.IsGetting;
            }
            if (updater != null) {
                updater.PropertyChanged += (s, e) => Dispatcher.UIThread.Post(Refresh);
                check.Click += async (s, e) => {
                    await updater.CheckAndUpdateIfNeeded();
                    Refresh();
                    MainWindow.Instance?.Notify("Content Manager data", $"Version {updater.InstalledVersion ?? "none"}", global::Avalonia.Controls.Notifications.NotificationType.Information);
                };
            }
            Refresh();
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { text, check } };
        }

        private static Control AcFolderPicker() {
            var path = new SelectableTextBlock { Text = AcRootDirectory.Instance.Value ?? "not found", VerticalAlignment = VerticalAlignment.Center };
            var change = new Button { Content = "Change…" };
            var stored = ValuesStorage.Get<string>(AcRootDirectory.Key);
            var reset = new Button { Content = "Use detected",
                IsVisible = stored != null && !string.Equals(stored.TrimEnd('/'), ProtonEnvironment.Instance.AcRoot?.TrimEnd('/')) };
            change.Click += async (s, e) => {
                var top = TopLevel.GetTopLevel(change);
                if (top == null) return;
                var result = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Assetto Corsa folder" });
                var folder = result.FirstOrDefault()?.TryGetLocalPath();
                if (folder == null) return;
                if (!AcRootDirectory.CheckDirectory(folder, true, out var reason)) {
                    MainWindow.Instance?.Notify("Not an Assetto Corsa folder", reason, global::Avalonia.Controls.Notifications.NotificationType.Warning);
                    return;
                }
                ValuesStorage.Set(AcRootDirectory.Key, folder);
                path.Text = folder + "  (restart to apply)";
                reset.IsVisible = true;
            };
            reset.Click += (s, e) => {
                ValuesStorage.Remove(AcRootDirectory.Key);
                path.Text = (ProtonEnvironment.Instance.AcRoot ?? "not found") + "  (restart to apply)";
                reset.IsVisible = false;
            };
            return new StackPanel { Spacing = 8, Children = { path, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { change, reset } } } };
        }

        public static Control Proton() {
            var p = ProtonSettings.Instance;
            var env = ProtonEnvironment.Instance;
            var form = new SettingsForm()
                    .Section("Proton", "AC runs through Proton the same way Steam starts it, using AC’s own Proton prefix.")
                    .Combo("Proton build", p, nameof(p.Builds), nameof(p.SelectedBuild), displayPath: null)
                    .Value("Proton in use", p.ActiveProton)
                    .Text("Extra environment variables", p, nameof(p.Environment),
                            "e.g. DXVK_HUD=fps PROTON_ENABLE_NVAPI=1", multiline: true, width: 480)
                    .Toggle("Write Proton log", p, nameof(p.Log), "PROTON_LOG=1: Proton writes ~/steam-244210.log")

                    .Section("Detected")
                    .Value("Assetto Corsa", AcRootDirectory.Instance.Value)
                    .Value("Steam", env.SteamRoot)
                    .Value("Wine prefix", env.PrefixPath)
                    .Value("AC documents (cfg, replays)", AcTools.Utils.AcPaths.GetDocumentsDirectory())
                    .Value("Content Manager data", LinuxBootstrap.DataDirectory)
                    .Value("Log", LinuxBootstrap.LogFilename);
            return form;
        }

        public static Control Video() {
            var v = AcSettingsHolder.Video;
            return new SettingsForm()
                    .Section("Display", "Stored in AC’s video.ini, used by AC the next time it starts.")
                    .Custom("Presets", new PresetsBar(AcSettingsHolder.VideoPresets, "") { ShareType = AcManager.Tools.Miscellaneous.SharedEntryType.VideoSettingsPreset })
                    .Combo("Resolution", v, nameof(v.Resolutions), nameof(v.Resolution))
                    .Custom("Custom resolution", CustomResolution(v))
                    .Toggle("Fullscreen", v, nameof(v.Fullscreen))
                    .Toggle("Triple buffering", v, nameof(v.TripleBuffer), "Smoother frame rate, about 15 ms more input lag")
                    .Toggle("Vertical sync", v, nameof(v.VerticalSynchronization))
                    .Toggle("Limit frame rate", v, nameof(v.FramerateLimitEnabled))
                    .Slider("Frame rate limit", v, nameof(v.FramerateLimit), 30, 240, 1, "0", " fps", v, nameof(v.FramerateLimitEnabled))
                    .Combo("Camera", v, nameof(v.CameraModes), nameof(v.CameraMode))

                    .Section("Quality")
                    .Combo("Anti-aliasing", v, nameof(v.AntiAliasingLevels), nameof(v.AntiAliasingLevel))
                    .Combo("Anisotropic filtering", v, nameof(v.AnisotropicLevels), nameof(v.AnisotropicLevel))
                    .Toggle("FXAA", v, nameof(v.Fxaa))
                    .Combo("Shadows", v, nameof(v.ShadowMapSizes), nameof(v.ShadowMapSize))
                    .Combo("World detail", v, nameof(v.WorldDetailsLevels), nameof(v.WorldDetails))
                    .Combo("Smoke", v, nameof(v.SmokeLevels), nameof(v.SmokeLevel))
                    .Toggle("Smoke in mirrors", v, nameof(v.SmokeInMirrors))

                    .Section("Reflections and mirrors")
                    .Combo("Reflections resolution", v, nameof(v.CubemapResolutions), nameof(v.CubemapResolution))
                    .Combo("Reflections update rate", v, nameof(v.CubemapRenderingFrequencies), nameof(v.CubemapRenderingFrequency))
                    .Slider("Reflections distance", v, nameof(v.CubemapDistance), 0, 10000, 100, "0", " m")
                    .Combo("Mirrors resolution", v, nameof(v.MirrorsResolutions), nameof(v.MirrorsResolution))
                    .Toggle("High-quality mirrors", v, nameof(v.MirrorsHighQuality))

                    .Section("Post-processing")
                    .Toggle("Post-processing", v, nameof(v.PostProcessing))
                    .Combo("Quality", v, nameof(v.PostProcessingQualities), nameof(v.PostProcessingQuality), null, v, nameof(v.PostProcessing))
                    .Combo("Glare", v, nameof(v.GlareQualities), nameof(v.GlareQuality), null, v, nameof(v.PostProcessing))
                    .Combo("Depth of field", v, nameof(v.DepthOfFieldQualities), nameof(v.DepthOfFieldQuality), null, v, nameof(v.PostProcessing))
                    .Toggle("Sun rays", v, nameof(v.Sunrays), null, v, nameof(v.PostProcessing))
                    .Toggle("Heat shimmering", v, nameof(v.HeatShimmering), null, v, nameof(v.PostProcessing))
                    .Slider("Colour saturation", v, nameof(v.ColorSaturation), 0, 400, 1, "0", "%", v, nameof(v.PostProcessing))
                    .Slider("Motion blur", v, nameof(v.MotionBlur), 0, 12, 1, "0", null, v, nameof(v.PostProcessing))
                    .Combo("Filter", PpFilters(v), nameof(PpFilterList.Items), nameof(PpFilterList.Selected),
                            "AC’s post-processing filters (system/cfg/ppfilters)", v, nameof(v.PostProcessing), displayPath: null)

                    .Section("Graphics", "Stored in AC’s system/cfg/graphics.ini.")
                    .Slider("Skybox reflections", AcSettingsHolder.Graphics, nameof(AcSettingsHolder.Graphics.SkyboxReflectionGain), 0, 300, 10, "0", "%")
                    .Slider("Mip LOD bias", AcSettingsHolder.Graphics, nameof(AcSettingsHolder.Graphics.MipLodBias), -4, 0, 0.25, "0.00")
                    .Note("A lower mip LOD bias gives sharper textures in the distance (and more shimmering).")

                    .Section("Cockpit")
                    .Toggle("Hide steering wheel", v, nameof(v.HideSteeringWheel))
                    .Toggle("Hide arms", v, nameof(v.HideArms))
                    .Toggle("Lock steering wheel", v, nameof(v.LockSteeringWheel));
        }

        /// <summary>Width, height and refresh rate, shown when “Custom resolution” is picked.</summary>
        private static Control CustomResolution(VideoSettings v) {
            NumericUpDown Number(string path, string placeholder, double max, double increment) {
                var box = new NumericUpDown { Minimum = 0, Maximum = (decimal)max, Increment = (decimal)increment, Width = 130, PlaceholderText = placeholder,
                    FormatString = increment < 1 ? "0.##" : "0" };
                box.Bind(NumericUpDown.ValueProperty, new global::Avalonia.Data.Binding("CustomResolution." + path) {
                    Source = v, Mode = global::Avalonia.Data.BindingMode.TwoWay
                });
                return box;
            }
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = {
                Number("Width", "width", 16384, 1), new TextBlock { Text = "×", VerticalAlignment = VerticalAlignment.Center },
                Number("Height", "height", 16384, 1), new TextBlock { Text = "at", VerticalAlignment = VerticalAlignment.Center },
                Number("Framerate", "Hz", 1000, 1), new TextBlock { Text = "Hz", VerticalAlignment = VerticalAlignment.Center }
            } };
            panel.Bind(InputElement.IsEnabledProperty, new global::Avalonia.Data.Binding(nameof(v.UseCustomResolution)) { Source = v });
            return panel;
        }

        /// <summary>The filter list: names of system/cfg/ppfilters/*.ini, bound to video.ini’s FILTER.</summary>
        public sealed class PpFilterList : FirstFloor.ModernUI.Presentation.NotifyPropertyChanged {
            private readonly VideoSettings _video;

            public PpFilterList(VideoSettings video) {
                _video = video;
                var directory = Path.Combine(AcRootDirectory.Instance.RequireValue, "system", "cfg", "ppfilters");
                Items = (Directory.Exists(directory) ? Directory.GetFiles(directory, "*.ini").Select(Path.GetFileNameWithoutExtension) : new string[0])
                        .Concat(new[] { video.PostProcessingFilter }).Where(x => !string.IsNullOrEmpty(x))
                        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
                video.PropertyChanged += (s, e) => {
                    if (e.PropertyName == nameof(VideoSettings.PostProcessingFilter)) OnPropertyChanged(nameof(Selected));
                };
            }

            public string[] Items { get; }

            public string Selected {
                get => Items.FirstOrDefault(x => string.Equals(x, _video.PostProcessingFilter, StringComparison.OrdinalIgnoreCase));
                set {
                    if (value != null && !string.Equals(value, _video.PostProcessingFilter, StringComparison.OrdinalIgnoreCase)) _video.PostProcessingFilter = value;
                }
            }
        }

        private static PpFilterList PpFilters(VideoSettings v) => new PpFilterList(v);

        /// <summary>
        /// Sound devices as Wine names them: winepulse uses each PulseAudio/PipeWire sink’s description, and AC stores
        /// that name in audio.ini (DRIVER_NAME). “System Default” follows the desktop’s default output.
        /// </summary>
        public sealed class AudioDeviceList : FirstFloor.ModernUI.Presentation.NotifyPropertyChanged {
            private readonly AudioSettings _audio;

            public AudioDeviceList(AudioSettings audio) {
                _audio = audio;
                var names = new List<string> { AudioSettings.DefaultDeviceName };
                try {
                    var info = new System.Diagnostics.ProcessStartInfo("pactl", "list sinks") {
                        RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
                    };
                    info.Environment["LC_ALL"] = "C";
                    using (var process = System.Diagnostics.Process.Start(info)) {
                        var output = process?.StandardOutput.ReadToEnd() ?? "";
                        process?.WaitForExit(3000);
                        names.AddRange(output.Split('\n').Select(x => x.Trim()).Where(x => x.StartsWith("Description:"))
                                .Select(x => x.Substring("Description:".Length).Trim()).Where(x => x.Length > 0));
                    }
                } catch (Exception e) {
                    Logging.Warning("Can’t list sound devices: " + e.Message);
                }
                if (!string.IsNullOrEmpty(audio.EndPointName)) names.Add(audio.EndPointName);
                Items = names.Distinct().ToArray();
                audio.PropertyChanged += (s, e) => {
                    if (e.PropertyName == nameof(AudioSettings.EndPointName)) OnPropertyChanged(nameof(Selected));
                };
            }

            public string[] Items { get; }

            public string Selected {
                get => _audio.EndPointName ?? AudioSettings.DefaultDeviceName;
                set {
                    if (value != null && value != _audio.EndPointName) _audio.EndPointName = value;
                }
            }
        }

        public static Control Audio() {
            var a = AcSettingsHolder.Audio;
            var form = new SettingsForm()
                    .Section("Output", "Stored in AC’s audio.ini.")
                    .Custom("Presets", new PresetsBar(AcSettingsHolder.AudioPresets, "") { ShareType = AcManager.Tools.Miscellaneous.SharedEntryType.AudioSettingsPreset })
                    .Combo("Sound device", new AudioDeviceList(a), nameof(AudioDeviceList.Items), nameof(AudioDeviceList.Selected),
                            "Wine names devices after PulseAudio/PipeWire outputs", displayPath: null)
                    .Slider("Skid sounds start at", a, nameof(a.SkidsEntryPoint), 0, 200, 5, "0", "%")
                    .Section("Volume");
            foreach (var (label, path) in new[] {
                ("Master", nameof(a.LevelMaster)), ("Engine", nameof(a.LevelEngine)), ("Tyres", nameof(a.LevelTyres)),
                ("Brakes", nameof(a.LevelBrakes)), ("Surfaces", nameof(a.LevelSurfaces)), ("Wind", nameof(a.LevelWind)),
                ("Bottoming out", nameof(a.LevelDirtBottom)), ("Opponents", nameof(a.LevelOpponents)), ("Interface", nameof(a.LevelUi)),
            }) {
                form.Slider(label, a, path, 0, 100, 1, "0", "%");
            }
            return form;
        }

        /// <summary>AC’s smaller in-game settings, as on CM’s “System” page: HUD pieces, ghost, skidmarks, names, pit menu, messages.</summary>
        public static Control InGame() {
            var damage = AcSettingsHolder.DamageDisplayer;
            var proximity = AcSettingsHolder.ProximityIndicator;
            var session = AcSettingsHolder.SessionInfo;
            var ghost = AcSettingsHolder.Ghost;
            var skidmarks = AcSettingsHolder.Skidmarks;
            var names = AcSettingsHolder.DriverNames;
            var pitMenu = AcSettingsHolder.PitMenu;
            var mouse = AcSettingsHolder.MouseHider;
            var messages = AcSettingsHolder.Messages;
            return new SettingsForm()
                    .Section("Damage display", "Stored in AC’s damage_displayer.ini.")
                    .Slider("Position X", damage, nameof(damage.X), -2000, 2000, 10, "0", "px")
                    .Slider("Position Y", damage, nameof(damage.Y), -2000, 2000, 10, "0", "px")
                    .Slider("Shown for", damage, nameof(damage.Time), 0, 10, 1, "0", "s")
                    .Slider("Speed for full damage", damage, nameof(damage.MaxDamageSpeed), 30, 90, 1, "0", "km/h")
                    .Toggle("Show values", damage, nameof(damage.PrintValues))

                    .Section("Proximity indicator")
                    .Toggle("Show nearby cars", proximity, nameof(proximity.IsEnabled))

                    .Section("Session info")
                    .Toggle("In practice", session, nameof(session.Practice))
                    .Toggle("In qualifying", session, nameof(session.Qualify))
                    .Toggle("In race", session, nameof(session.Race))
                    .ColorPick("Text colour", session, nameof(session.ForegroundColor))
                    .Slider("Text opacity", session, nameof(session.ForegroundOpacity), 0, 1, 0.05, "0%")
                    .ColorPick("Background colour", session, nameof(session.BackgroundColor))
                    .Slider("Background opacity", session, nameof(session.BackgroundOpacity), 0, 1, 0.05, "0%")

                    .Section("Ghost car")
                    .ColorPick("Colour", ghost, nameof(ghost.Color))
                    .Slider("Longest recording", ghost, nameof(ghost.MaxMinutesRecording), 5, 45, 1, "0", "min")
                    .Slider("Fully hidden closer than", ghost, nameof(ghost.MinDistance), 0, 120, 1, "0", "m")
                    .Slider("Fully shown further than", ghost, nameof(ghost.MaxDistance), 0, 120, 1, "0", "m")
                    .Slider("Most opacity", ghost, nameof(ghost.MaxOpacity), 0, 100, 1, "0", "%")
                    .Toggle("Show time difference", ghost, nameof(ghost.TimeDifferenceEnabled))
                    .Toggle("Show player name", ghost, nameof(ghost.PlayerNameEnabled))

                    .Section("Skidmarks")
                    .Slider("Height", skidmarks, nameof(skidmarks.Height), 0, 0.04, 0.001, "0.000", "m")
                    .Slider("Quantity", skidmarks, nameof(skidmarks.QuantityMultiplier), 0, 250, 5, "0", "%")

                    .Section("Driver names")
                    .Combo("Show", names, nameof(names.Modes), nameof(names.Mode))
                    .ColorPick("Colour", names, nameof(names.Color))
                    .Slider("Size", names, nameof(names.Scale), 0.2, 2.4, 0.05, "0%")
                    .Slider("Visible up to", names, nameof(names.MaxDistance), 40, 400, 5, "0", "m")
                    .Toggle("Name of the focused car", names, nameof(names.DrawFocusedCar))

                    .Section("Pit stops")
                    .Toggle("Use the mouse in the pit menu", pitMenu, nameof(pitMenu.UseMousePitstop))
                    .Toggle("Stay in the car", pitMenu, nameof(pitMenu.StayInCar))
                    .Toggle("Open the pit menu in the pit lane", pitMenu, nameof(pitMenu.AutoAppOnPitlane))
                    .Slider("Pit menu shown for", pitMenu, nameof(pitMenu.VisibilityMaxTime), 2, 8, 1, "0", "s")
                    .Slider("Strategy presets", pitMenu, nameof(pitMenu.PresetsCount), 2, 8, 1)

                    .Section("Mouse")
                    .Slider("Hide the pointer after", mouse, nameof(mouse.HideTimeout), 1, 15, 1, "0", "s")

                    .Section("Messages", "Which pop-ups AC shows during a session (AC’s system/cfg/messages.ini).")
                    .Toggle("New ghost recorded", messages, nameof(messages.NewGhost))
                    .Toggle("Player joined the server", messages, nameof(messages.ServerPlayerJoined))
                    .Toggle("Player left the server", messages, nameof(messages.ServerPlayerDisconnected))
                    .Toggle("Player kicked", messages, nameof(messages.ServerKickedMsg))
                    .Toggle("Session vote", messages, nameof(messages.ServerSessionVoting))
                    .Toggle("Kick vote", messages, nameof(messages.ServerKickVoting))
                    .Toggle("Someone voted", messages, nameof(messages.ServerVote))
                    .Toggle("ABS changed", messages, nameof(messages.Abs))
                    .Toggle("Traction control changed", messages, nameof(messages.TractionControl))
                    .Toggle("Turbo changed", messages, nameof(messages.Turbo))
                    .Toggle("Brake bias changed", messages, nameof(messages.BrakeBias))
                    .Toggle("Engine brake changed", messages, nameof(messages.BrakeEngine))
                    .Toggle("MGU changed", messages, nameof(messages.Mgu))
                    .Toggle("Penalty: controls locked", messages, nameof(messages.PenaltyLockControl));
        }

        /// <summary>The Linux app’s look: theme, accent colour, interface scale, background image.</summary>
        public static Control Appearance() {
            var a = Platform.Appearance.Instance;
            return new SettingsForm()
                    .Section("Theme")
                    .Combo("Theme", a, nameof(a.Themes), nameof(a.Theme), "“System” follows the desktop’s light or dark preference", displayPath: null)
                    .Custom("Accent colour", AccentPicker(a))
                    .Slider("Interface scale", a, nameof(a.Scale), 70, 200, 5, "0", "%")
                    .Note("Scales text and controls together.")

                    .Section("Background")
                    .Custom("Image", BackgroundPicker(a))
                    .Slider("Image opacity", a, nameof(a.BackgroundOpacity), 0, 100, 1, "0", "%")

                    .Section("Units")
                    .Combo("Temperature", SettingsHolder.Common, nameof(SettingsHolder.Common.TemperatureUnitModes),
                            nameof(SettingsHolder.Common.TemperatureUnitMode), displayPath: null)
                    .Toggle("12-hour time", SettingsHolder.Common, nameof(SettingsHolder.Common.Use12HrTimeFormat))
                    .Note("Shared with CM on Windows (its locale settings). CM’s interface is in English on Linux.");
        }

        private static Control AccentPicker(Platform.Appearance a) {
            var panel = new StackPanel { Spacing = 8 };
            var swatches = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, MaxWidth = 520 };
            var custom = new TextBox { Width = 120, PlaceholderText = "#RRGGBB", Text = a.Accent };
            void Mark() {
                foreach (var child in swatches.Children.OfType<Button>()) {
                    child.BorderThickness = new Thickness(string.Equals(child.Tag as string, a.Accent, StringComparison.OrdinalIgnoreCase) ? 3 : 0);
                }
            }
            foreach (var preset in Platform.Appearance.AccentPresets) {
                var swatch = new Button {
                    Width = 30, Height = 30, Tag = preset.Item2, Background = new SolidColorBrush(Color.Parse(preset.Item2)),
                    BorderBrush = Platform.Appearance.Brush("CmStrongTextBrush"), CornerRadius = new CornerRadius(15), Padding = new Thickness(0)
                };
                ToolTip.SetTip(swatch, preset.Item1);
                swatch.Click += (s, e) => {
                    a.Accent = preset.Item2;
                    custom.Text = preset.Item2;
                    Mark();
                };
                swatches.Children.Add(swatch);
            }
            custom.LostFocus += (s, e) => {
                if (Platform.Appearance.TryParse(custom.Text, out _)) a.Accent = custom.Text.Trim();
                custom.Text = a.Accent;
                Mark();
            };
            Mark();
            panel.Children.Add(swatches);
            panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "Custom:", VerticalAlignment = VerticalAlignment.Center }, custom } });
            return panel;
        }

        private static Control BackgroundPicker(Platform.Appearance a) {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 360 };
            void Refresh() => text.Text = a.BackgroundImage == null ? "none" : Path.GetFileName(a.BackgroundImage);
            var pick = new Button { Content = "Choose…" };
            pick.Click += async (s, e) => {
                var top = TopLevel.GetTopLevel(pick);
                if (top == null) return;
                var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                    Title = "Background image", AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = new[] { "*.jpg", "*.jpeg", "*.png", "*.bmp", "*.webp" } } }
                });
                var path = files.FirstOrDefault()?.TryGetLocalPath();
                if (path != null) a.BackgroundImage = path;
                Refresh();
            };
            var clear = new Button { Content = "Remove" };
            clear.Click += (s, e) => {
                a.BackgroundImage = null;
                Refresh();
            };
            Refresh();
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { text, pick, clear } };
        }

        /// <summary>AC’s camera.ini, camera_chase.ini, camera_onboard.ini and camera_orbit.ini, as CM’s View and chase camera pages.</summary>
        public static Control Cameras() {
            var o = AcSettingsHolder.CameraOnboard;
            var m = AcSettingsHolder.CameraManager;
            var c = AcSettingsHolder.CameraChase;
            var orbit = AcSettingsHolder.CameraOrbit;
            var form = new SettingsForm()
                    .Section("Onboard camera", "Stored in AC’s camera_onboard.ini.")
                    .Slider("Field of view", o, nameof(o.FieldOfView), 10, 120, 1, "0", "°")
                    .Toggle("Lock to the horizon (world-aligned)", o, nameof(o.WorldAligned))
                    .Slider("Glancing speed", o, nameof(o.GlancingSpeed), 5, 35, 1, "0", "%")
                    .Slider("Glancing angle", o, nameof(o.GlancingAngle), 10, 90, 1, "0", "°")
                    .Slider("High-speed shaking", o, nameof(o.HighSpeedShaking), 0, 200, 1, "0", "%")

                    .Section("G-forces on the head", "How far the driver’s view moves under acceleration.")
                    .Toggle("Same for every direction", o, nameof(o.GForcesBinded))
                    .Slider("Lateral", o, nameof(o.GForceX), 0, 300, 1, "0", "%")
                    .Slider("Vertical", o, nameof(o.GForceY), 0, 300, 1, "0", "%")
                    .Slider("Longitudinal", o, nameof(o.GForceZ), 0, 300, 1, "0", "%")

                    .Section("Other cameras", "Stored in AC’s camera.ini (cockpit and bonnet cameras other than the onboard one).")
                    .Slider("Lateral", m, nameof(m.GForceX), 0, 300, 1, "0", "%")
                    .Slider("Vertical", m, nameof(m.GForceY), 0, 300, 1, "0", "%")
                    .Slider("Longitudinal", m, nameof(m.GForceZ), 0, 300, 1, "0", "%")
                    .Slider("High-speed shaking", m, nameof(m.HighSpeedShaking), 0, 200, 1, "0", "%");

            foreach (var camera in new[] { c.First, c.Second }) {
                form.Section("Chase camera: " + camera.DisplayName.ToLowerInvariant(), "Stored in AC’s camera_chase.ini.")
                    .Slider("Distance", camera, nameof(camera.Distance), 0, 5, 0.01, "0.00", " m")
                    .Slider("Height", camera, nameof(camera.Height), 0, 5, 0.01, "0.00", " m")
                    .Slider("Pitch", camera, nameof(camera.PitchDeg), -90, 90, 0.1, "0.0", "°");
            }

            return form.Section("Orbit camera", "Stored in AC’s camera_orbit.ini.")
                    .Toggle("Spherical coordinates", orbit, nameof(orbit.SphericalCoordinates));
        }

        public static Control Gameplay() {
            var g = AcSettingsHolder.Gameplay;
            var s = AcSettingsHolder.System;
            var x = AcSettingsHolder.Exposure;
            return new SettingsForm()
                    .Section("Gameplay", "Stored in AC’s gameplay.ini and assetto_corsa.ini.")
                    .Combo("Units", g, nameof(g.UnitsTypes), nameof(g.Units))
                    .Toggle("Show time gap", g, nameof(g.DisplayTimeGap))
                    .Toggle("Show damage", g, nameof(g.DisplayDamage))
                    .Toggle("Show leaderboard", g, nameof(g.DisplayLeaderboard))
                    .Toggle("Show virtual mirror", g, nameof(g.DisplayMirror))
                    .Toggle("Show driver names", g, nameof(g.DisplayDriverNames))
                    .Toggle("Downshift protection message", g, nameof(g.DownshiftProtectionNotification))
                    .Toggle("Allow apps to overlap", g, nameof(g.AllowOverlapping))
                    .Toggle("Python apps", g, nameof(g.EnablePythonApps))
                    .Slider("Steering wheel rotation limit", g, nameof(g.SteeringWheelLimit), 0, 1200, 10, "0", "°")

                    .Section("System")
                    .Combo("Screenshot format", s, nameof(s.ScreenshotFormats), nameof(s.ScreenshotFormat))
                    .Toggle("Free camera (F7)", s, nameof(s.AllowFreeCamera))
                    .Toggle("Developer apps", s, nameof(s.DeveloperApps))
                    .Toggle("Hide driver", s, nameof(s.HideDriver))
                    .Toggle("AC logging", s, nameof(s.Logging))
                    .Slider("Mirrors field of view", s, nameof(s.MirrorsFieldOfView), 1, 180, 1, "0", "°")
                    .Slider("Mirrors draw distance", s, nameof(s.MirrorsFarPlane), 10, 2000, 10, "0", " m")
                    .Slider("Exposure", x, nameof(x.Value), -100, 300, 1, "0", "%")
                    .Toggle("Don’t teleport to the pits after the race", AcSettingsHolder.SystemOptions, nameof(AcSettingsHolder.SystemOptions.IgnoreResultTeleport),
                            "AC’s system/cfg/options.ini (in the AC folder)")
                    .Toggle("Flip the car back automatically", AcSettingsHolder.SystemOptions, nameof(AcSettingsHolder.SystemOptions.AutoflipRecovery))

                    .Section("Force feedback")
                    .Toggle("Soft lock", s, nameof(s.SoftLock))
                    .Toggle("Gyroscopic effect", s, nameof(s.FfbGyro))
                    .Slider("Damper gain", s, nameof(s.FfbDamperGain), 0, 100, 1, "0", "%")
                    .Slider("Damper minimum level", s, nameof(s.FfbDamperMinLevel), 0, 100, 1, "0", "%")
                    .Slider("Low-speed reduction", s, nameof(s.FfbLowSpeedMult), 0, 100, 1, "0", "%");
        }
    }
}
