using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.Helpers.Api.Kunos;
using AcManager.Tools.Managers.Online;
using AcTools.Utils.Helpers;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// Online servers from CM’s OnlineManager (Kunos lobby plus the third-party lists CM knows), filtered and sorted
    /// here; details and joining are CM’s ServerEntry code (it fills cars, drivers and sessions when selected).
    /// </summary>
    public sealed class OnlineViewModel : NotifyPropertyChanged {
        private readonly SourcesPack _pack;
        private bool _refreshQueued;

        public ObservableCollection<ServerEntry> Items { get; } = new ObservableCollection<ServerEntry>();

        public static OnlineViewModel Instance { get; private set; }

        /// <summary>From an acmanager://race/online/join link: the server to select once the list has it.</summary>
        private static (string Ip, int? HttpPort, string Password)? _pending;

        public static void Select(string ip, int? httpPort, string password) {
            _pending = (ip, httpPort, password);
            Instance?.Refresh();
        }

        /// <summary>A list to show (CM’s online tabs): all servers, favourites, recent, hidden, LAN or a list of your own.</summary>
        public sealed class ServerList {
            public ServerList(string id, string name) {
                Id = id;
                Name = name;
            }

            public string Id { get; }
            public string Name { get; }
            public override string ToString() => Name;
        }

        private const string AllListId = "";

        public IReadOnlyList<ServerList> Lists { get; } = new[] {
            new ServerList(AllListId, "All servers"),
            new ServerList(FileBasedOnlineSources.FavouritesKey, "Favourites"),
            new ServerList(FileBasedOnlineSources.RecentKey, "Recent"),
            new ServerList(LanOnlineSource.Key, "LAN"),
            new ServerList(FileBasedOnlineSources.HiddenKey, "Hidden"),
        }.Concat(FileBasedOnlineSources.Instance.GetUserSources().Select(x => new ServerList(x.Id, x.DisplayName))).ToList();

        private ServerList _currentList;

        public ServerList CurrentList {
            get => _currentList;
            set {
                if (value == null || !Apply(value, ref _currentList)) return;
                ValuesStorage.Set("Linux.Online.List", value.Id);
                // LAN and your own lists load when picked (LAN scans the local network, as CM’s LAN tab).
                if (value.Id != AllListId && value.Id != FileBasedOnlineSources.HiddenKey) {
                    var pack = OnlineManager.Instance.GetSourcesPack(value.Id);
                    pack.EnsureLoadedAsync().ContinueWith(t => QueueRefresh());
                }
                Refresh();
            }
        }

        /// <summary>The list “Add server” adds to: favourites, or the list of your own being shown.</summary>
        private string AddTargetKey => _currentList == null || _currentList.Id == AllListId || _currentList.Id == FileBasedOnlineSources.RecentKey
                || _currentList.Id == FileBasedOnlineSources.HiddenKey || _currentList.Id == LanOnlineSource.Key
                ? FileBasedOnlineSources.FavouritesKey : _currentList.Id;

        /// <summary>
        /// CM’s “Add server”: an address (“ip:port”, a range or several, comma-separated) is scanned for AC servers,
        /// and what’s found is added to favourites or the list shown.
        /// </summary>
        public async Task<string> AddServersAsync(string address) {
            if (string.IsNullOrWhiteSpace(address)) return null;
            var key = AddTargetKey;
            var found = new List<ServerInformationComplete>();
            foreach (var part in address.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)) {
                var result = await OnlineManager.Instance.ScanForServers(part, null, default);
                if (result != null) found.AddRange(result);
            }
            foreach (var server in found) FileBasedOnlineSources.AddToList(key, server);
            if (found.Count > 0) {
                await OnlineManager.Instance.GetSourcesPack(key).EnsureLoadedAsync();
                QueueRefresh();
            }
            var listName = Lists.FirstOrDefault(x => x.Id == key)?.Name ?? key;
            return found.Count == 0 ? "No AC server found at that address." : $"Added {found.Count} server{(found.Count == 1 ? "" : "s")} to {listName}.";
        }

        private bool InCurrentList(ServerEntry x) {
            switch (_currentList?.Id ?? AllListId) {
                case AllListId:
                    return !x.IsExcluded;
                case FileBasedOnlineSources.HiddenKey:
                    return x.IsExcluded;
                case FileBasedOnlineSources.FavouritesKey:
                    return x.IsFavourite;
                case FileBasedOnlineSources.RecentKey:
                    return x.WasUsedRecently;
                default:
                    return x.ReferencedFrom(_currentList.Id);
            }
        }

        public OnlineViewModel() {
            Instance = this;
            // CM’s main list plus favourites and recent, so their stars and the Recent list work from the start.
            _pack = OnlineManager.Instance.GetSourcesPack(new[] { KunosOnlineSource.Key }
                    .Concat(ThirdPartyOnlineSourcesManager.Instance.List.Select(x => x.Id))
                    .Concat(new[] { FileBasedOnlineSources.RecentKey, FileBasedOnlineSources.FavouritesKey }).ToArray());
            // Screenshots: a filter and sorting that aren’t saved.
            if (Environment.GetEnvironmentVariable("ACTOOLS_ONLINE_FILTER") is string testFilter) _filter = testFilter;
            if (Environment.GetEnvironmentVariable("ACTOOLS_ONLINE_SORT") is string testSort) _sortMode = testSort;
            var listId = Environment.GetEnvironmentVariable("ACTOOLS_ONLINE_LIST") ?? ValuesStorage.Get("Linux.Online.List", AllListId);
            _currentList = Lists.FirstOrDefault(x => x.Id == listId) ?? Lists[0];
            if (_currentList.Id != AllListId && _currentList.Id != FileBasedOnlineSources.HiddenKey) {
                OnlineManager.Instance.GetSourcesPack(_currentList.Id).EnsureLoadedAsync().ContinueWith(t => QueueRefresh());
            }
            OnlineManager.Instance.List.CollectionChanged += (s, e) => QueueRefresh();
            LoadAsync().Ignore();
        }

        private async Task LoadAsync() {
            Status = "Loading the server list…";
            try {
                await _pack.EnsureLoadedAsync();
                Status = _pack.Error != null ? $"Can’t load servers: {_pack.Error.Message}" : null;
                if (Environment.GetEnvironmentVariable("ACTOOLS_ONLINE_FAV_TEST") == "1") { // favourites the first server (use a test data folder)
                    Refresh();
                    var first = Items.FirstOrDefault();
                    if (first != null) {
                        first.IsFavourite = true;
                        await Task.Delay(500);
                        CurrentList = Lists.First(x => x.Id == FileBasedOnlineSources.FavouritesKey);
                        Selected = first;
                    }
                }
            } catch (Exception e) when (!e.IsCancelled()) {
                Status = $"Can’t load servers: {e.Message}";
            }
            Refresh();
            if (Environment.GetEnvironmentVariable("ACTOOLS_ONLINE_SELECT_EXTENDED") == "1") { // screenshots: a server with CM’s extended info
                Selected = Items.Where(x => x.HasDetails && x.CurrentDriversCount > 0).FirstOrDefault() ?? Items.FirstOrDefault(x => x.HasDetails);
                await Task.Delay(4000);
                Console.WriteLine($"[online] {Selected?.DisplayName}; extended {Selected?.ExtendedMode}\n  description: {DescriptionText}\n"
                        + $"  conditions: {ConditionsText}\n  rules: {RulesText}");
            }
        }

        private string _status;

        public string Status {
            get => _status;
            private set => Apply(value, ref _status);
        }

        private string _filter = ValuesStorage.Get("Linux.Online.Filter", "");

        public string Filter {
            get => _filter;
            set => Apply(value ?? "", ref _filter, () => {
                ValuesStorage.Set("Linux.Online.Filter", value);
                Refresh();
            });
        }

        private bool _hideEmpty = ValuesStorage.Get("Linux.Online.HideEmpty", false);

        public bool HideEmpty {
            get => _hideEmpty;
            set => Apply(value, ref _hideEmpty, () => {
                ValuesStorage.Set("Linux.Online.HideEmpty", value);
                Refresh();
            });
        }

        private bool _hideFull = ValuesStorage.Get("Linux.Online.HideFull", false);

        public bool HideFull {
            get => _hideFull;
            set => Apply(value, ref _hideFull, () => {
                ValuesStorage.Set("Linux.Online.HideFull", value);
                Refresh();
            });
        }

        private bool _onlyAvailable = ValuesStorage.Get("Linux.Online.OnlyAvailable", false);

        /// <summary>Only servers whose cars and track are installed.</summary>
        public bool OnlyAvailable {
            get => _onlyAvailable;
            set => Apply(value, ref _onlyAvailable, () => {
                ValuesStorage.Set("Linux.Online.OnlyAvailable", value);
                Refresh();
            });
        }

        private string _summary;

        public string Summary {
            get => _summary;
            private set => Apply(value, ref _summary);
        }

        private void QueueRefresh() {
            if (_refreshQueued) return;
            _refreshQueued = true;
            Dispatcher.UIThread.Post(() => {
                _refreshQueued = false;
                Refresh();
            }, DispatcherPriority.Background);
        }

        public IReadOnlyList<string> SortModes { get; } = new[] { "Players", "Name", "Ping", "Free slots", "Cars" };

        private string _sortMode = ValuesStorage.Get("Linux.Online.Sort", "Players");

        public string SortMode {
            get => _sortMode;
            set => Apply(value ?? "Players", ref _sortMode, () => {
                ValuesStorage.Set("Linux.Online.Sort", _sortMode);
                Refresh();
            });
        }

        private IEnumerable<ServerEntry> Sort(IEnumerable<ServerEntry> list) {
            var byName = StringComparer.CurrentCultureIgnoreCase;
            switch (_sortMode) {
                case "Name":
                    return list.OrderBy(x => x.SortingName, byName);
                case "Ping":
                    return list.OrderBy(x => x.Ping ?? long.MaxValue).ThenBy(x => x.SortingName, byName);
                case "Free slots":
                    return list.OrderByDescending(x => x.Capacity - x.CurrentDriversCount).ThenBy(x => x.SortingName, byName);
                case "Cars":
                    return list.OrderByDescending(x => x.Cars?.Count ?? 0).ThenBy(x => x.SortingName, byName);
                default:
                    return list.OrderByDescending(x => x.CurrentDriversCount).ThenBy(x => x.SortingName, byName);
            }
        }

        // CM’s server filter syntax (“track:spa”, “drivers>5”, “car:bmw & !full”…) when the text uses it; plain words
        // also match car and track names, as before.
        private static readonly char[] FilterSyntax = { ':', '<', '>', '=', '&', '|', '!', '(', ')' };

        private Func<ServerEntry, bool> CreateFilter() {
            var text = (_filter ?? "").Trim();
            if (text.Length == 0) return x => true;
            if (text.IndexOfAny(FilterSyntax) != -1) {
                try {
                    var filter = StringBasedFilter.Filter.Create(AcManager.Tools.Filters.Testers.ServerEntryTester.Instance, text);
                    return filter.Test;
                } catch (Exception e) {
                    Logging.Warning(e);
                }
            }
            var words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return x => words.All(w => Matches(x, w));
        }

        private void Refresh() {
            var all = OnlineManager.Instance.List.ToList();
            var test = CreateFilter();
            var list = Sort(all.Where(InCurrentList)
                    .Where(x => !HideEmpty || x.CurrentDriversCount > 0)
                    .Where(x => !HideFull || x.CurrentDriversCount < x.Capacity)
                    .Where(x => !OnlyAvailable || x.IsAvailable)
                    .Where(test))
                    .ToList();
            QuickDriveViewModel.Replace(Items, list);
            var inList = all.Count(InCurrentList);
            Summary = list.Count == inList ? $"{inList} servers" : $"{list.Count} of {inList} servers";
            if (_pending is var (ip, port, password)) {
                var server = all.FirstOrDefault(x => x.Ip == ip && (port == null || x.PortHttp == port));
                if (server != null) {
                    _pending = null;
                    if (!list.Contains(server)) {
                        _filter = "";
                        OnPropertyChanged(nameof(Filter));
                        list = all.OrderByDescending(x => x.CurrentDriversCount).ToList();
                        QuickDriveViewModel.Replace(Items, list);
                    }
                    if (password != null) server.Password = password;
                    Selected = server;
                    return;
                }
            }
            if (_selected == null || !list.Contains(_selected)) Selected = list.FirstOrDefault();
        }

        private static bool Matches(ServerEntry server, string word) {
            bool Has(string s) => s?.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0;
            return Has(server.DisplayName) || Has(server.TrackId) || Has(server.Track?.DisplayName) || Has(server.Country)
                    || server.Cars?.Any(x => Has(x.Id) || Has(x.DisplayName)) == true;
        }

        private ServerEntry _selected;

        public ServerEntry Selected {
            get => _selected;
            set => Apply(value, ref _selected, () => {
                OnPropertyChanged(nameof(CarsText));
                OnPropertyChanged(nameof(DriversText));
                OnPropertyChanged(nameof(SessionsText));
                OnPropertyChanged(nameof(DescriptionText));
                OnPropertyChanged(nameof(ConditionsText));
                OnPropertyChanged(nameof(RulesText));
                // Cars, drivers and sessions come from the server itself.
                value?.Update(ServerEntry.UpdateMode.Full, true).ContinueWith(t => Dispatcher.UIThread.Post(() => {
                    if (_selected != value) return;
                    OnPropertyChanged(nameof(CarsText));
                    OnPropertyChanged(nameof(DriversText));
                    OnPropertyChanged(nameof(SessionsText));
                    OnPropertyChanged(nameof(DescriptionText));
                    OnPropertyChanged(nameof(ConditionsText));
                    OnPropertyChanged(nameof(RulesText));
                }));
            });
        }

        public string CarsText => _selected?.Cars == null ? null
                : string.Join(", ", _selected.Cars.Select(x => x.DisplayName + (x.TryCarObject == null && x.CarWrapper == null ? " (missing)" : "")));

        public string DriversText {
            get {
                var drivers = _selected?.CurrentDrivers;
                if (drivers == null || drivers.Count == 0) {
                    return _selected?.CurrentDriversCount > 0 ? $"{_selected.CurrentDriversCount} connected" : "nobody connected";
                }
                var names = drivers.Select(x => x.Name).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                return names.Count == 0 ? $"{drivers.Count} connected (names hidden by the server)" : string.Join(", ", names);
            }
        }

        public string SessionsText => _selected?.Sessions == null ? null
                : string.Join(" · ", _selected.Sessions.Select(x => x.DisplayType + (x.IsActive ? " (now)" : "")));

        /// <summary>The server’s own description (CM’s extended information, which CSP servers give), BB codes removed.</summary>
        public string DescriptionText {
            get {
                var text = _selected?.Description;
                if (string.IsNullOrWhiteSpace(text)) return null;
                text = System.Text.RegularExpressions.Regex.Replace(text, @"\[br\]", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                text = System.Text.RegularExpressions.Regex.Replace(text, @"\[/?(?:b|i|u|s|url|img|color|size|h\d?|mono|small)(?:=[^\]]*)?\]", "",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return text.Trim();
            }
        }

        /// <summary>Weather, temperatures, wind and grip, when the server gives them (CM’s extended information).</summary>
        public string ConditionsText {
            get {
                var s = _selected;
                if (s == null || !s.ExtendedMode) return null;
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(s.WeatherDisplayName)) parts.Add(s.WeatherDisplayName);
                if (s.AmbientTemperature.HasValue) {
                    parts.Add($"{s.AmbientTemperature:F0} °C" + (s.RoadTemperature.HasValue ? $" (road {s.RoadTemperature:F0} °C)" : ""));
                }
                if (s.WindSpeed > 0) parts.Add($"wind {s.WindSpeed:F0} km/h" + (s.DisplayWindDirection != null ? $" from {s.DisplayWindDirection}" : ""));
                if (s.Grip.HasValue) parts.Add($"grip {s.Grip:F0}%" + (s.GripTransfer.HasValue ? $", {s.GripTransfer:F0}% kept between sessions" : ""));
                if (!string.IsNullOrEmpty(s.City)) parts.Add(s.City);
                if (s.FrequencyHz > 0) parts.Add($"{s.FrequencyHz} Hz");
                return parts.Count == 0 ? null : string.Join(" · ", parts);
            }
        }

        /// <summary>Assists and rules the server sets (CM’s extended information).</summary>
        public string RulesText {
            get {
                var a = _selected?.AssistsInformation;
                if (a == null) return null;
                string State(AcManager.Tools.Objects.ServerPresetAssistState x) =>
                        x.ToString().Replace("Factory", "as the car").ToLowerInvariant();
                var parts = new List<string> {
                    "ABS " + State(a.AbsState), "TC " + State(a.TractionControlState),
                    a.StabilityAllowed ? "stability allowed" : "no stability control",
                    a.AutoclutchAllowed ? "auto clutch allowed" : "no auto clutch",
                    a.TyreBlankets ? "tyre blankets" : "cold tyres",
                    $"fuel ×{a.FuelRate / 100d:0.##}", $"tyre wear ×{a.TyreWearRate / 100d:0.##}", $"damage {a.DamageMultiplier}%",
                    $"{a.AllowedTyresOut} tyres out allowed"
                };
                if (a.ForceVirtualMirror) parts.Add("virtual mirror forced");
                if (_selected.MaxContactsPerKm > 0) parts.Add($"max {_selected.MaxContactsPerKm} contacts per km");
                return string.Join(" · ", parts);
            }
        }

        public IReadOnlyList<string> SourceNames => _pack.SourceWrappers.Select(x => x.Id).ToList();
    }
}
