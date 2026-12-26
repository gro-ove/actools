using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace System.Windows {
    /// <summary>Linux stand-in for WPF’s IWeakEventListener.</summary>
    public interface IWeakEventListener {
        bool ReceiveWeakEvent(Type managerType, object sender, EventArgs e);
    }

    /// <summary>Base for the listener-style weak event managers below (CollectionChangedEventManager and friends).</summary>
    public abstract class WeakEventManager {
        internal sealed class ListenerSet<TSource, TArgs> where TSource : class where TArgs : EventArgs {
            private readonly Type _managerType;
            private readonly Action<TSource, Delegate> _subscribe, _unsubscribe;
            private readonly Func<ListenerSet<TSource, TArgs>, Delegate> _createForwarder;
            private readonly ConditionalWeakTable<TSource, Entry> _entries = new ConditionalWeakTable<TSource, Entry>();

            public ListenerSet(Type managerType, Action<TSource, Delegate> subscribe, Action<TSource, Delegate> unsubscribe,
                    Func<ListenerSet<TSource, TArgs>, Delegate> createForwarder) {
                _managerType = managerType;
                _subscribe = subscribe;
                _unsubscribe = unsubscribe;
                _createForwarder = createForwarder;
            }

            private sealed class Entry {
                public Delegate Forwarder;
                public readonly List<WeakReference<IWeakEventListener>> Listeners = new List<WeakReference<IWeakEventListener>>();
                public readonly WeakHandlerList<TArgs> Handlers = new WeakHandlerList<TArgs>();
            }

            private Entry GetEntry(TSource source) {
                return _entries.GetValue(source, s => {
                    var entry = new Entry { Forwarder = _createForwarder(this) };
                    _subscribe(s, entry.Forwarder);
                    return entry;
                });
            }

            public void AddListener(TSource source, IWeakEventListener listener) {
                if (source == null || listener == null) return;
                var entry = GetEntry(source);
                lock (entry) entry.Listeners.Add(new WeakReference<IWeakEventListener>(listener));
            }

            public void RemoveListener(TSource source, IWeakEventListener listener) {
                if (source == null || !_entries.TryGetValue(source, out var entry)) return;
                lock (entry) entry.Listeners.RemoveAll(x => !x.TryGetTarget(out var l) || ReferenceEquals(l, listener));
                Cleanup(source, entry);
            }

            public void AddHandler(TSource source, EventHandler<TArgs> handler) {
                if (source == null || handler == null) return;
                GetEntry(source).Handlers.Add(handler);
            }

            public void RemoveHandler(TSource source, EventHandler<TArgs> handler) {
                if (source == null || !_entries.TryGetValue(source, out var entry)) return;
                entry.Handlers.Remove(handler);
                Cleanup(source, entry);
            }

            private void Cleanup(TSource source, Entry entry) {
                lock (entry) {
                    if (entry.Listeners.Count > 0 || entry.Handlers.Count > 0) return;
                }
                _unsubscribe(source, entry.Forwarder);
                _entries.Remove(source);
            }

            public void Deliver(object sender, TArgs args) {
                if (!(sender is TSource source) || !_entries.TryGetValue(source, out var entry)) return;
                IWeakEventListener[] listeners;
                lock (entry) {
                    entry.Listeners.RemoveAll(x => !x.TryGetTarget(out _));
                    listeners = new IWeakEventListener[entry.Listeners.Count];
                    for (var i = 0; i < listeners.Length; i++) entry.Listeners[i].TryGetTarget(out listeners[i]);
                }
                foreach (var listener in listeners) listener?.ReceiveWeakEvent(_managerType, sender, args);
                entry.Handlers.Raise(sender, args);
            }
        }
    }
}

namespace System.Collections.Specialized {
    /// <summary>Linux stand-in for WPF’s CollectionChangedEventManager.</summary>
    public class CollectionChangedEventManager : System.Windows.WeakEventManager {
        private static readonly ListenerSet<INotifyCollectionChanged, NotifyCollectionChangedEventArgs> Set
                = new ListenerSet<INotifyCollectionChanged, NotifyCollectionChangedEventArgs>(typeof(CollectionChangedEventManager),
                        (s, d) => s.CollectionChanged += (NotifyCollectionChangedEventHandler)d,
                        (s, d) => s.CollectionChanged -= (NotifyCollectionChangedEventHandler)d,
                        set => new NotifyCollectionChangedEventHandler(set.Deliver));

        public static void AddListener(INotifyCollectionChanged source, System.Windows.IWeakEventListener listener) => Set.AddListener(source, listener);
        public static void RemoveListener(INotifyCollectionChanged source, System.Windows.IWeakEventListener listener) => Set.RemoveListener(source, listener);
        public static void AddHandler(INotifyCollectionChanged source, EventHandler<NotifyCollectionChangedEventArgs> handler) => Set.AddHandler(source, handler);
        public static void RemoveHandler(INotifyCollectionChanged source, EventHandler<NotifyCollectionChangedEventArgs> handler) => Set.RemoveHandler(source, handler);
    }
}

namespace System.ComponentModel {
    /// <summary>Linux stand-in for WPF’s PropertyChangedEventManager (the property-name filter isn’t applied).</summary>
    public class PropertyChangedEventManager : System.Windows.WeakEventManager {
        private static readonly ListenerSet<INotifyPropertyChanged, PropertyChangedEventArgs> Set
                = new ListenerSet<INotifyPropertyChanged, PropertyChangedEventArgs>(typeof(PropertyChangedEventManager),
                        (s, d) => s.PropertyChanged += (PropertyChangedEventHandler)d,
                        (s, d) => s.PropertyChanged -= (PropertyChangedEventHandler)d,
                        set => new PropertyChangedEventHandler(set.Deliver));

        public static void AddListener(INotifyPropertyChanged source, System.Windows.IWeakEventListener listener, string propertyName)
                => Set.AddListener(source, listener);
        public static void RemoveListener(INotifyPropertyChanged source, System.Windows.IWeakEventListener listener, string propertyName)
                => Set.RemoveListener(source, listener);
        public static void AddHandler(INotifyPropertyChanged source, EventHandler<PropertyChangedEventArgs> handler, string propertyName)
                => Set.AddHandler(source, handler);
        public static void RemoveHandler(INotifyPropertyChanged source, EventHandler<PropertyChangedEventArgs> handler, string propertyName)
                => Set.RemoveHandler(source, handler);
    }
}
