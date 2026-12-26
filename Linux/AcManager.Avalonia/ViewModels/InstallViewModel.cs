using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.ContentInstallation;
using Avalonia.Data.Converters;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>Content installation through CM’s ContentInstallationManager: scan a source, confirm, install.</summary>
    public sealed class InstallViewModel {
        public ContentInstallationManager Manager => ContentInstallationManager.Instance;

        public static readonly IValueConverter StateText = new FuncValueConverter<ContentInstallationEntryState, string>(x => x switch {
            ContentInstallationEntryState.Loading => "Reading…",
            ContentInstallationEntryState.PasswordRequired => "Password required",
            ContentInstallationEntryState.WaitingForConfirmation => "Found — choose what to install",
            _ => "Finished"
        });

        public static readonly IValueConverter IsLoading = new FuncValueConverter<ContentInstallationEntryState, bool>(
                x => x == ContentInstallationEntryState.Loading);

        public static readonly IValueConverter IsNotFinished = new FuncValueConverter<ContentInstallationEntryState, bool>(
                x => x != ContentInstallationEntryState.Finished);

        /// <summary>Adds sources (archives or folders); each is scanned and waits for confirmation.</summary>
        public static void Add(IEnumerable<string> sources) {
            foreach (var source in sources.Where(x => !string.IsNullOrWhiteSpace(x))) {
                AddAsync(source).Ignore();
            }
        }

        private static async Task AddAsync(string source) {
            try {
                await ContentInstallationManager.Instance.InstallAsync(source, AddInstallMode.ForceNewTask,
                        ContentInstallationParams.DefaultWithoutExecutables);
            } catch (System.Exception e) {
                NonfatalError.Notify("Can’t install content", e);
            }
        }
    }
}
