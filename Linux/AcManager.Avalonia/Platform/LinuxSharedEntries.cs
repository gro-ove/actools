using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AcManager.Avalonia.ViewModels;
using AcManager.Avalonia.Views;
using AcManager.Tools.Helpers;
using AcManager.Tools.Helpers.AcSettings;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Presets;
using AcManager.Tools.Miscellaneous;
using AcManager.Tools.Objects;
using AcTools.DataFile;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using FirstFloor.ModernUI.Presentation;
using FirstFloor.ModernUI.Windows.Controls;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s shared entries (ArgumentsHandler.Shared): presets, setups and weather shared through CM’s service
    /// (acmanager://shared?id=…) or opened as .cmpreset files. Same question as CM (apply, save or both), same places
    /// to save to. Types the Linux port doesn’t have (Real Head Motion, user championships) get a note.
    /// </summary>
    public static class LinuxSharedEntries {
        private enum Choice { ApplyAndSave, Apply, Save, Extra, Cancel }

        /// <summary>For tests (ACTOOLS_LINK_TEST): the answer to give instead of asking; Cancel stops before anything changes.</summary>
        internal static string TestChoice;

        public static async Task ProcessByIdAsync(string id, bool justGo) {
            try {
                SharedEntry shared;
                using (var waiting = new WaitingDialog()) {
                    waiting.Report("Loading…");
                    shared = await SharingHelper.GetSharedAsync(id, waiting.CancellationToken);
                }
                await ProcessEntryAsync(shared, justGo);
            } catch (Exception e) when (e.IsCancelled()) {
            } catch (Exception e) {
                NonfatalError.Notify("Can’t load shared entry", e);
            }
        }

        public static bool IsPresetFile(string filename) {
            return filename.EndsWith(".cmpreset", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task ProcessFileAsync(string filename) {
            try {
                var data = await FileUtils.ReadAllTextAsync(filename);
                await ProcessEntryAsync(new SharedEntry {
                    EntryType = GuessEntryType(data),
                    Name = Path.GetFileNameWithoutExtension(filename),
                    Data = Encoding.UTF8.GetBytes(data),
                    LocalSource = filename
                }, false);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t load CM preset", e);
            }
        }

        // CM’s GuessEntryType, as it is.
        private static SharedEntryType GuessEntryType(string data) {
            data = data.TrimStart();
            if (data.StartsWith("{")) {
                if (data.Contains("\"StabilityControl\":")) return SharedEntryType.AssistsSetupPreset;
                if (data.Contains("\"AudioData\":")) return SharedEntryType.AudioSettingsPreset;
                if (data.Contains("\"SoftwareDownsize\":")) return SharedEntryType.CustomPreviewsPreset;
                if (data.Contains("\"CubemapReflectionMapSize\":")) return SharedEntryType.CustomShowroomPreset;
                if (data.Contains("\"ModeData\":")) return SharedEntryType.QuickDrivePreset;
                if (data.Contains("\"AiLevelArrangeReverse\":")) return SharedEntryType.RaceGridPreset;
                if (data.Contains("\"VideoData\":")) return SharedEntryType.VideoSettingsPreset;
                if (data.Contains("\"s\":") && data.Contains("\"t\":") && data.Contains("\"r\":")) return SharedEntryType.TrackStatePreset;
                if (data.Contains("\"AmbientShadowDiffusion\":")) return SharedEntryType.AmbientShadowsPreset;
                if (data.Contains("\"ShadowBiasCullBack\":")) return SharedEntryType.BakedShadowsPreset;
                if (data.Contains("\"PythonData\":")) return SharedEntryType.InGameAppsPreset;
                if (data.Contains("\"PackIntoSingle\":")) return SharedEntryType.PackServerPreset;
                if (data.Contains("\"DisableSweetFx\":")) return SharedEntryType.AcPreviewsPreset;
                if (data.Contains("\"DisableWatermark\":")) return SharedEntryType.AcShowroomPreset;
                if (data.Contains("\"TyresShortName\":")) return SharedEntryType.TyresGenerationExamplesPreset;
                if (data.Contains("\"SeparateNetworks\":")) return SharedEntryType.TyresGenerationParamsPreset;
                if (data.Contains("\"UserDefinedValues\":")) return SharedEntryType.CarLodsGenerationPreset;
            } else if (data.StartsWith("<RealHeadMotion>")) {
                return SharedEntryType.RhmPreset;
            } else if (data.StartsWith("[")) {
                if (data.Contains("STEERING_OPPOSITE_DIRECTION_SPEED=") && data.Contains("COMBINE_WITH_KEYBOARD_CONTROL=")) {
                    return SharedEntryType.ControlsPreset;
                }
                if (Regex.IsMatch(data, @"\[[A-Z_]+:[A-Z_]+\]")) return SharedEntryType.CspSettings;
            }
            throw new Exception("Failed to determine CM preset type");
        }

        private static QuickDriveViewModel QuickDrive => MainWindow.Instance?.QuickDriveForTests;

        private static async Task ProcessEntryAsync(SharedEntry shared, bool justGo) {
            var data = shared?.Data;
            if (data == null) return;
            Console.WriteLine($"[shared] {shared.EntryType}: {shared.Name}");

            switch (shared.EntryType) {
                case SharedEntryType.PpFilter: {
                    var result = Ask(shared, justGo, appliableWithoutSaving: false);
                    if (result != Choice.Save && result != Choice.ApplyAndSave || PpFiltersManager.Instance.Directories == null) return;
                    var filename = PpFiltersManager.Instance.Directories.GetLocation(PpFiltersManager.Instance.Directories.GetUniqueId(shared.GetFileName()), true);
                    Write(filename, data);
                    if (result == Choice.ApplyAndSave) AcSettingsHolder.Video.PostProcessingFilter = Path.GetFileNameWithoutExtension(filename);
                    Done(shared, filename);
                    return;
                }

                case SharedEntryType.CarSetup: {
                    var content = data.ToUtf8String();
                    var metadata = SharingHelper.GetMetadata(SharedEntryType.CarSetup, content, out content);
                    var carId = (metadata.TryGetValue("car", out var c0) ? c0 : null);
                    var trackId = (metadata.TryGetValue("track", out var t0) ? t0 : null) ?? CarSetupObject.GenericDirectory;
                    if (carId == null) throw new InformativeException(AppStrings.Arguments_CannotInstallCarSetup, AppStrings.Arguments_MetadataIsMissing);
                    var result = Ask(shared, justGo, applyable: false,
                            additionalButton: trackId == CarSetupObject.GenericDirectory ? null : AppStrings.Arguments_SaveAsGeneric);
                    if (result != Choice.Save && result != Choice.Extra) return;
                    var filename = FileUtils.EnsureUnique(Path.Combine(AcPaths.GetCarSetupsDirectory(carId),
                            result == Choice.Save ? trackId : CarSetupObject.GenericDirectory, shared.GetFileName()));
                    Write(filename, Encoding.UTF8.GetBytes(content));
                    Done(shared, filename);
                    return;
                }

                case SharedEntryType.ControlsPreset: {
                    var result = Ask(shared, justGo, AppStrings.Arguments_Shared_ApplyFfbOnly);
                    switch (result) {
                        case Choice.Save:
                        case Choice.ApplyAndSave: {
                            var filename = FileUtils.EnsureUnique(Path.Combine(ControlsSettings.UserPresetsDirectory, "Loaded", shared.GetFileName()));
                            Write(filename, data);
                            if (result == Choice.ApplyAndSave) AcSettingsHolder.Controls.LoadPreset(filename, true);
                            Done(shared, filename);
                            return;
                        }
                        case Choice.Apply:
                            if (File.Exists(AcSettingsHolder.Controls.Filename)) FileUtils.Recycle(AcSettingsHolder.Controls.Filename);
                            File.WriteAllBytes(AcSettingsHolder.Controls.Filename, data);
                            Done(shared, null);
                            return;
                        case Choice.Extra:
                            AcSettingsHolder.Controls.LoadFfbFromIni(IniFile.Parse(data.ToUtf8String()));
                            Done(shared, null);
                            return;
                    }
                    return;
                }

                case SharedEntryType.ForceFeedbackPreset: {
                    if (Ask(shared, justGo, saveable: false) != Choice.Apply) return;
                    var ini = IniFile.Parse(data.ToUtf8String());
                    AcSettingsHolder.Controls.LoadFfbFromIni(ini);
                    AcSettingsHolder.System.LoadFfbFromIni(ini);
                    Done(shared, null);
                    return;
                }

                case SharedEntryType.VideoSettingsPreset:
                    Preset(AcSettingsHolder.VideoPresets, shared, justGo);
                    return;

                case SharedEntryType.AudioSettingsPreset:
                    Preset(AcSettingsHolder.AudioPresets, shared, justGo);
                    return;

                case SharedEntryType.InGameAppsPreset:
                    Preset(AcSettingsHolder.AppsPresets, shared, justGo);
                    return;

                case SharedEntryType.CspSettings:
                    using (var model = PatchSettingsModel.Create()) {
                        Preset(model, shared, justGo);
                    }
                    return;

                case SharedEntryType.AssistsSetupPreset: {
                    // CM’s assists presets: Quick Drive’s assists use the same values (AssistsViewModelBase).
                    var result = Ask(shared, justGo);
                    if (result == Choice.Save || result == Choice.ApplyAndSave) Done(shared, SaveTo("Assists", shared));
                    if (result == Choice.Apply || result == Choice.ApplyAndSave) {
                        QuickDrive?.Assists.Import(data.ToUtf8String());
                        if (result == Choice.Apply) Done(shared, null);
                    }
                    return;
                }

                case SharedEntryType.QuickDrivePreset: {
                    // Saved in CM’s format to CM’s “Quick Drive” folder (for CM on Windows); applying converts it.
                    var result = Ask(shared, justGo, AppStrings.Arguments_Shared_JustGo);
                    if (result == Choice.Cancel) return;
                    if (result == Choice.Save || result == Choice.ApplyAndSave) Done(shared, SaveTo("Quick Drive", shared));
                    if (result == Choice.Save || QuickDrive == null) return;
                    new QuickDrivePresets(QuickDrive).ImportFromCmPreset(data.ToUtf8String());
                    MainWindow.Instance?.ShowQuickDrive();
                    if (result == Choice.Extra) {
                        if (TestChoice != null) {
                            Console.WriteLine("[shared] would start the race");
                        } else {
                            await QuickDrive.GoAsync();
                        }
                    } else if (result == Choice.Apply) {
                        Done(shared, null);
                    }
                    return;
                }

                case SharedEntryType.RaceGridPreset: {
                    var result = Ask(shared, justGo);
                    if (result == Choice.Cancel) return;
                    if (result == Choice.Save || result == Choice.ApplyAndSave) Done(shared, SaveTo(RaceGrid.PresetsKey, shared));
                    if (result == Choice.Save || QuickDrive == null) return;
                    QuickDrive.Grid.ImportFromPresetData(data.ToUtf8String());
                    MainWindow.Instance?.ShowQuickDrive();
                    if (result == Choice.Apply) Done(shared, null);
                    return;
                }

                case SharedEntryType.TrackStatePreset:
                    SaveOnly(shared, justGo, "Track States");
                    return;

                case SharedEntryType.CustomShowroomPreset:
                    SaveOnly(shared, justGo, "Custom Showroom");
                    return;

                case SharedEntryType.CustomPreviewsPreset:
                    SaveOnly(shared, justGo, PreviewUpdater.Category.DirectoryName);
                    return;

                case SharedEntryType.CarLodsGenerationPreset:
                    SaveOnly(shared, justGo, "Car LODs Generation");
                    return;

                case SharedEntryType.BakedShadowsPreset:
                    SaveOnly(shared, justGo, "Baked Shadows");
                    return;

                case SharedEntryType.Weather: {
                    if (Ask(shared, justGo, applyable: false) != Choice.Save || WeatherManager.Instance.Directories == null) return;
                    var directory = WeatherManager.Instance.Directories.GetLocation(WeatherManager.Instance.Directories.GetUniqueId(shared.GetFileName()), true);
                    Directory.CreateDirectory(directory);
                    var written = 0;
                    using (var stream = new MemoryStream(data)) {
                        var reader = ReaderFactory.Open(stream);
                        try {
                            while (reader.MoveToNextEntry()) {
                                if (reader.Entry.IsDirectory) continue;
                                reader.WriteEntryToDirectory(directory, new ExtractionOptions { ExtractFullPath = true, Overwrite = true });
                                written++;
                            }
                        } catch (EndOfStreamException) {
                            if (written < 2) throw;
                        }
                    }
                    Done(shared, directory);
                    return;
                }

                case SharedEntryType.Results:
                    ModernDialog.ShowMessage(Encoding.UTF8.GetString(data));
                    return;

                default:
                    MainWindow.Instance?.Notify("Not supported on Linux yet",
                            $"Shared {shared.EntryType.GetDescription() ?? shared.EntryType.ToString()} entries come with later parts of the port.",
                            NotificationType.Warning);
                    return;
            }
        }

        private static void Preset(IUserPresetable presetable, SharedEntry shared, bool justGo) {
            var result = Ask(shared, justGo);
            if (result == Choice.Save || result == Choice.ApplyAndSave) Done(shared, SaveTo(presetable.PresetableKey, shared));
            if (result == Choice.Apply || result == Choice.ApplyAndSave) {
                presetable.ImportFromPresetData(shared.Data.ToUtf8String());
                if (result == Choice.Apply) Done(shared, null);
            }
        }

        private static void SaveOnly(SharedEntry shared, bool justGo, string presetsKey) {
            if (Ask(shared, justGo, applyable: false) == Choice.Save) Done(shared, SaveTo(presetsKey, shared));
        }

        private static string SaveTo(string presetsKey, SharedEntry shared) {
            var filename = FileUtils.EnsureUnique(Path.Combine(PresetsManager.Instance.GetDirectory(presetsKey), "Loaded", shared.GetFileName()));
            Write(filename, shared.Data);
            return filename;
        }

        private static void Write(string filename, byte[] data) {
            Directory.CreateDirectory(Path.GetDirectoryName(filename) ?? "");
            File.WriteAllBytes(filename, data);
        }

        private static void Done(SharedEntry shared, string savedTo) {
            Console.WriteLine($"[shared] done: {shared.EntryType}{(savedTo != null ? " saved to " + savedTo : " applied")}");
            MainWindow.Instance?.Notify(shared.Name ?? "Shared entry", savedTo != null ? $"Saved to {savedTo}" : "Applied",
                    NotificationType.Success);
        }

        // CM’s ShowDialog: the entry’s name, what it’s for and its author, then apply, save or both.
        private static Choice Ask(SharedEntry shared, bool justGo, string additionalButton = null, bool saveable = true, bool applyable = true,
                bool appliableWithoutSaving = true) {
            if (justGo) {
                if (additionalButton == AppStrings.Arguments_Shared_JustGo) return Choice.Extra;
                if (applyable) return Choice.Apply;
            }

            if (shared.LocalSource != null && FileUtils.IsAffectedBy(shared.LocalSource, PresetsManager.Instance.RootDirectory)) {
                saveable = false;
            }

            var empty = AppStrings.Arguments_SharedMessage_EmptyValue;
            var description = shared.LocalSource != null
                    ? string.Format(AppStrings.Arguments_SharedMessage_LocalSource, shared.Name ?? empty)
                    : string.Format(AppStrings.Arguments_SharedMessage, shared.Name ?? empty,
                            shared.EntryType == SharedEntryType.Weather ? AppStrings.Arguments_SharedMessage_Id : AppStrings.Arguments_SharedMessage_For,
                            shared.Target ?? empty, shared.Author ?? empty);
            var text = BbCodeText.Strip(description + "\n\n" + (saveable ? AppStrings.Arguments_Shared_ShouldApplyOrSave : AppStrings.Arguments_Shared_ShouldApply));

            if (TestChoice != null) {
                Console.WriteLine($"[shared] asked: {text.Replace('\n', ' ')} → {TestChoice}");
                return Enum.TryParse<Choice>(TestChoice, true, out var c) ? c : Choice.Cancel;
            }

            var choice = Choice.Cancel;
            var dialog = new DialogWindow((shared.EntryType.GetDescription() ?? shared.EntryType.ToString()).ToTitle(), text);
            void Button(string label, Choice value, bool isDefault = false) => dialog.AddButton(label, () => {
                choice = value;
                dialog.Close();
            }, isDefault);
            if (applyable && saveable) {
                Button(appliableWithoutSaving ? AppStrings.Arguments_Shared_ApplyAndSave : AppStrings.Arguments_Shared_SaveAndApply, Choice.ApplyAndSave, true);
            }
            if (appliableWithoutSaving && applyable) {
                Button(saveable ? AppStrings.Arguments_Shared_ApplyOnly : AppStrings.Arguments_Shared_Apply, Choice.Apply, !saveable);
            }
            if (saveable) {
                Button(applyable && appliableWithoutSaving ? AppStrings.Arguments_Shared_SaveOnly : "Save", Choice.Save, !applyable);
            }
            if (additionalButton != null) Button(additionalButton, Choice.Extra);
            dialog.AddButton("Cancel", () => dialog.Close(), isCancel: true);
            dialog.ShowModalBlocking(MainWindow.Instance);
            return choice;
        }
    }
}
