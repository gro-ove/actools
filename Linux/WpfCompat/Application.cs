using System.Windows.Threading;

namespace System.Windows {
    /// <summary>
    /// Linux stand-in for the parts of WPF’s Application the shared code uses: Application.Current, its Dispatcher
    /// and Shutdown(). The Linux UI creates one (or a subclass) on startup; command-line tools may leave it null.
    /// </summary>
    public class Application {
        public static Application Current { get; private set; }

        public Application() {
            Current = this;
        }

        public Dispatcher Dispatcher => Dispatcher.Main;

        public Window MainWindow { get; set; }

        public ShutdownMode ShutdownMode { get; set; }

        /// <summary>Raised by Shutdown(); the UI hooks it to actually close.</summary>
        public event EventHandler<int> ShutdownRequested;

        public void Shutdown() => Shutdown(0);

        public virtual void Shutdown(int exitCode) {
            if (ShutdownRequested != null) ShutdownRequested.Invoke(this, exitCode);
            else {
                OnExit(exitCode);
                Environment.Exit(exitCode);
            }
        }

        /// <summary>Raised when the app is about to exit; the UI calls <see cref="OnExit"/> when it closes.</summary>
        public event ExitEventHandler Exit;

        public void OnExit(int exitCode) {
            Exit?.Invoke(this, new ExitEventArgs(exitCode));
        }

        /// <summary>App-wide resources (brushes, colours) the UI theme publishes for non-visual code.</summary>
        public Collections.Generic.Dictionary<object, object> Resources { get; } = new Collections.Generic.Dictionary<object, object>();

        public object TryFindResource(object key) {
            return key != null && Resources.TryGetValue(key, out var value) ? value : null;
        }

        public object FindResource(object key) {
            return TryFindResource(key) ?? throw new ResourceReferenceKeyNotFoundException($"Resource {key} not found", key);
        }
    }

    public class ExitEventArgs : EventArgs {
        public ExitEventArgs(int applicationExitCode) {
            ApplicationExitCode = applicationExitCode;
        }

        public int ApplicationExitCode { get; set; }
    }

    public delegate void ExitEventHandler(object sender, ExitEventArgs e);

    public class ResourceReferenceKeyNotFoundException : InvalidOperationException {
        public ResourceReferenceKeyNotFoundException(string message, object key) : base(message) {
            Key = key;
        }

        public object Key { get; }
    }

    public enum ShutdownMode {
        OnLastWindowClose,
        OnMainWindowClose,
        OnExplicitShutdown
    }

    /// <summary>Placeholder so APIs with an optional “owner window” parameter keep their signatures.</summary>
    public class Window {
        public string Title { get; set; }
        public Window Owner { get; set; }
        public bool IsActive { get; set; }
        public bool IsVisible { get; set; }
    }

    public enum MessageBoxResult {
        None = 0,
        OK = 1,
        Cancel = 2,
        Yes = 6,
        No = 7
    }

    public enum MessageBoxButton {
        OK = 0,
        OKCancel = 1,
        YesNoCancel = 3,
        YesNo = 4
    }

    public enum MessageBoxImage {
        None = 0,
        Hand = 16,
        Stop = 16,
        Error = 16,
        Question = 32,
        Exclamation = 48,
        Warning = 48,
        Asterisk = 64,
        Information = 64
    }

    public enum Visibility : byte {
        Visible,
        Hidden,
        Collapsed
    }
}

namespace System.Windows.Interop {
    /// <summary>There are no HWNDs on Linux; the handle is always zero.</summary>
    public sealed class WindowInteropHelper {
        public WindowInteropHelper(Window window) {
            Owner = window;
        }

        public Window Owner { get; }
        public IntPtr Handle => IntPtr.Zero;
        public IntPtr EnsureHandle() => IntPtr.Zero;
    }
}
