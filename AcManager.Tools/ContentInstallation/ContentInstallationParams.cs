using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Tools.Miscellaneous;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using JetBrains.Annotations;

namespace AcManager.Tools.ContentInstallation {
    public class ContentInstallationParams {
        public static readonly ContentInstallationParams DefaultWithExecutables = new ContentInstallationParams(true);
        public static readonly ContentInstallationParams DefaultWithoutExecutables = new ContentInstallationParams(false);

        public ContentInstallationParams(bool allowExecutables) {
            AllowExecutables = allowExecutables;
        }

        public bool AllowExecutables { get; }

        [CanBeNull]
        public string CarId { get; set; }

        [CanBeNull]
        public string FallbackId { get; set; }

        [CanBeNull]
        public string Checksum { get; set; }

        [CanBeNull]
        public string DisplayName { get; set; }

        [CanBeNull]
        public string ForcedFileName { get; set; }

        [CanBeNull]
        public string InformationUrl { get; set; }

        [CanBeNull]
        public string Version { get; set; }

        /// <summary>
        /// Specifies which content this installation was started for, so its progress could be shown next to the thing requiring
        /// that content. Use <see cref="GetContentKey"/> to get a value.
        /// </summary>
        [CanBeNull]
        public string ContentKey { get; set; }

        [NotNull]
        public static string GetContentKey(CupContentType type, [NotNull] string id) {
            return $@"{type.CupID()}:{id.ToLowerInvariant()}";
        }

        // CUP-related
        public CupContentType? CupType { get; set; }

        [CanBeNull]
        public string[] IdsToUpdate { get; set; }

        [CanBeNull]
        public string Author { get; set; }

        public bool PreferCleanInstallation { get; set; }

        public bool SyncDetails { get; set; }
        
        public bool UseSteamAuth { get; set; }

        public async Task PostInstallation(IProgress<AsyncProgressEntry> progress, CancellationToken token) {
            if (!CupType.HasValue || IdsToUpdate == null) return;

            var manager = CupClient.Instance?.GetAssociatedManager(CupType.Value, false);
            if (manager == null) return;

            // TODO: Make it firmer
            progress.Report(new AsyncProgressEntry(ToolsStrings.ContentInstallationParams_SyncingVersions, 0.9999));
            await Task.Delay(1000);
            foreach (var cupSupportedObject in IdsToUpdate.Select(x => manager.GetObjectById(x) as ICupSupportedObject).NonNull()) {
                Logging.Debug($"Set values: {cupSupportedObject}={Version}");
                cupSupportedObject.SetValues(Author, InformationUrl, Version);
            }
        }
    }
}