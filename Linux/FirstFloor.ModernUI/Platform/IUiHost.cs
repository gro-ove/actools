using System.Linq;
using System.Collections.Generic;
using System.Windows;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Platform {
    /// <summary>
    /// How the shared code’s dialogs are shown on Linux. MessageDialog, ErrorMessage, FatalErrorMessage and
    /// FileRelatedDialogs keep their Windows API and forward here. The Avalonia UI sets its own host on startup;
    /// until then (and in command-line tools) <see cref="ConsoleUiHost"/> is used.
    /// </summary>
    public interface IUiHost {
        /// <param name="buttons">Buttons in display order, the default first.</param>
        /// <param name="doNotAskAgain">Non-null when a “Don’t ask again” checkbox should be offered; set it to the choice.</param>
        MessageBoxResult ShowMessage([NotNull] string text, [CanBeNull] string title,
                [NotNull] IReadOnlyList<MessageDialogChoice> buttons, [CanBeNull] DoNotAskAgain doNotAskAgain);

        void ShowError([NotNull] string title, [NotNull] string text, [NotNull] NonfatalErrorEntry entry);

        void ShowFatalError([NotNull] string header, [NotNull] string message, [NotNull] string stackTrace);

        /// <summary>The list of recent non-fatal errors (the “View errors” window on Windows).</summary>
        void ShowNonfatalErrors([NotNull] IReadOnlyList<NonfatalErrorEntry> errors);

        /// <summary>Open a link that isn’t one of the app’s own commands (web pages, files, folders).</summary>
        void NavigateLink([NotNull] System.Uri uri);

        /// <summary>Progress shown on the app’s taskbar or dock icon; value is 0–1.</summary>
        void SetTaskbarProgress(FirstFloor.ModernUI.Windows.TaskbarState state, double value);

        /// <returns>The entered text, or null if cancelled.</returns>
        System.Threading.Tasks.Task<string> ShowPromptAsync([NotNull] PromptRequest request, System.Threading.CancellationToken cancellation);

        /// <returns>Selected paths, or null if cancelled.</returns>
        [CanBeNull]
        string[] PickFiles([NotNull] FilePickerRequest request);

        /// <summary>A desktop notification; <paramref name="click"/> runs if the user clicks it.</summary>
        void ShowToast([NotNull] string title, [NotNull] string message, [CanBeNull] System.Action click);

        /// <summary>Show a progress dialog (WaitingDialog); it raises PropertyChanged as its message and progress change.</summary>
        void ShowWaiting([NotNull] FirstFloor.ModernUI.Dialogs.WaitingDialog dialog);

        void HideWaiting([NotNull] FirstFloor.ModernUI.Dialogs.WaitingDialog dialog);

        /// <summary>Open one of the app’s own pages (a XAML page URI on Windows, like “/Pages/ContentTools/FilesCompressor.xaml?…”).</summary>
        void OpenPage([NotNull] System.Uri uri, [CanBeNull] string title);
    }

    public sealed class MessageDialogChoice {
        public MessageDialogChoice(MessageBoxResult result, [NotNull] string label, bool isCancel = false, bool isUac = false) {
            Result = result;
            Label = label;
            IsCancel = isCancel;
            IsUac = isUac;
        }

        public MessageBoxResult Result { get; }

        [NotNull]
        public string Label { get; }

        public bool IsCancel { get; }

        /// <summary>The action needs elevated rights (shows a shield on Windows).</summary>
        public bool IsUac { get; }
    }

    public sealed class DoNotAskAgain {
        public DoNotAskAgain([NotNull] string label) {
            Label = label;
        }

        [NotNull]
        public string Label { get; }

        public bool Checked { get; set; }
    }

    public enum FilePickerMode {
        Open,
        OpenMultiple,
        Save,
        Folder
    }

    public sealed class FilePickerRequest {
        public FilePickerMode Mode { get; set; }

        [CanBeNull]
        public string Title { get; set; }

        [CanBeNull]
        public string InitialDirectory { get; set; }

        [CanBeNull]
        public string FileName { get; set; }

        [CanBeNull]
        public string DefaultExtension { get; set; }

        [NotNull]
        public IReadOnlyList<DialogFilterPiece> Filters { get; set; } = new List<DialogFilterPiece>();

        [NotNull]
        public IReadOnlyList<string> Places { get; set; } = new List<string>();

        public bool CheckFileExists { get; set; }

        public bool OverwritePrompt { get; set; }
    }

    public static class UiHost {
        private static IUiHost _current;

        [NotNull]
        public static IUiHost Current {
            get {
                if (_current == null) Current = new ConsoleUiHost();
                return _current;
            }
            set {
                _current = value ?? throw new System.ArgumentNullException(nameof(value));
                // Plain WPF MessageBox calls in shared code go to the same place.
                MessageBox.Handler = (text, caption, button, icon) => MessageDialog.Show(text, caption, button);
                System.Windows.Forms.FolderBrowserDialog.Picker = (description, initial) => value.PickFiles(new FilePickerRequest {
                    Mode = FilePickerMode.Folder,
                    Title = description,
                    InitialDirectory = initial
                })?.FirstOrDefault();
            }
        }
    }
}
