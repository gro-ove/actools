using System.Windows;
using FirstFloor.ModernUI.Dialogs;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Windows.Controls {
    /// <summary>
    /// Linux version of ModernDialog’s static message helpers (Windows/Controls/ModernDialog.cs). Custom dialogs are
    /// pages of the Linux UI; non-visual code only uses these.
    /// </summary>
    public static class ModernDialog {
        public static MessageBoxResult ShowMessage(string text, string title, MessageBoxButton button,
                MessageDialog.ShowMessageCallbacks doNotAskAgainLoadSave, Window owner = null) {
            return MessageDialog.Show(text, title, button, doNotAskAgainLoadSave, owner);
        }

        public static MessageBoxResult ShowMessage(string text, string title, MessageBoxButton button, Window owner = null) {
            return MessageDialog.Show(text, title, button, owner);
        }

        public static MessageBoxResult ShowMessage(string text, string title, MessageBoxButton button, [NotNull] string doNotAskAgainKey, Window owner = null) {
            return MessageDialog.Show(text, title, button, doNotAskAgainKey, owner);
        }

        public static MessageBoxResult ShowMessage(string text) {
            return ShowMessage(text, "", MessageBoxButton.OK);
        }
    }
}
