namespace Microsoft.Win32 {
    /// <summary>Linux stand-in for WPF’s FileDialogCustomPlace: a folder to offer in file dialogs’ sidebar.</summary>
    public sealed class FileDialogCustomPlace {
        public FileDialogCustomPlace(string path) {
            Path = path;
        }

        public FileDialogCustomPlace(System.Guid knownFolder) {
            KnownFolder = knownFolder;
        }

        public string Path { get; }

        public System.Guid KnownFolder { get; }
    }
}
