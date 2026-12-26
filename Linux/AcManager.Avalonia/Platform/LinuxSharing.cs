using System;
using System.Text;
using System.Threading.Tasks;
using AcManager.Avalonia.Views;
using AcManager.Tools.Helpers;
using AcManager.Tools.Miscellaneous;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Windows.Controls;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s SharingUiHelper: uploads a preset, setup or filter to CM’s sharing service (the same one as on Windows, so
    /// the link opens in CM anywhere), after the questions CM asks (name, custom ID, a last check), then copies the
    /// link and shows it. Settings → content manager → sharing has CM’s options.
    /// </summary>
    public static class LinuxSharing {
        private static bool _inProcess;

        /// <summary>For tests: answers the questions and stops before uploading, printing what would be shared.</summary>
        internal static bool DryRun;

        public static void Initialize() {
            if (SharingHelper.Instance == null) SharingHelper.Initialize();
        }

        public static Task ShareAsync(SharedEntryType type, string defaultName, string target, string data) {
            return ShareAsync(type, defaultName, target, Encoding.UTF8.GetBytes(data));
        }

        public static async Task ShareAsync(SharedEntryType type, string defaultName, string target, byte[] data) {
            if (_inProcess) return;
            _inProcess = true;
            try {
                Initialize();
                var contentName = defaultName;
                if (!SettingsHolder.Sharing.ShareWithoutName && type != SharedEntryType.Results && !DryRun) {
                    contentName = await Prompt.ShowAsync("Name of shared entry:", "Share", defaultName ?? string.Empty, "None", maxLength: 60);
                    if (contentName == null) return; // cancelled
                    if (string.IsNullOrWhiteSpace(contentName)) contentName = null;
                }

                string id = null;
                if (SettingsHolder.Sharing.CustomIds && type != SharedEntryType.Results && !DryRun) {
                    id = (await Prompt.ShowAsync("Custom ID:", "Share", "", "None", maxLength: 200))?.Trim();
                    if (id == null) return; // cancelled
                    if (string.IsNullOrWhiteSpace(id)) id = null;
                }

                var authorName = SettingsHolder.Sharing.ShareAnonymously ? null : SettingsHolder.Sharing.SharingName;
                var description = type.GetDescription() ?? type.ToString();
                if (DryRun) {
                    Console.WriteLine($"[share] would upload {description}: name “{contentName}”, for “{target}”, by “{authorName}”, {data.Length} bytes");
                    Console.WriteLine("[share] " + Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, 200)).Replace('\n', ' '));
                    return;
                }
                if (SettingsHolder.Sharing.VerifyBeforeSharing && type != SharedEntryType.Results
                        && ModernDialog.ShowMessage($"Share {description} “{contentName ?? "?"}” as {authorName ?? "?"}? Anyone with the link will be able to see it.",
                                "Share", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) {
                    return;
                }

                string link;
                using (var waiting = new WaitingDialog()) {
                    waiting.Report("Sharing…");
                    link = await SharingHelper.ShareAsync(type, contentName, target, data, id, waiting.CancellationToken);
                    if (link == null) return;
                }
                await ShowSharedAsync(description, link);
            } catch (Exception e) {
                NonfatalError.Notify($"Can’t share {type.GetDescription()}", "Make sure the internet connection works.", e);
            } finally {
                _inProcess = false;
            }
        }

        private static async Task ShowSharedAsync(string type, string link) {
            var clipboard = TopLevel.GetTopLevel(MainWindow.Instance)?.Clipboard;
            var copied = false;
            if (SettingsHolder.Sharing.CopyLinkToClipboard && clipboard != null) {
                try {
                    await global::Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, link);
                    copied = true;
                } catch (Exception e) {
                    Logging.Warning(e);
                }
            }

            if (SettingsHolder.Sharing.ShowSharedDialog) {
                var dialog = new DialogWindow(type, copied ? $"Link has been copied to the clipboard:\n{link}" : $"Here is the link:\n{link}");
                if (!copied && clipboard != null) {
                    dialog.AddButton("Copy link to the clipboard", async () => {
                        await global::Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, link);
                        dialog.Close();
                    }, true);
                }
                dialog.AddButton("Open link in browser", () => {
                    WindowsHelper.ViewInBrowser(link + "#noauto");
                    dialog.Close();
                }, copied);
                dialog.AddButton("Close", () => dialog.Close(), isCancel: true);
                dialog.ShowModalBlocking(MainWindow.Instance);
            } else {
                MainWindow.Instance?.Notify(type, copied ? "Link has been copied to the clipboard" : link, NotificationType.Success,
                        () => WindowsHelper.ViewInBrowser(link + "#noauto"));
            }
        }
    }
}
