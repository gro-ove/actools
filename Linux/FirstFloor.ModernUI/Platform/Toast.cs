using System;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Windows {
    /// <summary>Linux version of Toast (Windows/Toast.cs): desktop notifications through the UI host.</summary>
    public static class Toast {
        public static bool OptionFallbackMode = false;

        private static Action _defaultAction;

        public static void SetDefaultAction(Action defaultAction) {
            _defaultAction = defaultAction;
        }

        public static void Show(string title, string message, Action click = null) {
            ActionExtension.InvokeInMainThreadAsync(() => {
                try {
                    UiHost.Current.ShowToast(title.ToTitle(), message ?? "", click ?? _defaultAction);
                } catch (Exception e) {
                    Logging.Warning(e);
                }
            });
        }

        public static void Show(string title, string message, [NotNull] Uri icon, Action click = null) {
            Show(title, message, click);
        }
    }
}
