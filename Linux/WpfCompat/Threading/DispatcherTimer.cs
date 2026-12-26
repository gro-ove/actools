using System.Threading;

namespace System.Windows.Threading {
    /// <summary>Linux stand-in for WPF’s DispatcherTimer: ticks are raised on the dispatcher’s thread.</summary>
    public class DispatcherTimer {
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherPriority _priority;
        private Timer _timer;
        private TimeSpan _interval;
        private bool _isEnabled;

        public DispatcherTimer() : this(DispatcherPriority.Background) { }

        public DispatcherTimer(DispatcherPriority priority) : this(priority, Dispatcher.CurrentDispatcher) { }

        public DispatcherTimer(DispatcherPriority priority, Dispatcher dispatcher) {
            _priority = priority;
            _dispatcher = dispatcher ?? Dispatcher.CurrentDispatcher;
        }

        public DispatcherTimer(TimeSpan interval, DispatcherPriority priority, EventHandler callback, Dispatcher dispatcher)
                : this(priority, dispatcher) {
            Interval = interval;
            Tick += callback;
            IsEnabled = true;
        }

        public Dispatcher Dispatcher => _dispatcher;

        public object Tag { get; set; }

        public event EventHandler Tick;

        public TimeSpan Interval {
            get => _interval;
            set {
                _interval = value;
                if (_isEnabled) Restart();
            }
        }

        public bool IsEnabled {
            get => _isEnabled;
            set {
                if (value == _isEnabled) return;
                _isEnabled = value;
                if (value) Restart();
                else Halt();
            }
        }

        public void Start() => IsEnabled = true;

        public void Stop() => IsEnabled = false;

        private void Restart() {
            Halt();
            var period = _interval <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : _interval;
            _timer = new Timer(_ => _dispatcher.InvokeAsync(() => {
                if (_isEnabled) Tick?.Invoke(this, EventArgs.Empty);
            }, _priority), null, period, period);
        }

        private void Halt() {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
