using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace System.Windows {
    /// <summary>A list of event handlers that doesn’t keep their targets alive (like WPF’s weak event pattern).</summary>
    internal sealed class WeakHandlerList<TArgs> {
        private readonly List<(WeakReference Target, MethodInfo Method, Delegate Static)> _items
                = new List<(WeakReference, MethodInfo, Delegate)>();

        public int Count {
            get {
                lock (_items) {
                    Purge();
                    return _items.Count;
                }
            }
        }

        public void Add(Delegate handler) {
            if (handler == null) return;
            lock (_items) {
                foreach (var single in handler.GetInvocationList()) {
                    _items.Add(single.Target == null ? (null, null, single) : (new WeakReference(single.Target), single.Method, null));
                }
            }
        }

        public void Remove(Delegate handler) {
            if (handler == null) return;
            lock (_items) {
                foreach (var single in handler.GetInvocationList()) {
                    var index = _items.FindIndex(x => x.Static != null ? x.Static.Equals(single)
                            : x.Method == single.Method && ReferenceEquals(x.Target.Target, single.Target));
                    if (index >= 0) _items.RemoveAt(index);
                }
            }
        }

        public void Raise(object sender, TArgs args) {
            (object Target, MethodInfo Method, Delegate Static)[] alive;
            lock (_items) {
                Purge();
                alive = new (object, MethodInfo, Delegate)[_items.Count];
                for (var i = 0; i < _items.Count; i++) {
                    alive[i] = (_items[i].Target?.Target, _items[i].Method, _items[i].Static);
                }
            }

            foreach (var (target, method, @static) in alive) {
                if (@static != null) {
                    @static.DynamicInvoke(sender, args);
                } else if (target != null) {
                    try {
                        method.Invoke(target, new[] { sender, args });
                    } catch (TargetInvocationException e) when (e.InnerException != null) {
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                    }
                }
            }
        }

        private void Purge() {
            _items.RemoveAll(x => x.Static == null && !x.Target.IsAlive);
        }
    }

    /// <summary>
    /// Linux stand-in for WPF’s WeakEventManager&lt;TEventSource, TEventArgs&gt;: subscribes to an event by name without
    /// the source keeping the handler’s target alive.
    /// </summary>
    public static class WeakEventManager<TEventSource, TEventArgs> {
        private static readonly object StaticSourceKey = new object();
        private static readonly ConditionalWeakTable<object, Dictionary<string, Forwarder>> Forwarders
                = new ConditionalWeakTable<object, Dictionary<string, Forwarder>>();

        public static void AddHandler(TEventSource source, string eventName, EventHandler<TEventArgs> handler) {
            if (eventName == null) throw new ArgumentNullException(nameof(eventName));
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            var map = Forwarders.GetValue((object)source ?? StaticSourceKey, _ => new Dictionary<string, Forwarder>());
            lock (map) {
                if (!map.TryGetValue(eventName, out var forwarder)) {
                    map[eventName] = forwarder = new Forwarder(source, eventName);
                }
                forwarder.Handlers.Add(handler);
            }
        }

        public static void RemoveHandler(TEventSource source, string eventName, EventHandler<TEventArgs> handler) {
            if (!Forwarders.TryGetValue((object)source ?? StaticSourceKey, out var map)) return;
            lock (map) {
                if (map.TryGetValue(eventName, out var forwarder)) {
                    forwarder.Handlers.Remove(handler);
                    if (forwarder.Handlers.Count == 0) {
                        forwarder.Detach();
                        map.Remove(eventName);
                    }
                }
            }
        }

        private sealed class Forwarder {
            public readonly WeakHandlerList<TEventArgs> Handlers = new WeakHandlerList<TEventArgs>();
            private readonly WeakReference _source;
            private readonly EventInfo _event;
            private readonly Delegate _delegate;

            public Forwarder(TEventSource source, string eventName) {
                var type = source?.GetType() ?? typeof(TEventSource);
                _event = FindEvent(type, eventName) ?? throw new ArgumentException($"Event {eventName} not found on {type}");
                _source = source == null ? null : new WeakReference(source);
                _delegate = Delegate.CreateDelegate(_event.EventHandlerType!, this,
                        typeof(Forwarder).GetMethod(nameof(OnEvent), BindingFlags.Instance | BindingFlags.NonPublic)!);
                _event.AddEventHandler(source, _delegate);
            }

            private static EventInfo FindEvent(Type type, string name) {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var found = type.GetEvent(name, flags);
                if (found != null) return found;
                // Explicitly implemented interface events, such as INotifyPropertyChanged.PropertyChanged.
                foreach (var i in type.GetInterfaces()) {
                    found = i.GetEvent(name);
                    if (found != null) return found;
                }
                return null;
            }

            private void OnEvent(object sender, TEventArgs args) {
                Handlers.Raise(sender, args);
            }

            public void Detach() {
                var source = _source?.Target;
                if (_source == null || source != null) {
                    _event.RemoveEventHandler(source, _delegate);
                }
            }
        }
    }
}

namespace System.Windows.Input {
    /// <summary>
    /// Linux stand-in for WPF’s CommandManager. WPF re-queries commands after input events; here it happens when
    /// something calls InvalidateRequerySuggested(), raised on the main dispatcher. Handlers are held weakly, as in WPF.
    /// </summary>
    public static class CommandManager {
        private static readonly WeakHandlerList<EventArgs> Handlers = new WeakHandlerList<EventArgs>();
        private static int _pending;

        public static event EventHandler RequerySuggested {
            add => Handlers.Add(value);
            remove => Handlers.Remove(value);
        }

        public static void InvalidateRequerySuggested() {
            if (System.Threading.Interlocked.Exchange(ref _pending, 1) == 1) return;
            System.Windows.Threading.Dispatcher.Main.InvokeAsync(() => {
                System.Threading.Interlocked.Exchange(ref _pending, 0);
                Handlers.Raise(null, EventArgs.Empty);
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
    }
}
