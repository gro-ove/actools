using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Avalonia.Views;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using FirstFloor.ModernUI.Windows;
using MessageBoxResult = System.Windows.MessageBoxResult;

namespace AcManager.Avalonia.Platform {
    /// <summary>Content Manager’s dialogs, pickers, notifications and progress, shown with Avalonia.</summary>
    public sealed class AvaloniaUiHost : IUiHost {
        private readonly MainWindow _window;

        public AvaloniaUiHost(MainWindow window) {
            _window = window;
        }

        private Window Owner => _window.IsVisible ? _window : null;

        public MessageBoxResult ShowMessage(string text, string title, IReadOnlyList<MessageDialogChoice> buttons, DoNotAskAgain doNotAskAgain) {
            var result = buttons.FirstOrDefault(x => x.IsCancel)?.Result ?? MessageBoxResult.None;
            var dialog = new DialogWindow(title, text);

            CheckBox checkBox = null;
            if (doNotAskAgain != null) {
                checkBox = new CheckBox { Content = doNotAskAgain.Label };
                dialog.AddContent(checkBox);
            }

            for (var i = 0; i < buttons.Count; i++) {
                var choice = buttons[i];
                dialog.AddButton(choice.Label, () => {
                    result = choice.Result;
                    dialog.Close();
                }, i == 0, choice.IsCancel);
            }

            dialog.ShowModalBlocking(Owner);
            if (doNotAskAgain != null) doNotAskAgain.Checked = checkBox.IsChecked == true;
            return result;
        }

        public void ShowError(string title, string text, NonfatalErrorEntry entry) {
            _window.Notify(BbCodeText.Strip(title), BbCodeText.Strip(text), NotificationType.Error);
        }

        public void ShowFatalError(string header, string message, string stackTrace) {
            var dialog = new DialogWindow(header, message, 720);
            dialog.AddContent(new Expander {
                Header = "Details",
                Content = new SelectableTextBlock { Text = stackTrace, FontFamily = "monospace", FontSize = 11 }
            });
            dialog.AddButton("Close", dialog.Close, true, true);
            dialog.ShowModalBlocking(Owner);
        }

        public void ShowNonfatalErrors(IReadOnlyList<NonfatalErrorEntry> errors) {
            var dialog = new DialogWindow("Recent errors", errors.Count == 0 ? "No errors." : null, 720);
            foreach (var error in errors) {
                dialog.AddContent(new StackPanel {
                    Spacing = 2,
                    Children = {
                        new TextBlock { Text = BbCodeText.Strip(error.DisplayName), FontWeight = global::Avalonia.Media.FontWeight.SemiBold },
                        new SelectableTextBlock {
                            Text = string.Join(Environment.NewLine, new[] { error.Commentary, error.Exception?.Message }.Where(x => !string.IsNullOrEmpty(x))),
                            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                            Opacity = 0.7
                        }
                    }
                });
            }
            dialog.AddButton("Close", dialog.Close, true, true);
            dialog.ShowModalBlocking(Owner);
        }

        public void NavigateLink(Uri uri) {
            try {
                var target = uri.IsFile ? uri.LocalPath : uri.ToString();
                using var _ = Process.Start(new ProcessStartInfo("xdg-open", target) { UseShellExecute = false });
            } catch (Exception e) {
                Logging.Warning($"Can’t open {uri}: {e.Message}");
            }
        }

        public void SetTaskbarProgress(TaskbarState state, double value) {
            _window.SetTaskbarProgress(state, value);
        }

        public Task<string> ShowPromptAsync(PromptRequest request, CancellationToken cancellation) {
            var tcs = new TaskCompletionSource<string>();
            var dialog = new DialogWindow(request.Title, request.Description);
            var textBox = new TextBox {
                Text = request.DefaultValue ?? "",
                Watermark = request.Placeholder,
                AcceptsReturn = request.Multiline,
                TextWrapping = request.Multiline ? global::Avalonia.Media.TextWrapping.Wrap : global::Avalonia.Media.TextWrapping.NoWrap,
                MinHeight = request.Multiline ? 120 : 0,
                MinWidth = 360,
                MaxLength = request.MaxLength > 0 ? request.MaxLength : 0,
                PasswordChar = request.PasswordMode ? '•' : default
            };
            dialog.AddContent(textBox);
            if (!string.IsNullOrEmpty(request.Comment)) {
                dialog.AddContent(new TextBlock { Text = BbCodeText.Strip(request.Comment), Opacity = 0.7, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
            }

            var ok = dialog.AddButton("OK", async () => {
                var value = textBox.Text ?? "";
                if (request.Required && string.IsNullOrWhiteSpace(value)) return;
                if (request.VerificationCallback != null) {
                    var error = await request.VerificationCallback(value);
                    if (error != null) {
                        _window.Notify("Invalid value", error, NotificationType.Warning);
                        return;
                    }
                }
                tcs.TrySetResult(value);
                dialog.Close();
            }, true);
            dialog.AddButton("Cancel", dialog.Close, false, true);
            dialog.Closed += (s, e) => tcs.TrySetResult(null);
            dialog.Opened += (s, e) => {
                textBox.Focus();
                textBox.SelectAll();
            };
            cancellation.Register(() => Dispatcher.UIThread.Post(dialog.Close));

            if (Owner != null) dialog.ShowDialog(Owner);
            else dialog.Show();
            return tcs.Task;
        }

        public string[] PickFiles(FilePickerRequest request) {
            var storage = _window.StorageProvider;
            var task = PickFilesAsync(storage, request);
            if (!task.IsCompleted) {
                using var done = new CancellationTokenSource();
                task.ContinueWith(_ => done.Cancel(), TaskScheduler.Default);
                Dispatcher.UIThread.MainLoop(done.Token);
            }
            return task.Result;
        }

        private static async Task<string[]> PickFilesAsync(IStorageProvider storage, FilePickerRequest request) {
            var start = request.InitialDirectory != null ? await storage.TryGetFolderFromPathAsync(request.InitialDirectory) : null;
            var types = request.Filters.Count == 0 ? null : request.Filters
                    .Select(x => new FilePickerFileType(x.ShortName) { Patterns = x.Filter.Split(';').Select(y => y.Trim()).ToList() }).ToList();
            switch (request.Mode) {
                case FilePickerMode.Folder: {
                    var result = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = request.Title, SuggestedStartLocation = start });
                    return result.Count == 0 ? null : result.Select(x => x.TryGetLocalPath()).Where(x => x != null).ToArray();
                }
                case FilePickerMode.Save: {
                    var result = await storage.SaveFilePickerAsync(new FilePickerSaveOptions {
                        Title = request.Title,
                        SuggestedStartLocation = start,
                        SuggestedFileName = request.FileName,
                        DefaultExtension = request.DefaultExtension,
                        FileTypeChoices = types
                    });
                    var path = result?.TryGetLocalPath();
                    return path == null ? null : new[] { path };
                }
                default: {
                    var result = await storage.OpenFilePickerAsync(new FilePickerOpenOptions {
                        Title = request.Title,
                        SuggestedStartLocation = start,
                        AllowMultiple = request.Mode == FilePickerMode.OpenMultiple,
                        FileTypeFilter = types
                    });
                    return result.Count == 0 ? null : result.Select(x => x.TryGetLocalPath()).Where(x => x != null).ToArray();
                }
            }
        }

        public void ShowToast(string title, string message, Action click) {
            _window.Notify(title, message, NotificationType.Information, click);
        }

        public void ShowWaiting(WaitingDialog dialog) => _window.ShowWaiting(dialog);

        public void HideWaiting(WaitingDialog dialog) => _window.HideWaiting(dialog);

        public void OpenPage(Uri uri, string title) {
            _window.Notify(title ?? "Not available yet", "This part of Content Manager isn’t in the Linux version yet.", NotificationType.Warning);
        }
    }
}
