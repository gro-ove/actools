using System;
using System.IO;
using System.Linq;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Dialogs {
    // Linux version of the FileRelatedDialogs class from Dialogs/FileRelatedDialogs.cs (the parameter classes in
    // that file are shared). Remembers folders under the same keys, and lets UiHost show the actual picker.
    public static class FileRelatedDialogs {
        private static FilePickerRequest CreateRequest(FileDialogParamsBase p, FilePickerMode mode, string currentFilename) {
            var key = p.ActualSaveKey;
            var request = new FilePickerRequest {
                Mode = mode,
                Title = p.Title,
                Filters = p.GetFilters().ToList(),
                DefaultExtension = p.DetaultExtension ?? p.Filters.FirstOrDefault()?.BaseExtension,
                InitialDirectory = key == null ? p.InitialDirectory : ValuesStorage.Get(key, p.InitialDirectory),
                FileName = p.DefaultFileName,
                Places = p.CustomPlaces.Select(x => x.Path).Where(x => x != null).ToList(),
                CheckFileExists = (p as OpenDialogParams)?.CheckFileExists ?? false,
                OverwritePrompt = (p as SaveDialogParams)?.OverwritePrompt ?? false,
            };

            if (currentFilename != null) {
                request.InitialDirectory = Path.GetDirectoryName(currentFilename) ?? "";
                request.FileName = Path.GetFileNameWithoutExtension(currentFilename);
            }
            return request;
        }

        [CanBeNull]
        private static string[] Pick(FileDialogParamsBase p, FilePickerMode mode, string currentFilename) {
            try {
                var request = CreateRequest(p, mode, currentFilename);
                var result = ActionExtension.InvokeInMainThread(() => UiHost.Current.PickFiles(request));
                if (result == null || result.Length == 0) return null;

                var key = p.ActualSaveKey;
                if (key != null) {
                    ValuesStorage.Set(key, Path.GetDirectoryName(result[0]));
                }

                if (mode == FilePickerMode.Save && p is SaveDialogParams s && s.AddExtension && request.DefaultExtension != null
                        && Path.GetExtension(result[0]).Length == 0) {
                    result[0] += request.DefaultExtension.StartsWith(".") ? request.DefaultExtension : "." + request.DefaultExtension;
                }
                return result;
            } catch (Exception e) {
                NonfatalError.NotifyBackground("Can’t use file dialog properly", e);
                return null;
            }
        }

        [CanBeNull]
        public static string Open([NotNull] OpenDialogParams p, string currentFilename = null) {
            return Pick(p, FilePickerMode.Open, currentFilename)?[0];
        }

        [CanBeNull]
        public static string[] OpenMultiple([NotNull] OpenDialogParams p, string currentFilename = null) {
            return Pick(p, FilePickerMode.OpenMultiple, currentFilename);
        }

        [CanBeNull]
        public static string Save([NotNull] SaveDialogParams p, string currentFilename = null) {
            return Pick(p, FilePickerMode.Save, currentFilename)?[0];
        }
    }
}
