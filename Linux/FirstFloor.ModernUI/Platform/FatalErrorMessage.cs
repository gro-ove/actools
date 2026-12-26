using System;
using System.Windows;
using FirstFloor.ModernUI.Platform;

namespace FirstFloor.ModernUI.Dialogs {
    // Linux version of Dialogs/FatalErrorMessage.cs. Not a window itself: ShowDialog() hands it to UiHost.
    public class FatalErrorMessage {
        public static string ErrorHeader { get; set; } = "ɿ(｡･ɜ･)ɾ";

        public string Message { get; set; }

        public string StackTrace { get; set; }

        public void ShowDialog() {
            UiHost.Current.ShowFatalError(ErrorHeader, Message ?? "", StackTrace ?? "");
        }

        public static void Restart() => _restartHelper?.Restart();

        public static void Exit() {
            var app = Application.Current;
            if (app == null) {
                Environment.Exit(0);
            } else {
                app.Shutdown();
            }
        }

        private static IAppRestartHelper _restartHelper;

        public static void Register(IAppRestartHelper helper) {
            _restartHelper = helper;
        }

        public interface IAppRestartHelper {
            void Restart();
        }
    }
}
