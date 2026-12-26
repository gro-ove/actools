using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using AcManager.Tools.AcManagersNew;
using AcManager.Tools.AcObjectsNew;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;
using StringBasedFilter;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// A content library list: everything the manager found (disabled items too), CM’s filter syntax, sorted by name,
    /// kept up to date while files change on disk, and remembering the selection.
    /// </summary>
    public abstract class ContentListViewModel<T> : NotifyPropertyChanged where T : AcCommonObject {
        private readonly BaseAcManager<T> _manager;
        private readonly ITester<T> _tester;
        private readonly string _selectedKey;
        private bool _refreshQueued;
        private NameChanges _names;

        public ObservableCollection<T> Items { get; } = new ObservableCollection<T>();

        protected ContentListViewModel(BaseAcManager<T> manager, ITester<T> tester, string storageKey) {
            _manager = manager;
            _tester = tester;
            _selectedKey = "Linux.Content." + storageKey + ".Selected";
            _sortKey = "Linux.Content." + storageKey + ".Sort";

            // Enabling, disabling, renaming or new files on disk all show up here.
            manager.WrappersList.CollectionChanged += (s, e) => QueueRefresh();
            manager.WrappersList.WrappedValueChanged += (s, e) => QueueRefresh();

            Refresh();
            SelectStored();

            // Showrooms and skins aren’t loaded at start-up: load them now, then fill the list.
            if (!manager.IsLoaded) {
                manager.EnsureLoadedAsync().ContinueWith(t => Dispatcher.UIThread.Post(() => {
                    Refresh();
                    if (_selected == null) SelectStored();
                }));
            }
        }

        private void SelectStored() {
            Selected = Items.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(_selectedKey)) ?? Items.FirstOrDefault();
        }

        private string _filter = "";

        public string Filter {
            get => _filter;
            set {
                if (Apply(value ?? "", ref _filter)) Refresh();
            }
        }

        private string _summary;

        public string Summary {
            get => _summary;
            private set => Apply(value, ref _summary);
        }

        protected abstract string ItemsName { get; }

        /// <summary>A way to order the list; the first of a page’s modes is its default.</summary>
        public sealed class SortMode {
            public SortMode(string name, Func<IEnumerable<T>, IEnumerable<T>> apply) {
                Name = name;
                Apply = apply;
            }

            public string Name { get; }
            public Func<IEnumerable<T>, IEnumerable<T>> Apply { get; }

            /// <summary>Group headers in the list (by brand, country…), or null for none.</summary>
            public Func<T, string> Group { get; set; }

            public override string ToString() => Name;
        }

        protected static SortMode ByName => new SortMode("Name", x => x.OrderBy(y => y.DisplayName, StringComparer.CurrentCultureIgnoreCase));

        /// <summary>Numbers first (largest or smallest first), items without a value last, then by name.</summary>
        protected static SortMode By(string name, Func<T, double?> value, bool descending) => new SortMode(name, x => {
            var ordered = x.OrderBy(y => value(y).HasValue ? 0 : 1);
            var sorted = descending ? ordered.ThenByDescending(y => value(y) ?? 0) : ordered.ThenBy(y => value(y) ?? 0);
            return sorted.ThenBy(y => y.DisplayName, StringComparer.CurrentCultureIgnoreCase);
        });

        protected static SortMode ByText(string name, Func<T, string> value) => new SortMode(name,
                x => x.OrderBy(y => string.IsNullOrWhiteSpace(value(y)) ? 1 : 0).ThenBy(value, StringComparer.CurrentCultureIgnoreCase)
                      .ThenBy(y => y.DisplayName, StringComparer.CurrentCultureIgnoreCase)) {
            Group = y => string.IsNullOrWhiteSpace(value(y)) ? "Unknown " + name.ToLowerInvariant() : value(y).Trim()
        };

        protected static SortMode WithGroup(SortMode mode, Func<T, string> group) {
            mode.Group = group;
            return mode;
        }

        protected static SortMode Newest => new SortMode("Newest", x => x.OrderByDescending(y => y.CreationDateTime));

        /// <summary>Ways to order this list (by name only unless a page offers more).</summary>
        protected virtual IReadOnlyList<SortMode> CreateSortModes() => new[] { ByName };

        private readonly string _sortKey;
        private IReadOnlyList<SortMode> _sortModes;
        public IReadOnlyList<SortMode> SortModes => _sortModes ?? (_sortModes = CreateSortModes());
        public bool HasSortModes => SortModes.Count > 1;

        private SortMode _currentSort;

        public SortMode CurrentSort {
            // ACTOOLS_SORT=<name> picks a mode for screenshots without saving it.
            get => _currentSort ?? (_currentSort = SortModes.FirstOrDefault(x => x.Name == (Environment.GetEnvironmentVariable("ACTOOLS_SORT")
                    ?? ValuesStorage.Get<string>(_sortKey))) ?? SortModes[0]);
            set {
                if (value == null || value == CurrentSort) return;
                _currentSort = value;
                ValuesStorage.Set(_sortKey, value.Name);
                OnPropertyChanged();
                Refresh();
            }
        }

        /// <summary>Order of the list: the chosen sort mode.</summary>
        protected virtual IEnumerable<T> Sort(IEnumerable<T> items) {
            return CurrentSort.Apply(items);
        }

        /// <summary>For tests: prints what each list holds whenever it’s filled.</summary>
        private static readonly bool LogLists = Environment.GetEnvironmentVariable("ACTOOLS_LIST_LOG") != null;

        private void QueueRefresh() {
            if (_refreshQueued) return;
            _refreshQueued = true;
            Dispatcher.UIThread.Post(() => {
                _refreshQueued = false;
                Refresh();
            }, DispatcherPriority.Background);
        }

        protected void Refresh() {
            var filter = string.IsNullOrWhiteSpace(_filter) ? null : StringBasedFilter.Filter.Create(_tester, _filter);
            var all = _manager.Loaded.ToList();
            (_names ?? (_names = new NameChanges(QueueRefresh))).Follow(all);
            var list = Sort(all.Where(x => filter?.Test(x) != false)).ToList();

            var selectedId = _selected?.Id;
            // Group headers: the first item of each group carries its group’s name.
            var headers = new Dictionary<string, string>();
            var group = CurrentSort.Group;
            if (group != null) {
                string last = null;
                foreach (var item in list) {
                    var key = group(item);
                    if (!string.Equals(key, last, StringComparison.CurrentCultureIgnoreCase)) headers[item.Id] = key;
                    last = key;
                }
            }
            GroupHeaders = headers;
            var refilled = QuickDriveViewModel.Replace(Items, list);
            Summary = list.Count == all.Count
                    ? $"{all.Count} {ItemsName}, {all.Count(x => !x.Enabled)} disabled"
                    : $"{list.Count} of {all.Count} {ItemsName}";

            if (LogLists) Console.WriteLine($"[list] {ItemsName}: {all.Count}: {string.Join(",", all.Select(x => $"{x.Id}“{x.DisplayName}”" + (x.HasErrors ? "(errors)" : "")).OrderBy(x => x).Take(20))}; selected {selectedId}");

            // A toggled item is a new object with the same ID: keep it selected. One the filter hides gives way to the
            // first match, as in CM (with no matches, the old one stays shown).
            if (selectedId == null || !ReferenceEquals(_selected, list.FirstOrDefault(x => x.Id == selectedId))) {
                Selected = list.FirstOrDefault(x => x.Id == selectedId) ?? list.FirstOrDefault() ?? _selected;
            } else if (refilled) {
                QuickDriveViewModel.Reselect(ref _selected, () => OnPropertyChanged(nameof(Selected)));
            }
        }

        private IReadOnlyDictionary<string, string> _groupHeaders = new Dictionary<string, string>();

        /// <summary>Item ID → header shown above it (the list’s item templates use GroupHeaderConverter).</summary>
        public IReadOnlyDictionary<string, string> GroupHeaders {
            get => _groupHeaders;
            private set => Apply(value, ref _groupHeaders);
        }

        private T _selected;

        public T Selected {
            get => _selected;
            set {
                if (value == null || !Apply(value, ref _selected)) return;
                // Screenshot and test runs (often on a test AC folder) don’t change the remembered selection.
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT"))) ValuesStorage.Set(_selectedKey, value.Id);
                OnSelectedChanged(value);
            }
        }

        protected virtual void OnSelectedChanged(T value) { }

        /// <summary>CM’s batch actions work on the manager’s wrappers rather than on the objects.</summary>
        public object Wrap(object item) => item is T obj ? _manager.GetWrapperById(obj.Id) : null;

        public System.Collections.Generic.IReadOnlyList<AcManager.Tools.Helpers.BatchAction> BatchActions => LinuxBatchActions.For<T>();
    }

    public static class ContentText {
        /// <summary>AC descriptions use bits of HTML (“&lt;br&gt;”, entities); turn them into plain text.</summary>
        public static string CleanDescription(string description) {
            if (string.IsNullOrWhiteSpace(description)) return null;
            var text = System.Text.RegularExpressions.Regex.Replace(description, @"<\s*br\s*/?\s*>", "\n",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            text = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>", "");
            text = System.Text.RegularExpressions.Regex.Replace(text.Replace("\r", ""), @"[ \t]*\n[ \t]*(\n[ \t]*)+", "\n\n");
            return System.Net.WebUtility.HtmlDecode(text).Trim();
        }

        public static string Join(params string[] parts) {
            return string.Join(" · ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
        }
    }
}
