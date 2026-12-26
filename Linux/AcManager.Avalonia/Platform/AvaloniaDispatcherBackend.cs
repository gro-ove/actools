using System;
using System.Threading;
using Avalonia.Threading;
using WpfPriority = System.Windows.Threading.DispatcherPriority;

namespace AcManager.Avalonia.Platform {
    /// <summary>Runs work queued through CM’s dispatcher stand-in on Avalonia’s UI thread.</summary>
    public sealed class AvaloniaDispatcherBackend : System.Windows.Threading.IDispatcherBackend {
        public AvaloniaDispatcherBackend() {
            Thread = Thread.CurrentThread;
        }

        public Thread Thread { get; }

        public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

        public void Post(Action action, WpfPriority priority) {
            Dispatcher.UIThread.Post(action, Convert(priority));
        }

        private static DispatcherPriority Convert(WpfPriority priority) {
            switch (priority) {
                case WpfPriority.Send:
                    return DispatcherPriority.Send;
                case WpfPriority.Normal:
                case WpfPriority.DataBind:
                    return DispatcherPriority.Normal;
                case WpfPriority.Render:
                    return DispatcherPriority.Render;
                case WpfPriority.Loaded:
                    return DispatcherPriority.Loaded;
                case WpfPriority.Input:
                    return DispatcherPriority.Input;
                case WpfPriority.Background:
                    return DispatcherPriority.Background;
                case WpfPriority.ContextIdle:
                    return DispatcherPriority.ContextIdle;
                case WpfPriority.ApplicationIdle:
                    return DispatcherPriority.ApplicationIdle;
                case WpfPriority.SystemIdle:
                    return DispatcherPriority.SystemIdle;
                default:
                    return DispatcherPriority.Background;
            }
        }
    }
}
