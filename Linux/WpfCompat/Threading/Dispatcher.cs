using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace System.Windows.Threading {
    public enum DispatcherPriority {
        Invalid = -1,
        Inactive = 0,
        SystemIdle = 1,
        ApplicationIdle = 2,
        ContextIdle = 3,
        Background = 4,
        Input = 5,
        Loaded = 6,
        Render = 7,
        DataBind = 8,
        Normal = 9,
        Send = 10
    }

    public enum DispatcherOperationStatus {
        Pending,
        Aborted,
        Completed,
        Executing
    }

    /// <summary>
    /// Where queued work actually runs. The default runs it on a dedicated “main” thread, which is enough for
    /// command-line tools; a UI (Avalonia) installs a backend that runs it on its own UI thread instead.
    /// </summary>
    public interface IDispatcherBackend {
        Thread Thread { get; }
        bool CheckAccess();
        void Post(Action action, DispatcherPriority priority);
    }

    /// <summary>
    /// Linux stand-in for WPF’s Dispatcher. There is a single main dispatcher: shared code only ever uses
    /// Application.Current.Dispatcher or Dispatcher.CurrentDispatcher to get back to the UI thread.
    /// </summary>
    public sealed class Dispatcher {
        private static readonly object Lock = new object();
        private static Dispatcher _main;

        private IDispatcherBackend _backend;

        private Dispatcher(IDispatcherBackend backend) {
            _backend = backend;
        }

        /// <summary>The main dispatcher, created with the default backend on first use.</summary>
        public static Dispatcher Main {
            get {
                if (_main != null) return _main;
                lock (Lock) {
                    return _main ??= new Dispatcher(new MainLoopBackend());
                }
            }
        }

        /// <summary>In WPF this is per-thread; here every thread shares the main dispatcher.</summary>
        public static Dispatcher CurrentDispatcher => Main;

        /// <summary>Called once by the UI on startup to run queued work on its own UI thread.</summary>
        public static void SetBackend(IDispatcherBackend backend) {
            lock (Lock) {
                if (_main == null) {
                    _main = new Dispatcher(backend);
                } else {
                    var old = _main._backend;
                    _main._backend = backend;
                    (old as IDisposable)?.Dispose();
                }
            }
        }

        public Thread Thread => _backend.Thread;

        public bool HasShutdownStarted => false;

        public bool HasShutdownFinished => false;

        public bool CheckAccess() => _backend.CheckAccess();

        public void VerifyAccess() {
            if (!CheckAccess()) throw new InvalidOperationException("The calling thread cannot access this object because a different thread owns it.");
        }

        #region Invoke (synchronous)
        public void Invoke(Action callback) => Invoke(callback, DispatcherPriority.Send);

        public void Invoke(Action callback, DispatcherPriority priority) {
            if (CheckAccess()) {
                callback();
                return;
            }
            InvokeAsync(callback, priority).Task.GetAwaiter().GetResult();
        }

        public TResult Invoke<TResult>(Func<TResult> callback) => Invoke(callback, DispatcherPriority.Send);

        public TResult Invoke<TResult>(Func<TResult> callback, DispatcherPriority priority) {
            if (CheckAccess()) return callback();
            return InvokeAsync(callback, priority).Task.GetAwaiter().GetResult();
        }

        public object Invoke(Delegate method, params object[] args) {
            if (CheckAccess()) return method.DynamicInvoke(args);
            return InvokeAsync(() => method.DynamicInvoke(args)).Task.GetAwaiter().GetResult();
        }

        public object Invoke(DispatcherPriority priority, Delegate method) => Invoke(method);
        #endregion

        #region InvokeAsync / BeginInvoke
        public DispatcherOperation InvokeAsync(Action callback) => InvokeAsync(callback, DispatcherPriority.Normal);

        public DispatcherOperation InvokeAsync(Action callback, DispatcherPriority priority) {
            return InvokeAsync(callback, priority, CancellationToken.None);
        }

        public DispatcherOperation InvokeAsync(Action callback, DispatcherPriority priority, CancellationToken cancellationToken) {
            var operation = new DispatcherOperation(this, priority);
            _backend.Post(() => operation.Run(() => {
                callback();
                return null;
            }, cancellationToken), priority);
            return operation;
        }

        public DispatcherOperation<TResult> InvokeAsync<TResult>(Func<TResult> callback) {
            return InvokeAsync(callback, DispatcherPriority.Normal);
        }

        public DispatcherOperation<TResult> InvokeAsync<TResult>(Func<TResult> callback, DispatcherPriority priority) {
            return InvokeAsync(callback, priority, CancellationToken.None);
        }

        public DispatcherOperation<TResult> InvokeAsync<TResult>(Func<TResult> callback, DispatcherPriority priority,
                CancellationToken cancellationToken) {
            var operation = new DispatcherOperation<TResult>(this, priority);
            _backend.Post(() => operation.Run(() => callback(), cancellationToken), priority);
            return operation;
        }

        public DispatcherOperation BeginInvoke(Delegate method, params object[] args) {
            return BeginInvoke(DispatcherPriority.Normal, method, args);
        }

        public DispatcherOperation BeginInvoke(DispatcherPriority priority, Delegate method) {
            return BeginInvoke(priority, method, Array.Empty<object>());
        }

        public DispatcherOperation BeginInvoke(DispatcherPriority priority, Delegate method, params object[] args) {
            var operation = new DispatcherOperation(this, priority);
            _backend.Post(() => operation.Run(() => method.DynamicInvoke(args), CancellationToken.None), priority);
            return operation;
        }

        public DispatcherOperation BeginInvoke(Delegate method, DispatcherPriority priority, params object[] args) {
            return BeginInvoke(priority, method, args);
        }
        #endregion

        public void InvokeShutdown() { }

        public void BeginInvokeShutdown(DispatcherPriority priority) { }

        public static DispatcherPriorityAwaitable Yield() => new DispatcherPriorityAwaitable();

        public static DispatcherPriorityAwaitable Yield(DispatcherPriority priority) => new DispatcherPriorityAwaitable();

        /// <summary>
        /// Default backend: one long-lived thread working through a queue, higher priorities first.
        /// </summary>
        private sealed class MainLoopBackend : IDispatcherBackend, IDisposable {
            private readonly SortedDictionary<DispatcherPriority, Queue<Action>> _queues
                    = new SortedDictionary<DispatcherPriority, Queue<Action>>(Comparer<DispatcherPriority>.Create((a, b) => b.CompareTo(a)));
            private readonly SemaphoreSlim _signal = new SemaphoreSlim(0);
            private volatile bool _disposed;

            public MainLoopBackend() {
                Thread = new Thread(Loop) { IsBackground = true, Name = "Main dispatcher" };
                Thread.Start();
            }

            public Thread Thread { get; }

            public bool CheckAccess() => Thread.CurrentThread == Thread;

            public void Post(Action action, DispatcherPriority priority) {
                lock (_queues) {
                    if (!_queues.TryGetValue(priority, out var queue)) {
                        _queues[priority] = queue = new Queue<Action>();
                    }
                    queue.Enqueue(action);
                }
                _signal.Release();
            }

            private void Loop() {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                while (!_disposed) {
                    _signal.Wait();
                    Action next = null;
                    lock (_queues) {
                        foreach (var queue in _queues.Values) {
                            if (queue.Count > 0) {
                                next = queue.Dequeue();
                                break;
                            }
                        }
                    }
                    try {
                        next?.Invoke();
                    } catch (Exception e) {
                        // Same as an unhandled exception on the WPF UI thread, minus the crash: report and carry on.
                        Diagnostics.Trace.WriteLine("Unhandled exception on main dispatcher: " + e);
                    }
                }
            }

            public void Dispose() {
                _disposed = true;
                _signal.Release();
            }
        }
    }

    /// <summary>Lets “await” inside dispatcher work continue on the dispatcher, as in WPF.</summary>
    public sealed class DispatcherSynchronizationContext : SynchronizationContext {
        public override void Post(SendOrPostCallback d, object state) {
            Dispatcher.Main.BeginInvoke(DispatcherPriority.Normal, d, state);
        }

        public override void Send(SendOrPostCallback d, object state) {
            Dispatcher.Main.Invoke(() => d(state));
        }

        public override SynchronizationContext CreateCopy() => this;
    }

    public struct DispatcherPriorityAwaitable {
        public Runtime.CompilerServices.YieldAwaitable.YieldAwaiter GetAwaiter() => Task.Yield().GetAwaiter();
    }

    public class DispatcherOperation {
        private protected readonly TaskCompletionSource<object> Completion
                = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);

        internal DispatcherOperation(Dispatcher dispatcher, DispatcherPriority priority) {
            Dispatcher = dispatcher;
            Priority = priority;
        }

        public Dispatcher Dispatcher { get; }

        public DispatcherPriority Priority { get; set; }

        public DispatcherOperationStatus Status { get; private set; } = DispatcherOperationStatus.Pending;

        public object Result => Completion.Task.IsCompleted ? Completion.Task.Result : null;

        public Task Task => Completion.Task;

        public event EventHandler Completed;

        public event EventHandler Aborted;

        public Runtime.CompilerServices.TaskAwaiter GetAwaiter() => ((Task)Completion.Task).GetAwaiter();

        public DispatcherOperationStatus Wait() {
            try {
                Completion.Task.Wait();
            } catch (AggregateException) {
                // Reported through Task.
            }
            return Status;
        }

        public bool Abort() {
            if (Status != DispatcherOperationStatus.Pending) return false;
            Status = DispatcherOperationStatus.Aborted;
            Completion.TrySetCanceled();
            Aborted?.Invoke(this, EventArgs.Empty);
            return true;
        }

        internal void Run(Func<object> work, CancellationToken cancellation) {
            if (Status == DispatcherOperationStatus.Aborted) return;
            if (cancellation.IsCancellationRequested) {
                Abort();
                return;
            }

            Status = DispatcherOperationStatus.Executing;
            try {
                var result = work();
                Status = DispatcherOperationStatus.Completed;
                SetResult(result);
            } catch (Exception e) {
                Status = DispatcherOperationStatus.Completed;
                Completion.TrySetException(e is Reflection.TargetInvocationException t && t.InnerException != null ? t.InnerException : e);
            }
            Completed?.Invoke(this, EventArgs.Empty);
        }

        private protected virtual void SetResult(object result) {
            Completion.TrySetResult(result);
        }
    }

    public class DispatcherOperation<TResult> : DispatcherOperation {
        private readonly TaskCompletionSource<TResult> _typed
                = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        internal DispatcherOperation(Dispatcher dispatcher, DispatcherPriority priority) : base(dispatcher, priority) {
            Completion.Task.ContinueWith(t => {
                if (t.IsCanceled) _typed.TrySetCanceled();
                else if (t.IsFaulted) _typed.TrySetException(t.Exception!.InnerExceptions);
            }, TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.NotOnRanToCompletion);
        }

        public new TResult Result => _typed.Task.IsCompleted ? _typed.Task.Result : default;

        public new Task<TResult> Task => _typed.Task;

        public new Runtime.CompilerServices.TaskAwaiter<TResult> GetAwaiter() => _typed.Task.GetAwaiter();

        private protected override void SetResult(object result) {
            _typed.TrySetResult((TResult)result);
            base.SetResult(result);
        }
    }
}
