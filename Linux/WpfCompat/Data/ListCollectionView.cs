using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Windows.Threading;

namespace System.ComponentModel {
    public delegate void CurrentChangingEventHandler(object sender, CurrentChangingEventArgs e);

    public class CurrentChangingEventArgs : EventArgs {
        public CurrentChangingEventArgs() : this(true) { }

        public CurrentChangingEventArgs(bool isCancelable) {
            IsCancelable = isCancelable;
        }

        public bool IsCancelable { get; }

        private bool _cancel;

        public bool Cancel {
            get => _cancel;
            set {
                if (value && !IsCancelable) throw new InvalidOperationException("CurrentChanging can’t be cancelled");
                _cancel = value;
            }
        }
    }

    public struct SortDescription : IEquatable<SortDescription> {
        public SortDescription(string propertyName, ListSortDirection direction) {
            PropertyName = propertyName;
            Direction = direction;
        }

        public string PropertyName { get; set; }
        public ListSortDirection Direction { get; set; }

        public bool Equals(SortDescription other) => PropertyName == other.PropertyName && Direction == other.Direction;
        public override bool Equals(object obj) => obj is SortDescription s && Equals(s);
        public override int GetHashCode() => HashCode.Combine(PropertyName, Direction);
        public static bool operator ==(SortDescription a, SortDescription b) => a.Equals(b);
        public static bool operator !=(SortDescription a, SortDescription b) => !a.Equals(b);
    }

    public class SortDescriptionCollection : ObservableCollection<SortDescription> { }

    public abstract class GroupDescription : INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;

        public abstract object GroupNameFromItem(object item, int level, Globalization.CultureInfo culture);

        protected void OnPropertyChanged(PropertyChangedEventArgs e) => PropertyChanged?.Invoke(this, e);
    }

    /// <summary>Linux stand-in for WPF’s ICollectionView.</summary>
    public interface ICollectionView : IEnumerable, INotifyCollectionChanged {
        bool CanFilter { get; }
        bool CanSort { get; }
        bool CanGroup { get; }
        Globalization.CultureInfo Culture { get; set; }
        object CurrentItem { get; }
        int CurrentPosition { get; }
        Predicate<object> Filter { get; set; }
        ObservableCollection<GroupDescription> GroupDescriptions { get; }
        ReadOnlyObservableCollection<object> Groups { get; }
        bool IsCurrentAfterLast { get; }
        bool IsCurrentBeforeFirst { get; }
        bool IsEmpty { get; }
        SortDescriptionCollection SortDescriptions { get; }
        IEnumerable SourceCollection { get; }
        event EventHandler CurrentChanged;
        event CurrentChangingEventHandler CurrentChanging;
        bool Contains(object item);
        IDisposable DeferRefresh();
        bool MoveCurrentTo(object item);
        bool MoveCurrentToFirst();
        bool MoveCurrentToLast();
        bool MoveCurrentToNext();
        bool MoveCurrentToPosition(int position);
        bool MoveCurrentToPrevious();
        void Refresh();
    }
}

namespace System.Windows.Data {
    public class PropertyGroupDescription : GroupDescription {
        public PropertyGroupDescription() { }

        public PropertyGroupDescription(string propertyName) {
            PropertyName = propertyName;
        }

        public string PropertyName { get; set; }

        public IValueConverter Converter { get; set; }

        public override object GroupNameFromItem(object item, int level, Globalization.CultureInfo culture) {
            var value = PropertyName == null ? item : item?.GetType().GetProperty(PropertyName)?.GetValue(item);
            return Converter == null ? value : Converter.Convert(value, typeof(object), null, culture);
        }
    }

    /// <summary>Base of WPF’s collection views; here it only carries the dispatcher.</summary>
    public abstract class CollectionView {
        public Dispatcher Dispatcher { get; } = Dispatcher.CurrentDispatcher;

        public static object NewItemPlaceholder { get; } = new object();
    }

    /// <summary>
    /// Linux stand-in for WPF’s ListCollectionView: a live, filtered and sorted view over a list. When neither a
    /// filter nor sorting is set, source changes are forwarded one-to-one; otherwise the view is rebuilt and listeners
    /// get a Reset. Grouping is accepted but not computed (the Linux UI groups itself).
    /// </summary>
    public class ListCollectionView : CollectionView, ICollectionView, IList, INotifyPropertyChanged {
        private readonly IList _source;
        private List<object> _view = new List<object>();
        private Predicate<object> _filter;
        private IComparer _customSort;
        private int _deferLevel;
        private bool _needsRefresh;
        private int _currentPosition = -1;
        private object _currentItem;

        public ListCollectionView(IList list) {
            _source = list ?? throw new ArgumentNullException(nameof(list));
            SortDescriptions.CollectionChanged += (s, e) => RefreshOrDefer();
            GroupDescriptions.CollectionChanged += (s, e) => OnPropertyChanged(nameof(GroupDescriptions));
            if (list is INotifyCollectionChanged changed) {
                changed.CollectionChanged += OnCollectionChanged;
            }
            RefreshInner(false);
            if (_view.Count > 0) {
                _currentPosition = 0;
                _currentItem = _view[0];
            }
        }

        public event NotifyCollectionChangedEventHandler CollectionChanged;
        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler CurrentChanged;
        public event CurrentChangingEventHandler CurrentChanging;

        public IEnumerable SourceCollection => _source;
        public IList InternalList => _view;
        public bool CanFilter => true;
        public bool CanSort => true;
        public bool CanGroup => false;
        public bool CanChangeLiveFiltering => false;
        public bool CanChangeLiveSorting => false;
        public bool? IsLiveFiltering { get; set; }
        public bool? IsLiveSorting { get; set; }
        public bool? IsLiveGrouping { get; set; }
        public ObservableCollection<string> LiveFilteringProperties { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> LiveSortingProperties { get; } = new ObservableCollection<string>();
        public Globalization.CultureInfo Culture { get; set; }
        public SortDescriptionCollection SortDescriptions { get; } = new SortDescriptionCollection();
        public ObservableCollection<GroupDescription> GroupDescriptions { get; } = new ObservableCollection<GroupDescription>();
        public ReadOnlyObservableCollection<object> Groups => null;
        public bool NeedsRefresh => _needsRefresh;

        public Predicate<object> Filter {
            get => _filter;
            set {
                _filter = value;
                RefreshOrDefer();
            }
        }

        public IComparer CustomSort {
            get => _customSort;
            set {
                _customSort = value;
                RefreshOrDefer();
            }
        }

        public int Count => _view.Count;
        public bool IsEmpty => _view.Count == 0;
        public object GetItemAt(int index) => _view[index];
        public int IndexOf(object item) => _view.IndexOf(item);
        public bool Contains(object item) => _view.Contains(item);
        public bool PassesFilter(object item) => _filter == null || _filter(item);
        public IEnumerator GetEnumerator() => _view.GetEnumerator();

        #region Current item
        public object CurrentItem => _currentItem;
        public int CurrentPosition => _currentPosition;
        public bool IsCurrentBeforeFirst => _currentPosition < 0;
        public bool IsCurrentAfterLast => _currentPosition >= _view.Count;

        public bool MoveCurrentTo(object item) {
            if (Equals(item, _currentItem) && (item != null || _currentPosition >= 0)) return item != null;
            var index = item == null ? -1 : _view.IndexOf(item);
            return MoveCurrentToPosition(index);
        }

        public bool MoveCurrentToFirst() => MoveCurrentToPosition(0);
        public bool MoveCurrentToLast() => MoveCurrentToPosition(_view.Count - 1);
        public bool MoveCurrentToNext() => _currentPosition < _view.Count && MoveCurrentToPosition(_currentPosition + 1);
        public bool MoveCurrentToPrevious() => _currentPosition >= 0 && MoveCurrentToPosition(_currentPosition - 1);

        public bool MoveCurrentToPosition(int position) {
            if (position < -1 || position > _view.Count) throw new ArgumentOutOfRangeException(nameof(position));
            if (position == _currentPosition) return IsCurrentInView;

            var changing = new CurrentChangingEventArgs();
            CurrentChanging?.Invoke(this, changing);
            if (changing.Cancel) return IsCurrentInView;

            SetCurrent(position);
            return IsCurrentInView;
        }

        private bool IsCurrentInView => _currentPosition >= 0 && _currentPosition < _view.Count;

        private void SetCurrent(int position) {
            var oldItem = _currentItem;
            var oldPosition = _currentPosition;
            _currentPosition = position;
            _currentItem = position >= 0 && position < _view.Count ? _view[position] : null;
            if (!Equals(oldItem, _currentItem) || oldPosition != position) {
                CurrentChanged?.Invoke(this, EventArgs.Empty);
                OnPropertyChanged(nameof(CurrentItem));
                OnPropertyChanged(nameof(CurrentPosition));
            }
        }

        /// <summary>After the view changed, keep pointing at the same item if it’s still there.</summary>
        private void RestoreCurrent() {
            var index = _currentItem == null ? -1 : _view.IndexOf(_currentItem);
            if (index >= 0) {
                if (index != _currentPosition) {
                    _currentPosition = index;
                    OnPropertyChanged(nameof(CurrentPosition));
                }
            } else {
                SetCurrent(_view.Count > 0 ? Math.Min(Math.Max(_currentPosition, 0), _view.Count - 1) : -1);
            }
        }
        #endregion

        #region Refreshing
        public void Refresh() {
            if (_deferLevel > 0) {
                _needsRefresh = true;
                return;
            }
            RefreshInner(true);
        }

        private void RefreshOrDefer() => Refresh();

        public IDisposable DeferRefresh() {
            _deferLevel++;
            return new DeferHelper(this);
        }

        private sealed class DeferHelper : IDisposable {
            private ListCollectionView _owner;

            public DeferHelper(ListCollectionView owner) {
                _owner = owner;
            }

            public void Dispose() {
                var owner = _owner;
                _owner = null;
                if (owner == null) return;
                if (--owner._deferLevel == 0 && owner._needsRefresh) {
                    owner.RefreshInner(true);
                }
            }
        }

        private bool IsPlain => _filter == null && _customSort == null && SortDescriptions.Count == 0;

        private void RefreshInner(bool notify) {
            _needsRefresh = false;
            var items = _source.Cast<object>();
            if (_filter != null) items = items.Where(x => _filter(x));
            var list = items.ToList();

            var comparer = _customSort ?? (SortDescriptions.Count > 0 ? new SortDescriptionComparer(SortDescriptions, Culture) : null);
            if (comparer != null) {
                // Stable, like WPF.
                list = list.Select((x, i) => (x, i)).OrderBy(x => x, Comparer<(object x, int i)>.Create((a, b) => {
                    var c = comparer.Compare(a.x, b.x);
                    return c != 0 ? c : a.i.CompareTo(b.i);
                })).Select(x => x.x).ToList();
            }

            _view = list;
            if (notify) {
                OnPropertyChanged(nameof(Count));
                OnPropertyChanged(nameof(IsEmpty));
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                RestoreCurrent();
            }
        }

        /// <summary>Handles changes of the source list.</summary>
        protected void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs args) {
            if (_deferLevel > 0) {
                _needsRefresh = true;
                return;
            }

            if (!IsPlain || args.Action == NotifyCollectionChangedAction.Reset || _view.Count + Delta(args) != _source.Count) {
                RefreshInner(true);
                return;
            }

            // Mirror the change exactly.
            switch (args.Action) {
                case NotifyCollectionChangedAction.Add:
                    _view.InsertRange(args.NewStartingIndex, args.NewItems.Cast<object>());
                    break;
                case NotifyCollectionChangedAction.Remove:
                    _view.RemoveRange(args.OldStartingIndex, args.OldItems.Count);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    for (var i = 0; i < args.NewItems.Count; i++) _view[args.NewStartingIndex + i] = args.NewItems[i];
                    break;
                case NotifyCollectionChangedAction.Move:
                    _view.RemoveRange(args.OldStartingIndex, args.OldItems.Count);
                    _view.InsertRange(args.NewStartingIndex, args.OldItems.Cast<object>());
                    break;
            }

            OnPropertyChanged(nameof(Count));
            OnPropertyChanged(nameof(IsEmpty));
            OnCollectionChanged(args);
            RestoreCurrent();
        }

        private static int Delta(NotifyCollectionChangedEventArgs args) {
            switch (args.Action) {
                case NotifyCollectionChangedAction.Add: return args.NewItems?.Count ?? 0;
                case NotifyCollectionChangedAction.Remove: return -(args.OldItems?.Count ?? 0);
                default: return 0;
            }
        }

        protected virtual void OnCollectionChanged(NotifyCollectionChangedEventArgs args) {
            CollectionChanged?.Invoke(this, args);
        }

        protected void OnPropertyChanged(string name) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        #endregion

        #region Editing (WPF re-sorts and re-filters the item on commit)
        private object _editItem;

        public object CurrentEditItem => _editItem;
        public bool IsEditingItem => _editItem != null;

        public void EditItem(object item) {
            _editItem = item;
        }

        public void CommitEdit() {
            _editItem = null;
            Refresh();
        }

        public void CancelEdit() {
            _editItem = null;
        }
        #endregion

        #region IList (read-only)
        bool IList.IsFixedSize => false;
        bool IList.IsReadOnly => true;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object IList.this[int index] {
            get => _view[index];
            set => throw new NotSupportedException();
        }

        int IList.Add(object value) => throw new NotSupportedException();
        void IList.Clear() => throw new NotSupportedException();
        void IList.Insert(int index, object value) => throw new NotSupportedException();
        void IList.Remove(object value) => throw new NotSupportedException();
        void IList.RemoveAt(int index) => throw new NotSupportedException();
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_view).CopyTo(array, index);
        #endregion

        private sealed class SortDescriptionComparer : IComparer {
            private readonly (string Property, ListSortDirection Direction)[] _sort;
            private readonly Globalization.CultureInfo _culture;
            private readonly Dictionary<(Type, string), PropertyInfo> _properties = new Dictionary<(Type, string), PropertyInfo>();

            public SortDescriptionComparer(IEnumerable<SortDescription> sort, Globalization.CultureInfo culture) {
                _sort = sort.Select(x => (x.PropertyName, x.Direction)).ToArray();
                _culture = culture ?? Globalization.CultureInfo.CurrentCulture;
            }

            private object Get(object item, string property) {
                if (item == null || string.IsNullOrEmpty(property)) return item;
                var key = (item.GetType(), property);
                if (!_properties.TryGetValue(key, out var info)) {
                    _properties[key] = info = item.GetType().GetProperty(property);
                }
                return info?.GetValue(item);
            }

            public int Compare(object x, object y) {
                foreach (var (property, direction) in _sort) {
                    var a = Get(x, property);
                    var b = Get(y, property);
                    int c;
                    if (a is string sa && b is string sb) c = string.Compare(sa, sb, _culture, Globalization.CompareOptions.None);
                    else c = Comparer.Default.Compare(a, b);
                    if (c != 0) return direction == ListSortDirection.Ascending ? c : -c;
                }
                return 0;
            }
        }
    }
}
