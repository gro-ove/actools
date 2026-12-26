using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;

namespace FirstFloor.ModernUI.Dialogs {
    // Linux version of Dialogs/ErrorMessage.cs: same message text, shown through UiHost. The “fix it” buttons
    // are the entry’s NonfatalErrorSolution commands, which the host offers.
    public static class ErrorMessage {
        public static string CustomErrorTitle { get; set; }

        private static string Colon => string.Format(UiStrings.ValueLabel_Format.TrimEnd(), "");

        public static void Show(NonfatalErrorEntry entry) {
            var text = (entry.Exception == null
                    ? $"{entry.DisplayName.TrimEnd('.')}."
                    : $"{entry.DisplayName.TrimEnd('.')}{Colon}\n\n[b][mono]{entry.Exception.Message}[/mono][/b]") +
                    (entry.Commentary == null ? "" : $"\n\n[i]{entry.Commentary}[/i]");
            ActionExtension.InvokeInMainThreadAsync(() => UiHost.Current.ShowError(CustomErrorTitle ?? UiStrings.Common_Oops, text, entry));
            entry.Unseen = false;
        }
    }
}
