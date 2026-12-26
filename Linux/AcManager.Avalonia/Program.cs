using System;
using Avalonia;

namespace AcManager.Avalonia {
    internal static class Program {
        /// <summary>Files and acmanager:// links given at start, handled once the content has loaded.</summary>
        public static string[] StartupArguments { get; private set; } = new string[0];

        [STAThread]
        public static int Main(string[] args) {
            // A Content Manager is open already: it gets the arguments (or just comes forward). Screenshot runs used for
            // testing always start their own instance.
            var singleInstance = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT"));
            if (singleInstance && Platform.SingleInstance.TrySend(args)) return 0;
            StartupArguments = args;
            if (singleInstance) {
                Platform.SingleInstance.Listen(received => global::Avalonia.Threading.Dispatcher.UIThread.Post(async () => {
                    Views.MainWindow.Instance?.BringToFront();
                    await Platform.LinuxArgumentsHandler.ProcessAsync(received);
                }));
            }
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp() {
            var builder = AppBuilder.Configure<App>()
                                    .UsePlatformDetect()
                                    .WithInterFont()
                                    .LogToTrace();
            // Screenshots render the main window only: draw popups (flyouts, menus) inside it so they show up.
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT"))) {
                builder = builder.With(new X11PlatformOptions { OverlayPopups = true });
            }
            return builder;
        }
    }
}
