using System.Linq;
using AcManager.Avalonia.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FirstFloor.ModernUI.Dialogs;

namespace AcManager.Avalonia.Views {
    public partial class InstallPage : UserControl {
        public InstallPage() {
            InitializeComponent();
        }

        private async void OnAddFiles(object sender, RoutedEventArgs e) {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                Title = "Content to install", AllowMultiple = true,
                FileTypeFilter = new[] {
                    new FilePickerFileType("Archives") { Patterns = new[] { "*.zip", "*.rar", "*.7z", "*.tar", "*.gz", "*.tgz", "*.bz2", "*.xz" } },
                    FilePickerFileTypes.All
                }
            });
            InstallViewModel.Add(files.Select(x => x.TryGetLocalPath()));
        }

        /// <summary>CM downloads it (its loaders handle file-hosting sites), then scans it like an archive.</summary>
        private async void OnAddLink(object sender, RoutedEventArgs e) {
            var links = await Prompt.ShowAsync("Download link (several: one per line or separated by spaces):", "Install from a link", "",
                    "https://…");
            if (string.IsNullOrWhiteSpace(links)) return;
            InstallViewModel.Add(links.Split(new[] { ' ', '\n', '\r', '\t' }, System.StringSplitOptions.RemoveEmptyEntries)
                    .Where(x => x.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase)
                            || x.StartsWith("https://", System.StringComparison.OrdinalIgnoreCase)));
        }

        private async void OnAddFolder(object sender, RoutedEventArgs e) {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Folder to install from", AllowMultiple = true });
            InstallViewModel.Add(folders.Select(x => x.TryGetLocalPath()));
        }
    }
}
