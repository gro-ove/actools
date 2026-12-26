using System;
using System.Windows;
using FirstFloor.ModernUI.Platform;

namespace FirstFloor.ModernUI.Windows {
    // Linux version of Windows/TaskbarProgress.cs: TaskbarService (shared) drives it; the UI host shows it.
    public enum TaskbarState {
        NoProgress = 0,
        Indeterminate = 0x1,
        Normal = 0x2,
        Error = 0x4,
        Paused = 0x8
    }

    internal class TaskbarProgress : IDisposable {
        private TaskbarState _state = TaskbarState.NoProgress;
        private double _value;

        public TaskbarProgress(Window window) { }

        public void Set(TaskbarState state) {
            _state = state;
            UiHost.Current.SetTaskbarProgress(_state, _value);
        }

        public void Set(double value) {
            _value = value;
            UiHost.Current.SetTaskbarProgress(_state, _value);
        }

        public void Set(TaskbarState state, double value) {
            _state = state;
            _value = value;
            UiHost.Current.SetTaskbarProgress(_state, _value);
        }

        public void Clear() => Set(TaskbarState.NoProgress, 0d);

        public void Dispose() => Clear();
    }
}
