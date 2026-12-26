using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using FirstFloor.ModernUI.Helpers;

namespace FirstFloor.ModernUI.Platform {
    /// <summary>
    /// Text fallback for dialogs: prints messages to stderr and, when stdin is a terminal, asks for a choice.
    /// Without a terminal, questions get the cancel answer so nothing destructive happens by accident.
    /// </summary>
    public class ConsoleUiHost : IUiHost {
        public bool Interactive { get; set; } = !Console.IsInputRedirected;

        private static string StripBbCode(string text) => BbCodeText.Strip(text);

        public MessageBoxResult ShowMessage(string text, string title, IReadOnlyList<MessageDialogChoice> buttons, DoNotAskAgain doNotAskAgain) {
            Console.Error.WriteLine();
            if (!string.IsNullOrEmpty(title)) Console.Error.WriteLine($"== {StripBbCode(title)} ==");
            Console.Error.WriteLine(StripBbCode(text));

            var cancel = buttons.FirstOrDefault(x => x.IsCancel)?.Result
                    ?? buttons.LastOrDefault()?.Result ?? MessageBoxResult.None;
            if (buttons.Count <= 1 || !Interactive) {
                if (buttons.Count > 1) Console.Error.WriteLine($"(no terminal, answering “{buttons.First(x => x.Result == cancel).Label}”)");
                return buttons.Count == 1 ? buttons[0].Result : cancel;
            }

            for (var i = 0; i < buttons.Count; i++) {
                Console.Error.WriteLine($"  {i + 1}) {StripBbCode(buttons[i].Label)}{(i == 0 ? " (default)" : "")}");
            }

            while (true) {
                Console.Error.Write("> ");
                var line = Console.ReadLine();
                if (line == null) return cancel;
                if (line.Trim().Length == 0) return buttons[0].Result;
                if (int.TryParse(line.Trim(), out var n) && n >= 1 && n <= buttons.Count) {
                    if (doNotAskAgain != null) {
                        Console.Error.Write($"{doNotAskAgain.Label} [y/N] ");
                        doNotAskAgain.Checked = Console.ReadLine()?.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase) == true;
                    }
                    return buttons[n - 1].Result;
                }
            }
        }

        public void ShowError(string title, string text, NonfatalErrorEntry entry) {
            Console.Error.WriteLine($"\n== {title} ==\n{StripBbCode(text)}");
            foreach (var solution in entry.Solutions) {
                Console.Error.WriteLine($"  Possible fix: {solution.DisplayName}");
            }
        }

        public void ShowFatalError(string header, string message, string stackTrace) {
            Console.Error.WriteLine($"\n== {header} ==\n{message}\n{stackTrace}");
        }

        public void NavigateLink(Uri uri) {
            try {
                var target = uri.IsFile ? uri.LocalPath : uri.ToString();
                using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open", target) { UseShellExecute = false });
            } catch (Exception e) {
                Console.Error.WriteLine($"Can’t open {uri}: {e.Message}");
            }
        }

        public void ShowToast(string title, string message, Action click) {
            Console.Error.WriteLine($"[{title}] {message}");
        }

        public void ShowWaiting(FirstFloor.ModernUI.Dialogs.WaitingDialog dialog) {
            Console.Error.WriteLine(dialog.Message ?? dialog.Title ?? "Please wait…");
            dialog.PropertyChanged += OnWaitingChanged;
        }

        public void HideWaiting(FirstFloor.ModernUI.Dialogs.WaitingDialog dialog) {
            dialog.PropertyChanged -= OnWaitingChanged;
        }

        private static void OnWaitingChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(FirstFloor.ModernUI.Dialogs.WaitingDialog.Message)
                    && sender is FirstFloor.ModernUI.Dialogs.WaitingDialog { Message: { } message }) {
                Console.Error.WriteLine(message);
            }
        }

        public void OpenPage(Uri uri, string title) {
            Console.Error.WriteLine($"“{title ?? uri.OriginalString}” needs the graphical interface");
        }

        public void SetTaskbarProgress(FirstFloor.ModernUI.Windows.TaskbarState state, double value) { }

        public void ShowNonfatalErrors(IReadOnlyList<NonfatalErrorEntry> errors) {
            foreach (var entry in errors) {
                Console.Error.WriteLine($"* {entry.DisplayName}{(entry.Exception == null ? "" : ": " + entry.Exception.Message)}");
            }
        }

        public async System.Threading.Tasks.Task<string> ShowPromptAsync(FirstFloor.ModernUI.Dialogs.PromptRequest request,
                System.Threading.CancellationToken cancellation) {
            Console.Error.WriteLine();
            if (!string.IsNullOrEmpty(request.Title)) Console.Error.WriteLine($"== {StripBbCode(request.Title)} ==");
            if (!Interactive) {
                Console.Error.WriteLine($"{StripBbCode(request.Description)} (no terminal, cancelled)");
                return null;
            }

            while (!cancellation.IsCancellationRequested) {
                Console.Error.Write($"{StripBbCode(request.Description)}{(string.IsNullOrEmpty(request.DefaultValue) ? "" : $" [{request.DefaultValue}]")} ");
                var line = Console.ReadLine();
                if (line == null) return null;
                var value = line.Length == 0 ? request.DefaultValue : line;
                if (request.Required && string.IsNullOrWhiteSpace(value)) continue;
                if (request.SuggestionsFixed && request.Suggestions != null && !request.Suggestions.Contains(value)) {
                    Console.Error.WriteLine("Choose one of: " + string.Join(", ", request.Suggestions));
                    continue;
                }
                if (request.VerificationCallback != null) {
                    var error = await request.VerificationCallback(value);
                    if (error != null) {
                        Console.Error.WriteLine(error);
                        continue;
                    }
                }
                return value;
            }
            return null;
        }

        public string[] PickFiles(FilePickerRequest request) {
            if (!Interactive) return null;
            Console.Error.Write($"{request.Title ?? (request.Mode == FilePickerMode.Save ? "Save as" : "Open")}"
                    + $"{(request.InitialDirectory != null ? $" (in {request.InitialDirectory})" : "")}: ");
            var line = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(line)) return null;

            var paths = (request.Mode == FilePickerMode.OpenMultiple ? line.Split(';') : new[] { line })
                    .Select(x => x.Trim())
                    .Select(x => Path.IsPathRooted(x) || request.InitialDirectory == null ? x : Path.Combine(request.InitialDirectory, x))
                    .ToArray();
            if (request.CheckFileExists && paths.Any(x => !File.Exists(x))) return null;
            return paths;
        }
    }
}
