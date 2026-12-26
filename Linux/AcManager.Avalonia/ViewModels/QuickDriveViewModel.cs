using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Data;
using AcManager.Tools.GameProperties;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcManager.Tools.SemiGui;
using AcTools.Processes;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;
using StringBasedFilter;

namespace AcManager.Avalonia.ViewModels {
    public enum QuickDriveMode {
        Practice,
        Hotlap,
        Race,
        TrackDay,
        // Added later: stored by name, so the order here doesn’t matter for saved settings.
        Weekend,
        TimeAttack,
        Drift,
        Drag,
        Csp // one of Custom Shaders Patch’s new modes (SelectedCspMode)
    }

    /// <summary>Where AI opponents’ cars come from.</summary>
    public enum OpponentsSource {
        SameCar,
        Filter,
        Grid, // hand-made (RaceGrid)
        SameGroup, // the player’s car with its parent and siblings (CM’s “same group”)
        GridType, // one of CM’s data-file modes (GridTypes.cs)
        Candidates // cars picked by hand, each with a priority (CM’s “manual” candidates)
    }

    /// <summary>A handpicked opponent car; Priority is how many times it goes into the draw (CM’s CandidatePriority).</summary>
    public sealed class CandidateEntry : NotifyPropertyChanged {
        public CandidateEntry(CarObject car, int priority = 1) {
            Car = car;
            _priority = priority;
        }

        public CarObject Car { get; }

        private int _priority;

        public int Priority {
            get => _priority;
            set => Apply(Math.Max(1, Math.Min(10, value)), ref _priority);
        }
    }

    /// <summary>
    /// Quick Drive: pick a car, skin, track, layout and conditions, then start through CM’s GameWrapper (Proton on Linux).
    /// Uses the same objects, filters and race settings code as the Windows app.
    /// </summary>
    public sealed class QuickDriveViewModel : NotifyPropertyChanged {
        private const string KeyCar = "Linux.QuickDrive.Car";
        private const string KeyTrack = "Linux.QuickDrive.Track";
        private const string KeyMode = "Linux.QuickDrive.Mode";
        private const string KeyTime = "Linux.QuickDrive.Time";
        private const string KeyTemperature = "Linux.QuickDrive.Temperature";
        private const string KeyWeather = "Linux.QuickDrive.Weather";
        private const string KeyTrackState = "Linux.QuickDrive.TrackState";
        private const string KeyOpponents = "Linux.QuickDrive.Opponents";
        private const string KeyOpponentsSource = "Linux.QuickDrive.OpponentsSource";
        private const string KeyOpponentsFilter = "Linux.QuickDrive.OpponentsFilter";
        private const string KeyAiLevel = "Linux.QuickDrive.AiLevel";
        private const string KeyAiLevelMin = "Linux.QuickDrive.AiLevelMin";
        private const string KeyAiLevelReverse = "Linux.QuickDrive.AiLevelReverse";
        private const string KeyAiLevelPowerRatio = "Linux.QuickDrive.AiLevelPowerRatio";
        private const string KeyAiLevelRandom = "Linux.QuickDrive.AiLevelRandom";
        private const string KeyAiAggression = "Linux.QuickDrive.AiAggression";
        private const string KeyAiLevelRange = "Linux.QuickDrive.AiLevelRange";
        private const string KeyAiAggressionMin = "Linux.QuickDrive.AiAggressionMin";
        private const string KeyAiAggressionRange = "Linux.QuickDrive.AiAggressionRange";
        private const string KeyAiAggressionReverse = "Linux.QuickDrive.AiAggressionReverse";
        private const string KeyAiAggressionRandom = "Linux.QuickDrive.AiAggressionRandom";
        private const string KeyLaps = "Linux.QuickDrive.Laps";
        private const string KeyStartingPosition = "Linux.QuickDrive.StartingPosition";
        private const string KeyPracticeDuration = "Linux.QuickDrive.PracticeDuration";
        private const string KeyQualificationDuration = "Linux.QuickDrive.QualificationDuration";
        private const string KeyDragMatches = "Linux.QuickDrive.DragMatches";
        private const string KeyPenalties = "Linux.QuickDrive.Penalties";
        private const string KeyJumpStartPenalty = "Linux.QuickDrive.JumpStartPenalty";
        private const string KeyGhostCar = "Linux.QuickDrive.GhostCar";
        private const string KeyDriftStartType = "Linux.QuickDrive.DriftStartType";

        public ObservableCollection<CarObject> Cars { get; } = new ObservableCollection<CarObject>();
        public ObservableCollection<TrackObject> Tracks { get; } = new ObservableCollection<TrackObject>();
        public ObservableCollection<WeatherObject> Weathers { get; } = new ObservableCollection<WeatherObject>();
        private const string KeyCustomTrackState = "Linux.QuickDrive.TrackState.Custom";

        /// <summary>“Custom”: grip values set by hand, as CM’s track state editor (no PRESET in race.ini).</summary>
        private readonly Game.TrackPropertiesPreset _customTrackState = LoadCustomTrackState();

        private static Game.TrackPropertiesPreset LoadCustomTrackState() {
            var v = (ValuesStorage.Get<string>(KeyCustomTrackState) ?? "").Split(';')
                    .Select(x => double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : (double?)null).ToArray();
            return new Game.TrackPropertiesPreset("Custom", new Game.TrackProperties {
                Preset = null,
                SessionStart = v.Length == 4 ? v[0] : 95, SessionTransfer = v.Length == 4 ? v[1] : 90,
                Randomness = v.Length == 4 ? v[2] : 2, LapGain = v.Length == 4 ? v[3] : 132
            });
        }

        private void SaveCustomTrackState() {
            var p = _customTrackState.Properties;
            ValuesStorage.Set(KeyCustomTrackState, string.Join(";", new[] { p.SessionStart, p.SessionTransfer, p.Randomness, p.LapGain }
                    .Select(x => (x ?? 0d).ToString(System.Globalization.CultureInfo.InvariantCulture))));
            OnPropertyChanged(nameof(CustomTrackStateSummary));
        }

        private IReadOnlyList<Game.TrackPropertiesPreset> _trackStates;

        public IReadOnlyList<Game.TrackPropertiesPreset> TrackStates
            => _trackStates ?? (_trackStates = Game.DefaultTrackPropertiesPresets.Append(_customTrackState).ToList());

        public bool IsCustomTrackState => _selectedTrackState == _customTrackState;

        public double CustomGripStart {
            get => _customTrackState.Properties.SessionStart ?? 95;
            set => SetCustom(() => _customTrackState.Properties.SessionStart = Math.Round(value, 1));
        }

        public double CustomGripTransfer {
            get => _customTrackState.Properties.SessionTransfer ?? 90;
            set => SetCustom(() => _customTrackState.Properties.SessionTransfer = Math.Round(value));
        }

        public double CustomGripRandomness {
            get => _customTrackState.Properties.Randomness ?? 2;
            set => SetCustom(() => _customTrackState.Properties.Randomness = Math.Round(value, 1));
        }

        public double CustomLapGain {
            get => _customTrackState.Properties.LapGain ?? 132;
            set => SetCustom(() => _customTrackState.Properties.LapGain = Math.Round(value));
        }

        public string CustomTrackStateSummary => $"grip {CustomGripStart:0.#}%, transfer {CustomGripTransfer:0}%, random {CustomGripRandomness:0.#}%, "
                + $"+1% per {CustomLapGain:0} laps";

        private void SetCustom(Action change) {
            change();
            SaveCustomTrackState();
            OnPropertyChanged(nameof(CustomGripStart));
            OnPropertyChanged(nameof(CustomGripTransfer));
            OnPropertyChanged(nameof(CustomGripRandomness));
            OnPropertyChanged(nameof(CustomLapGain));
        }
        public IReadOnlyList<QuickDriveMode> Modes { get; } = new[] {
            QuickDriveMode.Practice, QuickDriveMode.Hotlap, QuickDriveMode.TimeAttack, QuickDriveMode.Drift, QuickDriveMode.Drag,
            QuickDriveMode.Race, QuickDriveMode.Weekend, QuickDriveMode.TrackDay, QuickDriveMode.Csp
        };

        #region CSP modes
        private const string KeyCspMode = "Linux.QuickDrive.CspMode";

        /// <summary>CSP’s new modes (extension/lua/new-modes), found by CM’s own scan once CSP is detected.</summary>
        public ObservableCollection<CspNewMode> CspModes { get; } = new ObservableCollection<CspNewMode>();

        private CspNewMode _selectedCspMode;

        public CspNewMode SelectedCspMode {
            get => _selectedCspMode;
            set {
                if (!Apply(value, ref _selectedCspMode)) return;
                if (value != null) ValuesStorage.Set(KeyCspMode, value.Id);
                RaiseModeChanged();
            }
        }

        public bool IsCspMode => _mode == QuickDriveMode.Csp;

        public bool CspModeHasSettings => IsCspMode && _selectedCspMode?.HasSettings == true;

        public string CspModesStatus => IsCspMode && CspModes.Count == 0
                ? "No Custom Shaders Patch modes found: they come with CSP (extension/lua/new-modes)." : null;

        /// <summary>The mode’s own limits on cars and tracks, as CM shows them.</summary>
        public string CspModeWarning => IsCspMode ? _selectedCspMode?.CheckFits(_selectedCar, _selectedLayout) : null;

        private bool _cspModesWatched;

        private void LoadCspModes() {
            var holder = NewRaceModeData.Instance;
            if (!_cspModesWatched) {
                _cspModesWatched = true;
                holder.Reloaded += (s, e) => global::Avalonia.Threading.Dispatcher.UIThread.Post(LoadCspModes);
            }
            var list = holder.Items.Select(x => {
                try {
                    return new CspNewMode(x);
                } catch (Exception e) {
                    Logging.Warning(e);
                    return null;
                }
            }).Where(x => x != null).OrderBy(x => x.DisplayName).ToList();
            var selectedId = _selectedCspMode?.Id ?? ValuesStorage.Get<string>(KeyCspMode);
            Replace(CspModes, list);
            _selectedCspMode = list.FirstOrDefault(x => x.Id == selectedId) ?? list.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedCspMode));
            RaiseModeChanged();
        }
        #endregion
        public IReadOnlyList<Game.StartType> DriftStartTypes { get; } = new[] { Game.StartType.Pit, Game.StartType.RegularStart };
        public IReadOnlyList<OpponentsSource> OpponentsSources { get; } = new[] {
            OpponentsSource.SameCar, OpponentsSource.SameGroup, OpponentsSource.Filter, OpponentsSource.GridType, OpponentsSource.Candidates,
            OpponentsSource.Grid
        };

        private const string KeyCandidates = "Linux.QuickDrive.Candidates";

        /// <summary>Handpicked opponents’ cars (“Candidates”): opponents are drawn from these, weighted by priority.</summary>
        public ObservableCollection<CandidateEntry> Candidates { get; } = new ObservableCollection<CandidateEntry>();

        public bool ShowCandidates => HasOpponents && _opponentsSource == OpponentsSource.Candidates;

        public string CandidatesSummary => Candidates.Count == 0 ? "No candidates"
                : Candidates.Count == 1 ? "1 candidate" : $"{Candidates.Count} candidates";

        /// <summary>As CM: adding a car that’s already there raises its priority instead.</summary>
        public void AddCandidate(CarObject car) {
            if (car == null) return;
            var existing = Candidates.FirstOrDefault(x => x.Car == car);
            if (existing != null) existing.Priority++;
            else Candidates.Add(new CandidateEntry(car));
        }

        /// <summary>“id:priority;…”, as stored and in presets.</summary>
        public string CandidatesString {
            get => string.Join(";", Candidates.Select(x => x.Priority == 1 ? x.Car.Id : $"{x.Car.Id}:{x.Priority}"));
            set {
                _loadingCandidates = true;
                try {
                    Candidates.Clear();
                    foreach (var piece in (value ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) {
                        var parts = piece.Split(':');
                        var car = CarsManager.Instance.GetById(parts[0]);
                        if (car == null) continue; // not installed (any more)
                        Candidates.Add(new CandidateEntry(car, parts.Length > 1 && int.TryParse(parts[1], out var p) ? p : 1));
                    }
                } finally {
                    _loadingCandidates = false;
                }
                SaveCandidates();
            }
        }

        private bool _loadingCandidates;

        private void SaveCandidates() {
            if (_loadingCandidates) return;
            ValuesStorage.Set(KeyCandidates, CandidatesString);
            OnPropertyChanged(nameof(CandidatesSummary));
        }

        private void InitCandidates() {
            Candidates.CollectionChanged += (s, e) => {
                foreach (var item in e.NewItems?.OfType<CandidateEntry>() ?? Enumerable.Empty<CandidateEntry>()) {
                    item.PropertyChanged += (o, a) => SaveCandidates();
                }
                SaveCandidates();
            };
            CandidatesString = ValuesStorage.Get<string>(KeyCandidates);
        }

        private const string KeyGridType = "Linux.QuickDrive.GridType";

        /// <summary>CM’s extra random modes, from its data files.</summary>
        public IReadOnlyList<GridType> GridTypes => GridType.Load();

        private GridType _selectedGridType;

        public GridType SelectedGridType {
            get => _selectedGridType ?? (_selectedGridType = GridTypes.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(KeyGridType)) ?? GridTypes.FirstOrDefault());
            set {
                if (value == null || ReferenceEquals(value, _selectedGridType)) return;
                _selectedGridType = value;
                ValuesStorage.Set(KeyGridType, value.Id);
                OnPropertyChanged();
            }
        }

        public bool ShowGridTypes => HasOpponents && _opponentsSource == OpponentsSource.GridType;

        /// <summary>Opponents set one by one (“Custom grid”), as CM’s race grid editor.</summary>
        public RaceGrid Grid { get; } = new RaceGrid();

        public QuickDriveAssists Assists { get; } = new QuickDriveAssists();

        public QuickDriveViewModel() {
            // Units picked in settings → appearance.
            SettingsHolder.Common.PropertyChanged += (s, e) => {
                OnPropertyChanged(nameof(DisplayTemperature));
                OnPropertyChanged(nameof(DisplayRoadTemperature));
                OnPropertyChanged(nameof(DisplayTime));
            };
            var cars = CarsManager.Instance.Enabled;
            var tracks = TracksManager.Instance.Enabled;
            ((INotifyCollectionChanged)cars).CollectionChanged += (s, e) => RefreshCars();
            ((INotifyCollectionChanged)tracks).CollectionChanged += (s, e) => RefreshTracks();

            ((INotifyCollectionChanged)WeatherManager.Instance.Enabled).CollectionChanged += (s, e) => RefreshWeathers();

            RefreshCars();
            RefreshTracks();
            RefreshWeathers();

            SelectedCar = CarsManager.Instance.GetById(ValuesStorage.Get<string>(KeyCar) ?? "ks_mazda_mx5_cup") ?? Cars.FirstOrDefault();
            var trackId = ValuesStorage.Get<string>(KeyTrack) ?? "magione";
            SelectedTrack = TracksManager.Instance.GetById(trackId.Split('/')[0]) ?? Tracks.FirstOrDefault();
            SelectedLayout = Layouts.FirstOrDefault(x => x.IdWithLayout == trackId) ?? Layouts.FirstOrDefault();

            _mode = ValuesStorage.Get(KeyMode, QuickDriveMode.Practice);
            _time = ValuesStorage.Get(KeyTime, 13d * 3600);
            _temperature = ValuesStorage.Get(KeyTemperature, 22d);
            _selectedWeather = Weathers.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(KeyWeather))
                    ?? Weathers.FirstOrDefault(x => x.Id == "3_clear") ?? Weathers.FirstOrDefault();
            _selectedTrackState = TrackStates.FirstOrDefault(x => x.Name == ValuesStorage.Get<string>(KeyTrackState))
                    ?? Game.GetDefaultTrackPropertiesPreset();

            LoadCspModes();
            Grid.Changed += (s, e) => {
                OnPropertyChanged(nameof(GridSummary));
                OnPropertyChanged(nameof(DisplayStartingPosition));
            };
            _opponents = ValuesStorage.Get(KeyOpponents, 7);
            _opponentsSource = ValuesStorage.Get(KeyOpponentsSource, OpponentsSource.SameCar);
            InitCandidates();
            _opponentsFilter = ValuesStorage.Get(KeyOpponentsFilter, "");
            _aiLevel = ValuesStorage.Get(KeyAiLevel, 92d);
            // Before the range, opponents got the level minus up to 3: start from that spread.
            _aiLevelMin = Math.Min(_aiLevel, ValuesStorage.Get(KeyAiLevelMin, Math.Max(70d, _aiLevel - 3d)));
            _aiLevelReverse = ValuesStorage.Get(KeyAiLevelReverse, false);
            _aiLevelPowerRatio = ValuesStorage.Get(KeyAiLevelPowerRatio, false);
            _aiLevelRandom = ValuesStorage.Get(KeyAiLevelRandom, 0.1);
            _aiAggression = ValuesStorage.Get(KeyAiAggression, 20d);
            _aiLevelRange = ValuesStorage.Get(KeyAiLevelRange, true);
            _aiAggressionMin = Math.Min(_aiAggression, ValuesStorage.Get(KeyAiAggressionMin, Math.Max(0d, _aiAggression - 10d)));
            _aiAggressionRange = ValuesStorage.Get(KeyAiAggressionRange, false);
            _aiAggressionReverse = ValuesStorage.Get(KeyAiAggressionReverse, false);
            _aiAggressionRandom = ValuesStorage.Get(KeyAiAggressionRandom, 0.1);
            _laps = ValuesStorage.Get(KeyLaps, 5);
            _startingPosition = ValuesStorage.Get(KeyStartingPosition, 0);
            // Same defaults as CM on Windows.
            _practiceDuration = ValuesStorage.Get(KeyPracticeDuration, 15);
            _qualificationDuration = ValuesStorage.Get(KeyQualificationDuration, 30);
            _dragMatches = ValuesStorage.Get(KeyDragMatches, 10);
            _penalties = ValuesStorage.Get(KeyPenalties, true);
            _jumpStartPenalty = ValuesStorage.Get(KeyJumpStartPenalty, Game.JumpStartPenaltyType.DriveThrough);
            _ghostCar = ValuesStorage.Get(KeyGhostCar, true);
            _driftStartType = DriftStartTypes.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>(KeyDriftStartType)) ?? Game.StartType.Pit;
        }

        #region Cars
        private string _carsFilter = "";

        /// <summary>CM’s filter syntax: words, or things like “bhp>300”, “brand:ferrari”, “kunos+”.</summary>
        public string CarsFilter {
            get => _carsFilter;
            set {
                if (Apply(value ?? "", ref _carsFilter)) RefreshCars();
            }
        }

        private NameChanges _carNames, _trackNames;

        private static Action Later(Action refresh) {
            var queued = false;
            return () => {
                if (queued) return;
                queued = true;
                global::Avalonia.Threading.Dispatcher.UIThread.Post(() => {
                    queued = false;
                    refresh();
                }, global::Avalonia.Threading.DispatcherPriority.Background);
            };
        }

        private void RefreshCars() {
            (_carNames ?? (_carNames = new NameChanges(Later(RefreshCars)))).Follow(CarsManager.Instance.Enabled);
            var filter = string.IsNullOrWhiteSpace(_carsFilter) ? null : Filter.Create(CarObjectTester.Instance, _carsFilter);
            var list = CarsManager.Instance.Enabled.Where(x => filter?.Test(x) != false).OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            var carsRefilled = Replace(Cars, list);

            // Keep the selection shown after the list changed; a car removed from disk gives way to the first one.
            if (_selectedCar != null) {
                var actual = CarsManager.Instance.GetById(_selectedCar.Id) ?? list.FirstOrDefault();
                if (actual != null && !ReferenceEquals(actual, _selectedCar)) SelectedCar = actual;
                else if (carsRefilled) Reselect(ref _selectedCar, () => OnPropertyChanged(nameof(SelectedCar)));
            }
        }

        private CarObject _selectedCar;

        public CarObject SelectedCar {
            get => _selectedCar;
            set {
                if (value == null || !Apply(value, ref _selectedCar)) return;
                if (_carSetup != null && _carSetup.CarId != value.Id) CarSetup = null;
                OnPropertyChanged(nameof(CspModeWarning));
                ValuesStorage.Set(KeyCar, value.Id);
                LoadSkinsAsync(value).Ignore();
            }
        }

        private CarSetupObject _carSetup;

        /// <summary>
        /// A saved setup to start with (from the car page’s setups list), as CM’s “drive with this setup”: passed to
        /// CSP as `_EXT_SETUP_FILENAME` (a path as AC sees it under Proton). Not remembered between runs, as in CM.
        /// </summary>
        public CarSetupObject CarSetup {
            get => _carSetup;
            set {
                if (!Apply(value, ref _carSetup)) return;
                OnPropertyChanged(nameof(CarSetupLabel));
                OnPropertyChanged(nameof(HasCarSetup));
            }
        }

        public bool HasCarSetup => _carSetup != null;

        public string CarSetupLabel => _carSetup == null ? null
                : $"Setup: {_carSetup.DisplayName}" + (_carSetup.Track != null ? $" (for {_carSetup.Track.DisplayName})" : " (generic)");

        private DelegateCommand _clearCarSetupCommand;
        public DelegateCommand ClearCarSetupCommand => _clearCarSetupCommand ?? (_clearCarSetupCommand = new DelegateCommand(() => CarSetup = null));

        private string CarSetupFilename(CarObject car) {
            return _carSetup != null && _carSetup.CarId == car?.Id
                    ? AcTools.Platform.ProtonEnvironment.Instance.ToWindowsPath(_carSetup.Location) : null;
        }

        private IReadOnlyList<CarSkinObject> _skins = new CarSkinObject[0];

        public IReadOnlyList<CarSkinObject> Skins {
            get => _skins;
            private set => Apply(value, ref _skins);
        }

        private async Task LoadSkinsAsync(CarObject car) {
            await car.SkinsManager.EnsureLoadedAsync();
            if (car != _selectedCar) return;
            Skins = car.EnabledOnlySkins.ToList();
            SelectedSkin = car.SelectedSkin ?? Skins.FirstOrDefault();
        }

        private CarSkinObject _selectedSkin;

        public CarSkinObject SelectedSkin {
            get => _selectedSkin;
            set {
                if (!Apply(value, ref _selectedSkin)) return;
                if (value != null && _selectedCar != null) _selectedCar.SelectedSkin = value;
            }
        }
        #endregion

        #region Tracks
        private string _tracksFilter = "";

        public string TracksFilter {
            get => _tracksFilter;
            set {
                if (Apply(value ?? "", ref _tracksFilter)) RefreshTracks();
            }
        }

        private void RefreshWeathers() {
            var selectedId = _selectedWeather?.Id;
            Replace(Weathers, WeatherManager.Instance.Enabled.OrderBy(x => x.DisplayName).ToList());
            if (selectedId != null) {
                SelectedWeather = Weathers.FirstOrDefault(x => x.Id == selectedId) ?? Weathers.FirstOrDefault(x => x.Id == "3_clear") ?? Weathers.FirstOrDefault();
            }
        }

        private void RefreshTracks() {
            (_trackNames ?? (_trackNames = new NameChanges(Later(RefreshTracks)))).Follow(TracksManager.Instance.Enabled);
            var filter = string.IsNullOrWhiteSpace(_tracksFilter) ? null : Filter.Create(TrackObjectTester.Instance, _tracksFilter);
            var list = TracksManager.Instance.Enabled.Where(x => filter?.Test(x) != false).OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            var tracksRefilled = Replace(Tracks, list);

            if (_selectedTrack != null) {
                var actual = TracksManager.Instance.GetById(_selectedTrack.Id) ?? list.FirstOrDefault();
                if (actual != null && !ReferenceEquals(actual, _selectedTrack)) SelectedTrack = actual;
                else if (tracksRefilled) Reselect(ref _selectedTrack, () => OnPropertyChanged(nameof(SelectedTrack)));
            }
        }

        private TrackObject _selectedTrack;

        public TrackObject SelectedTrack {
            get => _selectedTrack;
            set {
                if (value == null || !Apply(value, ref _selectedTrack)) return;
                Layouts = value.MultiLayouts?.ToList() ?? new List<TrackObjectBase> { value };
                SelectedLayout = value.SelectedLayout ?? Layouts.FirstOrDefault();
                OnPropertyChanged(nameof(HasLayouts));
            }
        }

        private IReadOnlyList<TrackObjectBase> _layouts = new TrackObjectBase[0];

        public IReadOnlyList<TrackObjectBase> Layouts {
            get => _layouts;
            private set => Apply(value, ref _layouts);
        }

        public bool HasLayouts => _layouts.Count > 1;

        private TrackObjectBase _selectedLayout;

        public TrackObjectBase SelectedLayout {
            get => _selectedLayout;
            set {
                if (value == null || !Apply(value, ref _selectedLayout)) return;
                ValuesStorage.Set(KeyTrack, value.IdWithLayout);
                if (_selectedTrack?.MultiLayouts != null) _selectedTrack.SelectedLayout = value;
                OnPropertyChanged(nameof(MaxOpponents));
                OnPropertyChanged(nameof(GridSummary));
                OnPropertyChanged(nameof(AiWarning));
                OnPropertyChanged(nameof(CspModeWarning));
                OnPropertyChanged(nameof(DisplayStartingPosition));
            }
        }
        #endregion

        #region Conditions
        private QuickDriveMode _mode;

        public QuickDriveMode Mode {
            get => _mode;
            set {
                if (!Apply(value, ref _mode)) return;
                ValuesStorage.Set(KeyMode, value);
                RaiseModeChanged();
            }
        }

        private void RaiseModeChanged() {
            {
                OnPropertyChanged(nameof(IsCspMode));
                OnPropertyChanged(nameof(CspModeHasSettings));
                OnPropertyChanged(nameof(CspModesStatus));
                OnPropertyChanged(nameof(CspModeWarning));
                OnPropertyChanged(nameof(HasOpponents));
                OnPropertyChanged(nameof(HasOpponentsCount));
                OnPropertyChanged(nameof(HasAiLevel));
                OnPropertyChanged(nameof(HasGrid));
                OnPropertyChanged(nameof(IsRace));
                OnPropertyChanged(nameof(IsWeekend));
                OnPropertyChanged(nameof(IsDrift));
                OnPropertyChanged(nameof(IsDrag));
                OnPropertyChanged(nameof(HasModeOptions));
                OnPropertyChanged(nameof(HasPenalties));
                OnPropertyChanged(nameof(IsHotlap));
                OnPropertyChanged(nameof(ShowOpponentsFilter));
                OnPropertyChanged(nameof(ShowGrid));
                OnPropertyChanged(nameof(ShowCandidates));
                OnPropertyChanged(nameof(ShowOpponentsCount));
                OnPropertyChanged(nameof(AiWarning));
            }
        }

        private double _time;

        /// <summary>Seconds since midnight; AC accepts 8:00–18:00.</summary>
        public double Time {
            get => _time;
            set {
                value = Math.Round(value / 300) * 300;
                if (!Apply(value, ref _time)) return;
                ValuesStorage.Set(KeyTime, value);
                OnPropertyChanged(nameof(DisplayTime));
                OnPropertyChanged(nameof(DisplayRoadTemperature));
            }
        }

        public string DisplayTime => Platform.Units.TimeOfDay(_time);

        private double _temperature;

        public double Temperature {
            get => _temperature;
            set {
                value = Math.Round(value);
                if (!Apply(value, ref _temperature)) return;
                ValuesStorage.Set(KeyTemperature, value);
                OnPropertyChanged(nameof(DisplayTemperature));
                OnPropertyChanged(nameof(DisplayRoadTemperature));
            }
        }

        public string DisplayTemperature => Platform.Units.Temperature(_temperature);

        private double RoadTemperature => Game.ConditionProperties.GetRoadTemperature(_time, _temperature, _selectedWeather?.TemperatureCoefficient ?? 1d);

        public string DisplayRoadTemperature => "road " + Platform.Units.Temperature(RoadTemperature);

        #region Extended conditions (CM’s time speed, wind, random weather)
        private const string KeyTimeMultiplier = "Linux.QuickDrive.TimeMultiplier";
        private const string KeyWindMin = "Linux.QuickDrive.WindMin";
        private const string KeyWindMax = "Linux.QuickDrive.WindMax";
        private const string KeyWindDirection = "Linux.QuickDrive.WindDirection";
        private const string KeyWindRandomDirection = "Linux.QuickDrive.WindRandomDirection";
        private const string KeyRandomWeather = "Linux.QuickDrive.RandomWeather";

        private double _timeMultiplier = ValuesStorage.Get(KeyTimeMultiplier, 1d);

        /// <summary>How fast time goes in AC (TIME_MULT): 1 is real time.</summary>
        public double TimeMultiplier {
            get => _timeMultiplier;
            set {
                value = Math.Max(0, Math.Min(Math.Round(value), 60));
                if (!Apply(value, ref _timeMultiplier)) return;
                ValuesStorage.Set(KeyTimeMultiplier, value);
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private double _windSpeedMin = ValuesStorage.Get(KeyWindMin, 0d);

        public double WindSpeedMin {
            get => _windSpeedMin;
            set {
                value = Math.Max(0, Math.Min(Math.Round(value), 40));
                if (!Apply(value, ref _windSpeedMin)) return;
                ValuesStorage.Set(KeyWindMin, value);
                if (WindSpeedMax < value) WindSpeedMax = value;
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private double _windSpeedMax = ValuesStorage.Get(KeyWindMax, 0d);

        public double WindSpeedMax {
            get => _windSpeedMax;
            set {
                value = Math.Max(0, Math.Min(Math.Round(value), 40));
                if (!Apply(value, ref _windSpeedMax)) return;
                ValuesStorage.Set(KeyWindMax, value);
                if (WindSpeedMin > value) WindSpeedMin = value;
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private double _windDirection = ValuesStorage.Get(KeyWindDirection, 0d);

        /// <summary>Degrees, 0 is north.</summary>
        public double WindDirection {
            get => _windDirection;
            set {
                value = Math.Max(0, Math.Min(Math.Round(value), 359));
                if (!Apply(value, ref _windDirection)) return;
                ValuesStorage.Set(KeyWindDirection, value);
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private bool _windRandomDirection = ValuesStorage.Get(KeyWindRandomDirection, false);

        public bool WindRandomDirection {
            get => _windRandomDirection;
            set {
                if (!Apply(value, ref _windRandomDirection)) return;
                ValuesStorage.Set(KeyWindRandomDirection, value);
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private bool _randomWeather = ValuesStorage.Get(KeyRandomWeather, false);

        /// <summary>Picks a random weather at Go, as CM’s “Random weather”.</summary>
        public bool RandomWeather {
            get => _randomWeather;
            set {
                if (!Apply(value, ref _randomWeather)) return;
                ValuesStorage.Set(KeyRandomWeather, value);
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private const string KeyUseSpecificDate = "Linux.QuickDrive.UseSpecificDate";
        private const string KeySpecificDate = "Linux.QuickDrive.SpecificDate";

        private bool _useSpecificDate = ValuesStorage.Get(KeyUseSpecificDate, false);

        /// <summary>CM’s “specific date” (`__CM_DATE` in race.ini, used by CSP for the sun and the stars).</summary>
        public bool UseSpecificDate {
            get => _useSpecificDate;
            set {
                if (!Apply(value, ref _useSpecificDate)) return;
                ValuesStorage.Set(KeyUseSpecificDate, value);
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        private DateTime _specificDate = ValuesStorage.Get(KeySpecificDate, DateTime.Today);

        public DateTime SpecificDate {
            get => _specificDate;
            set {
                if (value.Year < 1971) value = DateTime.Today; // as CM: an unset date means today
                if (!Apply(value.Date, ref _specificDate)) return;
                ValuesStorage.Set(KeySpecificDate, _specificDate);
                OnPropertyChanged(nameof(SpecificDateOffset));
                OnPropertyChanged(nameof(ExtendedSummary));
            }
        }

        /// <summary>For Avalonia’s calendar date picker (nullable; clearing it keeps the date).</summary>
        public DateTime? SpecificDateOffset {
            get => _specificDate;
            set {
                if (value.HasValue) SpecificDate = value.Value.Date;
            }
        }

        private WeatherSpecificDate CreateSpecificDate() => new WeatherSpecificDate(_useSpecificDate, _specificDate);

        public string ExtendedSummary => string.Join(" · ", new[] {
            _useSpecificDate ? _specificDate.ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture) : null,
            _timeMultiplier == 1 ? null : $"time ×{_timeMultiplier:0}",
            _windSpeedMax <= 0 ? null : (_windSpeedMin == _windSpeedMax ? $"wind {_windSpeedMax:0}" : $"wind {_windSpeedMin:0}–{_windSpeedMax:0}") + " km/h"
                    + (_windRandomDirection ? ", random direction" : $" from {_windDirection:0}°"),
            _randomWeather ? "random weather" : null
        }.Where(x => x != null).DefaultIfEmpty("Time speed, wind…"));

        private string _realConditionsStatus;

        /// <summary>What “Use real time and weather” found, or why it couldn’t.</summary>
        public string RealConditionsStatus {
            get => _realConditionsStatus;
            private set => Apply(value, ref _realConditionsStatus);
        }

        private AsyncCommand _realConditionsCommand;

        /// <summary>
        /// CM’s real conditions, once: the track’s local time (from its location and time zone) and the weather there
        /// now (OpenWeather, through CM’s own services), mapped to an installed weather. Time and temperature are
        /// clamped to what AC accepts.
        /// </summary>
        public AsyncCommand RealConditionsCommand => _realConditionsCommand ??= new AsyncCommand(async () => {
            var track = _selectedLayout;
            if (track == null) return;
            RealConditionsStatus = "Looking up…";
            string time = null, weatherText = null;
            try {
                await RealConditionsHelper.UpdateConditionsAsync(track, false, true, value => {
                    var seconds = Math.Max(AcTools.CommonAcConsts.TimeMinimum, Math.Min(value.TimeOfDay.TotalSeconds, AcTools.CommonAcConsts.TimeMaximum));
                    Time = seconds;
                    time = "local time " + Platform.Units.TimeOfDay(value.TimeOfDay.TotalSeconds)
                            + (Math.Abs(seconds - value.TimeOfDay.TotalSeconds) > 60 ? " (outside AC’s 8:00–18:00)" : "");
                }, weather => {
                    Temperature = Math.Max(AcTools.CommonAcConsts.TemperatureMinimum, Math.Min(weather.Temperature, AcTools.CommonAcConsts.TemperatureMaximum));
                    var picked = weather.Type.TryToGetWeather((int)_time, _temperature);
                    if (picked != null) {
                        RandomWeather = false;
                        SelectedWeather = Weathers.FirstOrDefault(x => x.Id == picked.Id) ?? SelectedWeather;
                    }
                    WindDirection = (weather.WindDirection + 180) % 360;
                    WindSpeedMin = weather.WindSpeed * 3.6;
                    WindSpeedMax = weather.WindSpeed * 3.6;
                    weatherText = $"{weather.Description}, {Platform.Units.Temperature(weather.Temperature)}"
                            + (picked == null ? " (no matching weather installed)" : "");
                });
                RealConditionsStatus = time == null && weatherText == null ? "Couldn’t find this track’s location"
                        : string.Join(" · ", new[] { time, weatherText ?? "weather unavailable" }.Where(x => x != null));
            } catch (Exception e) when (!e.IsCancelled()) {
                RealConditionsStatus = "Couldn’t get real conditions: " + e.Message;
            }
        }, () => _selectedLayout != null);

        private static readonly Random ConditionsRandom = new Random();

        /// <summary>The conditions for race.ini: weather (or a random one), temperatures, sun, time speed and wind.</summary>
        private Game.ConditionProperties CreateConditionProperties(bool forRace) {
            var weather = _selectedWeather;
            if (_randomWeather && forRace && Weathers.Count > 0) weather = Weathers[ConditionsRandom.Next(Weathers.Count)];
            return new Game.ConditionProperties {
                AmbientTemperature = _temperature,
                RoadTemperature = Game.ConditionProperties.GetRoadTemperature(_time, _temperature, weather?.TemperatureCoefficient ?? 1d),
                SunAngle = Game.ConditionProperties.GetSunAngle(_time),
                TimeMultiplier = _timeMultiplier,
                CloudSpeed = 0.2,
                WeatherName = weather?.Id,
                WindSpeedMin = _windSpeedMin,
                WindSpeedMax = _windSpeedMax,
                WindDirectionDeg = _windRandomDirection ? (forRace ? ConditionsRandom.Next(360) : (double?)null) : _windDirection,
            };
        }
        #endregion

        private WeatherObject _selectedWeather;

        public WeatherObject SelectedWeather {
            get => _selectedWeather;
            set {
                if (!Apply(value, ref _selectedWeather)) return;
                if (value != null) ValuesStorage.Set(KeyWeather, value.Id);
                OnPropertyChanged(nameof(DisplayRoadTemperature));
            }
        }

        private Game.TrackPropertiesPreset _selectedTrackState;

        public Game.TrackPropertiesPreset SelectedTrackState {
            get => _selectedTrackState;
            set {
                if (!Apply(value, ref _selectedTrackState) || value == null) return;
                ValuesStorage.Set(KeyTrackState, value.Name);
                OnPropertyChanged(nameof(IsCustomTrackState));
            }
        }
        #endregion

        #region Opponents
        public bool HasOpponents => _mode == QuickDriveMode.Race || _mode == QuickDriveMode.Weekend || _mode == QuickDriveMode.TrackDay
                || _mode == QuickDriveMode.Drag || IsCspMode && _selectedCspMode?.HasOpponents == true;

        /// <summary>A CSP mode can fix the AI level (AI_LEVEL in its manifest).</summary>
        public bool HasAiLevel => HasOpponents && !(IsCspMode && _selectedCspMode?.AiLevel != -1);

        /// <summary>Drag races are always against one opponent.</summary>
        public bool HasOpponentsCount => HasOpponents && _mode != QuickDriveMode.Drag;

        /// <summary>Race-like grids: aggression matters (not in drag races).</summary>
        public bool HasGrid => HasOpponentsCount;

        /// <summary>Laps and starting position: races and race weekends.</summary>
        public bool IsRace => _mode == QuickDriveMode.Race || _mode == QuickDriveMode.Weekend
                || IsCspMode && _selectedCspMode?.BaseSession == CspNewMode.Session.Race;

        public bool IsWeekend => _mode == QuickDriveMode.Weekend;
        public bool IsDrift => _mode == QuickDriveMode.Drift;
        public bool IsDrag => _mode == QuickDriveMode.Drag;

        /// <summary>The panel under the conditions: opponents, or a mode’s own options.</summary>
        public bool HasModeOptions => HasOpponents || IsDrift || HasPenalties || IsHotlap;

        /// <summary>Modes where AC applies cutting penalties (CM’s “Penalties” option).</summary>
        public bool HasPenalties => IsCspMode ? _selectedCspMode != null && _selectedCspMode.Penalties == null
                : _mode != QuickDriveMode.Practice && _mode != QuickDriveMode.Hotlap && _mode != QuickDriveMode.Drag;

        public bool IsHotlap => _mode == QuickDriveMode.Hotlap;

        private bool _penalties;

        public bool Penalties {
            get => _penalties;
            set {
                if (Apply(value, ref _penalties)) ValuesStorage.Set(KeyPenalties, value);
            }
        }

        public Game.JumpStartPenaltyType[] JumpStartPenalties { get; } = {
            Game.JumpStartPenaltyType.None, Game.JumpStartPenaltyType.Pits, Game.JumpStartPenaltyType.DriveThrough
        };

        private Game.JumpStartPenaltyType _jumpStartPenalty;

        public Game.JumpStartPenaltyType JumpStartPenalty {
            get => _jumpStartPenalty;
            set {
                if (Apply(value, ref _jumpStartPenalty)) ValuesStorage.Set(KeyJumpStartPenalty, value);
            }
        }

        private bool _ghostCar;

        /// <summary>Hotlap: race against the best lap’s ghost (and record it).</summary>
        public bool GhostCar {
            get => _ghostCar;
            set {
                if (Apply(value, ref _ghostCar)) ValuesStorage.Set(KeyGhostCar, value);
            }
        }

        private static readonly Random RandomGenerator = new Random();

        private DelegateCommand _randomCarCommand;

        /// <summary>CM’s random car: one of the cars the filter shows.</summary>
        public DelegateCommand RandomCarCommand => _randomCarCommand ?? (_randomCarCommand = new DelegateCommand(() => {
            var list = Cars.Where(x => x != _selectedCar).ToList();
            if (list.Count > 0) SelectedCar = list[RandomGenerator.Next(list.Count)];
        }));

        private DelegateCommand _randomTrackCommand;

        /// <summary>CM’s random track: one of the tracks the filter shows, and a random layout of it.</summary>
        public DelegateCommand RandomTrackCommand => _randomTrackCommand ?? (_randomTrackCommand = new DelegateCommand(() => {
            var list = Tracks.Where(x => x != _selectedLayout?.MainTrackObject).ToList();
            if (list.Count == 0) return;
            var track = list[RandomGenerator.Next(list.Count)];
            SelectedTrack = track;
            if (track.MultiLayouts?.Count > 1) SelectedLayout = track.MultiLayouts[RandomGenerator.Next(track.MultiLayouts.Count)];
        }));

        private int _practiceDuration;

        /// <summary>Weekend practice, minutes (0 skips it).</summary>
        public int PracticeDuration {
            get => _practiceDuration;
            set {
                if (Apply(Math.Max(0, value), ref _practiceDuration)) ValuesStorage.Set(KeyPracticeDuration, _practiceDuration);
            }
        }

        private int _qualificationDuration;

        /// <summary>Weekend qualifying, minutes (0 skips it).</summary>
        public int QualificationDuration {
            get => _qualificationDuration;
            set {
                if (Apply(Math.Max(0, value), ref _qualificationDuration)) ValuesStorage.Set(KeyQualificationDuration, _qualificationDuration);
            }
        }

        private int _dragMatches;

        public int DragMatches {
            get => _dragMatches;
            set {
                if (Apply(Math.Max(1, value), ref _dragMatches)) ValuesStorage.Set(KeyDragMatches, _dragMatches);
            }
        }

        private Game.StartType _driftStartType;

        public Game.StartType DriftStartType {
            get => _driftStartType;
            set {
                if (Apply(value, ref _driftStartType) && value != null) ValuesStorage.Set(KeyDriftStartType, value.Id);
            }
        }

        /// <summary>One pit box per car: the track decides how many fit.</summary>
        public int MaxOpponents => Math.Max(1, Math.Min(_selectedLayout?.SpecsPitboxesValue > 1 ? _selectedLayout.SpecsPitboxesValue - 1 : 23, 40));

        public string AiWarning => _selectedLayout == null ? null
                : IsDrag && _selectedLayout.Tags?.Any(x => string.Equals(x, "drag", StringComparison.OrdinalIgnoreCase)) != true
                        ? "Drag races need a drag strip: pick a layout tagged “drag” (tag:drag in the track filter)."
                : HasOpponents && !_selectedLayout.AiLaneFastExists ? "This layout has no AI line (ai/fast_lane.ai): opponents won’t drive."
                : null;

        private int _opponents;

        public int Opponents {
            get => _opponents;
            set {
                if (!Apply(Math.Max(1, value), ref _opponents)) return;
                ValuesStorage.Set(KeyOpponents, _opponents);
                OnPropertyChanged(nameof(DisplayStartingPosition));
            }
        }

        private OpponentsSource _opponentsSource;

        public OpponentsSource OpponentsSource {
            get => _opponentsSource;
            set {
                if (!Apply(value, ref _opponentsSource)) return;
                ValuesStorage.Set(KeyOpponentsSource, value);
                OnPropertyChanged(nameof(IsOpponentsFilter));
                OnPropertyChanged(nameof(ShowGridTypes));
                OnPropertyChanged(nameof(ShowOpponentsFilter));
                OnPropertyChanged(nameof(ShowGrid));
                OnPropertyChanged(nameof(ShowCandidates));
                OnPropertyChanged(nameof(ShowOpponentsCount));
                OnPropertyChanged(nameof(DisplayStartingPosition));
            }
        }

        public bool IsGridSource => _opponentsSource == OpponentsSource.Grid;

        /// <summary>The “Edit grid…” button: a custom grid in a mode with opponents.</summary>
        public bool ShowGrid => HasOpponents && IsGridSource;

        /// <summary>The opponents slider; a custom grid has as many opponents as rows.</summary>
        public bool ShowOpponentsCount => HasOpponentsCount && !IsGridSource;

        public string GridSummary => Grid.Entries.Count == 0 ? "No opponents yet"
                : Grid.Entries.Count == 1 ? "1 opponent" : $"{Grid.Entries.Count} opponents"
                        + (Grid.Entries.Count > MaxOpponents ? $" ({MaxOpponents} fit this track)" : "");

        /// <summary>How many opponents Go will create.</summary>
        private int OpponentsCount => Math.Min(IsGridSource ? Grid.Entries.Count : _opponents, MaxOpponents);

        public bool IsOpponentsFilter => _opponentsSource == OpponentsSource.Filter;

        /// <summary>The filter picks cars (“cars from a filter”) or narrows the candidates of the random modes, as in CM.</summary>
        public bool ShowOpponentsFilter => HasOpponents && (IsOpponentsFilter || _opponentsSource == OpponentsSource.SameGroup
                || _opponentsSource == OpponentsSource.GridType);

        private string _opponentsFilter;

        /// <summary>CM’s car filter, e.g. “class:race bhp&lt;300” or “brand:mazda”.</summary>
        public string OpponentsFilter {
            get => _opponentsFilter;
            set {
                if (Apply(value ?? "", ref _opponentsFilter)) ValuesStorage.Set(KeyOpponentsFilter, _opponentsFilter);
            }
        }

        private double _aiLevel;

        /// <summary>The strongest opponent (CM: AiLevel); with AiLevelMin, the range opponents are spread over.</summary>
        public double AiLevel {
            get => _aiLevel;
            set {
                if (!Apply(Math.Round(Math.Max(70, Math.Min(100, value))), ref _aiLevel)) return;
                ValuesStorage.Set(KeyAiLevel, _aiLevel);
                if (_aiLevelMin > _aiLevel) AiLevelMin = _aiLevel;
                OnAiLevelRangeChanged();
            }
        }

        private double _aiLevelMin;

        /// <summary>The weakest opponent, as in CM; the same as AiLevel for a fixed strength.</summary>
        public double AiLevelMin {
            get => _aiLevelMin;
            set {
                if (!Apply(Math.Round(Math.Max(70, Math.Min(100, value))), ref _aiLevelMin)) return;
                ValuesStorage.Set(KeyAiLevelMin, _aiLevelMin);
                if (_aiLevelMin > _aiLevel) AiLevel = _aiLevelMin;
                OnAiLevelRangeChanged();
            }
        }

        private void OnAiLevelRangeChanged() {
            OnPropertyChanged(nameof(AiLevelFixed));
            OnPropertyChanged(nameof(DisplayAiLevel));
        }

        private bool _aiLevelRange;

        /// <summary>
        /// The “Range” checkbox: off, every opponent gets AiLevel; on, they’re spread down to AiLevelMin. The lower value is
        /// kept while it’s off, so turning it back on brings the range back.
        /// </summary>
        public bool AiLevelRange {
            get => _aiLevelRange;
            set {
                if (!Apply(value, ref _aiLevelRange)) return;
                ValuesStorage.Set(KeyAiLevelRange, value);
                OnAiLevelRangeChanged();
            }
        }

        public bool AiLevelFixed => !_aiLevelRange || _aiLevelMin >= _aiLevel;

        /// <summary>CM’s label: “92%” or “90±5%” (the middle and half the range, as CM shows it).</summary>
        public string DisplayAiLevel => AiLevelFixed ? $"{_aiLevel}%"
                : $"{(_aiLevel + _aiLevelMin) / 2:0.#}±{(_aiLevel - _aiLevelMin) / 2:0.#}%";

        private bool _aiLevelReverse;

        /// <summary>CM’s “Ascending”: the weakest opponents start at the front instead of the strongest.</summary>
        public bool AiLevelReverse {
            get => _aiLevelReverse;
            set {
                if (Apply(value, ref _aiLevelReverse)) ValuesStorage.Set(KeyAiLevelReverse, value);
            }
        }

        private bool _aiLevelPowerRatio;

        /// <summary>CM’s “Based on power/weight ratio”: quicker cars get the weaker drivers, to even the field.</summary>
        public bool AiLevelPowerRatio {
            get => _aiLevelPowerRatio;
            set {
                if (Apply(value, ref _aiLevelPowerRatio)) ValuesStorage.Set(KeyAiLevelPowerRatio, value);
            }
        }

        private double _aiLevelRandom;

        /// <summary>CM’s “Randomness”, 0–1: how much the order of levels is shuffled (1: fully random).</summary>
        public double AiLevelRandom {
            get => _aiLevelRandom;
            set {
                if (Apply(Math.Round(Math.Max(0, Math.Min(1, value)), 2), ref _aiLevelRandom)) ValuesStorage.Set(KeyAiLevelRandom, _aiLevelRandom);
            }
        }

        /// <summary>
        /// CM’s GenerateGameEntries_AiLevels: levels spread evenly from the strongest (first on the grid) to the weakest,
        /// optionally reversed, by power/weight, and shuffled by Randomness. Null for a fixed strength.
        /// </summary>
        internal List<double> GetAiLevels(IReadOnlyList<CarObject> cars, Random random) {
            var count = cars.Count;
            if (AiLevelFixed || count == 0) return null;
            IEnumerable<double> levels = Enumerable.Range(0, count)
                    .Select(i => _aiLevelMin + Math.Round((count < 2 ? 1d : 1d - i / (count - 1d)) * (_aiLevel - _aiLevelMin)));
            if (_aiLevelPowerRatio) {
                var ordered = cars.Distinct().OrderByDescending(x => x.SpecsPwRatioValue).ToList();
                levels = cars.Select(x => {
                    var index = ordered.IndexOf(x);
                    return Math.Round((ordered.Count < 2 ? 0.5 : (double)index / (ordered.Count - 1)).Lerp(_aiLevelMin, _aiLevel));
                }).ToList();
            }
            if (_aiLevelReverse) levels = levels.Reverse();
            if (_aiLevelRandom >= 1d) levels = GoodShuffle.Get(levels, random);
            else if (_aiLevelRandom > 0d) levels = LimitedShuffle.Get(levels, _aiLevelRandom, random);
            return levels.Take(count).ToList();
        }

        private double _aiAggression;

        /// <summary>The most aggressive opponent; with the range on, the others go down to AiAggressionMin (CM’s AI aggression).</summary>
        public double AiAggression {
            get => _aiAggression;
            set {
                if (!Apply(Math.Round(Math.Max(0, Math.Min(100, value))), ref _aiAggression)) return;
                ValuesStorage.Set(KeyAiAggression, _aiAggression);
                if (_aiAggressionMin > _aiAggression) AiAggressionMin = _aiAggression;
                OnAiAggressionRangeChanged();
            }
        }

        private double _aiAggressionMin;

        public double AiAggressionMin {
            get => _aiAggressionMin;
            set {
                if (!Apply(Math.Round(Math.Max(0, Math.Min(100, value))), ref _aiAggressionMin)) return;
                ValuesStorage.Set(KeyAiAggressionMin, _aiAggressionMin);
                if (_aiAggressionMin > _aiAggression) AiAggression = _aiAggressionMin;
                OnAiAggressionRangeChanged();
            }
        }

        private bool _aiAggressionRange;

        /// <summary>The aggression “Range” checkbox, as AiLevelRange.</summary>
        public bool AiAggressionRange {
            get => _aiAggressionRange;
            set {
                if (!Apply(value, ref _aiAggressionRange)) return;
                ValuesStorage.Set(KeyAiAggressionRange, value);
                OnAiAggressionRangeChanged();
            }
        }

        private void OnAiAggressionRangeChanged() {
            OnPropertyChanged(nameof(AiAggressionFixed));
            OnPropertyChanged(nameof(DisplayAiAggression));
        }

        public bool AiAggressionFixed => !_aiAggressionRange || _aiAggressionMin >= _aiAggression;

        public string DisplayAiAggression => AiAggressionFixed ? $"{_aiAggression}%"
                : $"{(_aiAggression + _aiAggressionMin) / 2:0.#}±{(_aiAggression - _aiAggressionMin) / 2:0.#}%";

        private bool _aiAggressionReverse;

        /// <summary>CM’s “Ascending” for aggression: the calmest opponents start at the front.</summary>
        public bool AiAggressionReverse {
            get => _aiAggressionReverse;
            set {
                if (Apply(value, ref _aiAggressionReverse)) ValuesStorage.Set(KeyAiAggressionReverse, value);
            }
        }

        private double _aiAggressionRandom;

        public double AiAggressionRandom {
            get => _aiAggressionRandom;
            set {
                if (Apply(Math.Round(Math.Max(0, Math.Min(1, value)), 2), ref _aiAggressionRandom)) ValuesStorage.Set(KeyAiAggressionRandom, _aiAggressionRandom);
            }
        }

        /// <summary>CM’s GenerateGameEntries_AiAggressions: spread evenly from the most aggressive (front) down. Null when fixed.</summary>
        internal List<double> GetAiAggressions(int count, Random random) {
            if (AiAggressionFixed || count == 0) return null;
            IEnumerable<double> values = Enumerable.Range(0, count)
                    .Select(i => _aiAggressionMin + Math.Round((count < 2 ? 1d : 1d - i / (count - 1d)) * (_aiAggression - _aiAggressionMin)));
            if (_aiAggressionReverse) values = values.Reverse();
            if (_aiAggressionRandom >= 1d) values = GoodShuffle.Get(values, random);
            else if (_aiAggressionRandom > 0d) values = LimitedShuffle.Get(values, _aiAggressionRandom, random);
            return values.Take(count).ToList();
        }

        private int _laps;

        public int Laps {
            get => _laps;
            set {
                if (Apply(Math.Max(1, value), ref _laps)) ValuesStorage.Set(KeyLaps, _laps);
            }
        }

        private int _startingPosition;

        /// <summary>0 for last on the grid, otherwise 1-based.</summary>
        public int StartingPosition {
            get => _startingPosition;
            set {
                if (!Apply(Math.Max(0, value), ref _startingPosition)) return;
                ValuesStorage.Set(KeyStartingPosition, _startingPosition);
                OnPropertyChanged(nameof(DisplayStartingPosition));
            }
        }

        private int ActualStartingPosition => _startingPosition == 0 ? OpponentsCount + 1
                : Math.Min(_startingPosition, OpponentsCount + 1);

        public string DisplayStartingPosition => _startingPosition == 0 ? $"last (P{ActualStartingPosition})" : $"P{ActualStartingPosition}";

        /// <summary>Picks opponents’ cars, skins (different ones where possible) and driver names.</summary>
        private async Task<List<Game.AiCar>> CreateOpponentsAsync(CarObject player, int? fixedCount = null) {
            var count = fixedCount ?? OpponentsCount;
            if (IsGridSource) return await CreateGridOpponentsAsync(count);
            var pool = await Task.Run(() => GetOpponentsPool(player));

            var random = new Random();
            // As CM: a shuffled draw that goes through the whole pool before repeating (priorities repeat a car in it).
            var shuffle = GoodShuffle.Get(pool, random);
            if (pool.Count > 1 && pool.Contains(player)) shuffle.IgnoreOnce(player); // not the player’s car first, where there’s a choice
            var cars = shuffle.Take(count).ToList();
            var names = GetDriverNames(random);
            var levels = GetAiLevels(cars, random);
            var aggressions = GetAiAggressions(cars.Count, random);
            var usedSkins = new Dictionary<string, HashSet<string>> { [player.Id] = new HashSet<string> { _selectedSkin?.Id } };
            var result = new List<Game.AiCar>();
            for (var i = 0; i < cars.Count; i++) {
                var car = cars[i];
                await car.SkinsManager.EnsureLoadedAsync();
                if (!usedSkins.TryGetValue(car.Id, out var used)) usedSkins[car.Id] = used = new HashSet<string>();
                var skins = car.EnabledOnlySkins.ToList();
                var skin = skins.Where(x => !used.Contains(x.Id)).OrderBy(x => random.Next()).FirstOrDefault()
                        ?? skins.OrderBy(x => random.Next()).FirstOrDefault();
                if (skin != null) used.Add(skin.Id);

                var name = names.Count > 0 ? names[i % names.Count] : null;
                result.Add(new Game.AiCar {
                    CarId = car.Id,
                    SkinId = skin?.Id ?? "",
                    DriverName = !string.IsNullOrWhiteSpace(skin?.DriverName) ? skin.DriverName : name?.Name ?? $"AI {i + 1}",
                    Nationality = name?.Nationality ?? "",
                    AiLevel = levels?[i] ?? _aiLevel,
                    AiAggression = aggressions?[i] ?? _aiAggression,
                });
            }
            return result;
        }

        /// <summary>The cars opponents are picked from, for the random sources (as CM’s candidates).</summary>
        internal List<CarObject> GetOpponentsPool(CarObject player) {
            List<CarObject> pool;
            switch (_opponentsSource) {
                case OpponentsSource.SameGroup:
                    var parent = player.Parent ?? player;
                    pool = parent.Children.Prepend(parent).Where(x => x.Enabled).Distinct().ToList();
                    break;
                case OpponentsSource.GridType:
                    var mode = SelectedGridType ?? throw new InformativeException("No grid mode chosen", "CM’s grid modes come with its data (Data/Grid Types).");
                    pool = mode.GetCandidates(player, _selectedLayout);
                    if (pool.Count == 0) throw new InformativeException($"“{mode.Name}” found no cars", "No car fits this mode for the chosen car.");
                    break;
                case OpponentsSource.Candidates:
                    if (Candidates.Count == 0) throw new InformativeException("No candidates", "Add opponents’ cars with “Edit candidates…”.");
                    pool = Candidates.SelectMany(x => Enumerable.Repeat(x.Car, x.Priority)).ToList();
                    break;
                case OpponentsSource.Filter:
                    if (string.IsNullOrWhiteSpace(_opponentsFilter)) return new List<CarObject> { player };
                    pool = CarsManager.Instance.Enabled.ToList();
                    break;
                default:
                    return new List<CarObject> { player };
            }
            if (!string.IsNullOrWhiteSpace(_opponentsFilter) && _opponentsSource != OpponentsSource.SameCar && _opponentsSource != OpponentsSource.Candidates) {
                var filter = Filter.Create(CarObjectTester.Instance, _opponentsFilter);
                pool = pool.Where(x => filter.Test(x)).ToList();
                if (pool.Count == 0) throw new InformativeException("No cars match the opponents filter", $"Filter: “{_opponentsFilter}”.");
            }
            return pool;
        }

        /// <summary>The custom grid’s rows in order; what a row leaves empty is filled as for generated opponents.</summary>
        private async Task<List<Game.AiCar>> CreateGridOpponentsAsync(int count) {
            var entries = Grid.Entries.Where(x => x.Car != null).Take(count).ToList();
            if (entries.Count == 0) throw new InformativeException("The grid is empty", "Add opponents with “Edit grid…”, or pick other opponents’ cars.");
            var random = new Random();
            var names = GetDriverNames(random);
            var used = new HashSet<string> { _selectedCar?.Id + "/" + _selectedSkin?.Id };
            foreach (var entry in entries.Where(x => x.Skin != null)) used.Add(entry.Car.Id + "/" + entry.Skin.Id);
            foreach (var car in entries.Select(x => x.Car).Distinct()) await car.SkinsManager.EnsureLoadedAsync();
            var levels = GetAiLevels(entries.Select(x => x.Car).ToList(), random);
            var aggressions = GetAiAggressions(entries.Count, random);
            return entries.Select((entry, i) => {
                var skins = entry.Car.EnabledOnlySkins.ToList();
                var skin = entry.Skin ?? skins.Where(x => !used.Contains(entry.Car.Id + "/" + x.Id)).OrderBy(x => random.Next()).FirstOrDefault()
                        ?? skins.OrderBy(x => random.Next()).FirstOrDefault();
                if (skin != null) used.Add(entry.Car.Id + "/" + skin.Id);
                var name = names.Count > 0 ? names[i % names.Count] : null;
                return new Game.AiCar {
                    CarId = entry.Car.Id,
                    SkinId = skin?.Id ?? "",
                    DriverName = !string.IsNullOrWhiteSpace(entry.Name) ? entry.Name
                            : !string.IsNullOrWhiteSpace(skin?.DriverName) ? skin.DriverName : name?.Name ?? $"AI {i + 1}",
                    Nationality = !string.IsNullOrWhiteSpace(entry.Nationality) ? entry.Nationality : name?.Nationality ?? "",
                    AiLevel = entry.AiLevel.HasValue ? (double)entry.AiLevel.Value : levels?[i] ?? _aiLevel,
                    AiAggression = entry.Aggression.HasValue ? (double)entry.Aggression.Value : aggressions?[i] ?? _aiAggression,
                    Ballast = (double)entry.Ballast,
                    Restrictor = (double)entry.Restrictor,
                };
            }).ToList();
        }

        private static List<AcManager.Tools.Data.NameNationality> GetDriverNames(Random random) {
            List<AcManager.Tools.Data.NameNationality> names = null;
            try {
                names = AcManager.Tools.Data.DataProvider.Instance.NationalitiesAndNamesList?.ToList();
            } catch (Exception) {
                // CM’s data pack isn’t downloaded on Linux yet.
            }
            if (names == null || names.Count == 0) {
                names = FallbackNames.Select(x => x.Split('|'))
                        .Select(x => new AcManager.Tools.Data.NameNationality { Name = x[0], Nationality = x[1] }).ToList();
            }
            return names.OrderBy(x => random.Next()).ToList();
        }

        // Made-up names, used until CM’s NationalitiesAndNames data is available.
        private static readonly string[] FallbackNames = {
            "Marco Bellandi|Italy", "Luca Ferrante|Italy", "Jonas Albrecht|Germany", "Felix Brandt|Germany", "Tom Ashworth|Great Britain",
            "Oliver Prentice|Great Britain", "Pierre Lacoste|France", "Julien Morel|France", "Diego Carvalho|Brazil", "Rafael Moura|Brazil",
            "Kenji Matsuda|Japan", "Haruto Kimura|Japan", "Lars Henriksen|Denmark", "Mikko Lahtinen|Finland", "Sven Lindqvist|Sweden",
            "Pablo Herrera|Spain", "Javier Ortega|Spain", "Ruben Vos|Netherlands", "Daan Kuipers|Netherlands", "Liam O’Connell|Ireland",
            "Jack Mallory|Australia", "Ethan Cole|USA", "Ryan Whitaker|USA", "Mateo Rinaldi|Argentina", "Tomasz Nowicki|Poland",
            "Andrei Popescu|Romania", "Nils Bergmann|Austria", "Matteo Gallo|Switzerland", "Carlos Mendes|Portugal", "Owen Fletcher|New Zealand",
        };
        #endregion

        #region Go
        private string _lastResult;

        public string LastResult {
            get => _lastResult;
            private set => Apply(value, ref _lastResult);
        }

        private bool _isRunning;

        public bool IsRunning {
            get => _isRunning;
            private set {
                if (Apply(value, ref _isRunning)) _goCommand?.RaiseCanExecuteChanged();
            }
        }

        private AsyncCommand _goCommand;

        public ICommand GoCommand => _goCommand ?? (_goCommand = new AsyncCommand(GoAsync, () => _selectedCar != null && _selectedLayout != null && !_isRunning));

        internal async Task GoAsync() {
            var car = _selectedCar;
            var layout = _selectedLayout;
            if (car == null || layout == null) return;

            IsRunning = true;
            LastResult = null;
            try {
                var properties = new Game.StartProperties(new Game.BasicProperties {
                    CarId = car.Id,
                    CarSkinId = _selectedSkin?.Id,
                    TrackId = layout.MainTrackObject.Id,
                    TrackConfigurationId = layout.LayoutId,
                    DriverName = SettingsHolder.Drive.PlayerName,
                    CarSetupFilename = CarSetupFilename(car),
                }, Assists.ToGameProperties(), CreateConditionProperties(true), (_selectedTrackState ?? Game.GetDefaultTrackPropertiesPreset()).Properties, await CreateModePropertiesAsync(car));

                properties.SetAdditional(CreateSpecificDate());
                if (IsCspMode && _selectedCspMode != null) {
                    properties.SetAdditional(_selectedCspMode.CreateDetails());
                    _selectedCspMode.PublishSettings();
                }
                var result = await GameWrapper.StartAsync(properties);
                LastResult = DescribeResult(result);
            } catch (Exception e) {
                NonfatalError.Notify("Can’t start the race", e);
            } finally {
                IsRunning = false;
            }
        }

        /// <summary>
        /// CM’s QuickDrive.RunAsync(track:, weatherId:) as used for new previews: a race with the current Quick Drive
        /// settings but this layout or weather; the previous choices are put back afterwards.
        /// </summary>
        internal async Task RunWithAsync(TrackObjectBase layout, WeatherObject weather) {
            var track = SelectedTrack;
            var previousLayout = _selectedLayout;
            var previousWeather = _selectedWeather;
            var previousRandom = _randomWeather;
            try {
                if (layout != null) {
                    SelectedTrack = layout.MainTrackObject;
                    SelectedLayout = layout;
                }
                if (weather != null) {
                    RandomWeather = false;
                    SelectedWeather = Weathers.FirstOrDefault(x => x.Id == weather.Id) ?? weather;
                }
                if (RunWithOverride != null) {
                    await RunWithOverride();
                } else {
                    await GoAsync();
                }
            } finally {
                if (layout != null) {
                    SelectedTrack = track;
                    SelectedLayout = previousLayout;
                }
                if (weather != null) {
                    SelectedWeather = previousWeather;
                    RandomWeather = previousRandom;
                }
            }
        }

        /// <summary>For tests: run instead of Go inside RunWithAsync (no AC).</summary>
        internal Func<Task> RunWithOverride;

        /// <summary>Debugging aid: the race.ini sections Go would write for the current choices, without starting AC.</summary>
        internal async Task<string> PreviewRaceIniAsync() {
            var ini = new AcTools.DataFile.IniFile();
            new Game.BasicProperties {
                CarId = _selectedCar?.Id, CarSkinId = _selectedSkin?.Id, TrackId = _selectedLayout?.MainTrackObject.Id,
                TrackConfigurationId = _selectedLayout?.LayoutId, DriverName = SettingsHolder.Drive.PlayerName,
                CarSetupFilename = CarSetupFilename(_selectedCar)
            }.Set(ini);
            (await CreateModePropertiesAsync(_selectedCar)).Set(ini);
            CreateConditionProperties(false).Set(ini);
            (_selectedTrackState ?? Game.GetDefaultTrackPropertiesPreset()).Properties.Set(ini);
            CreateSpecificDate().Set(ini);
            if (IsCspMode) _selectedCspMode?.CreateDetails().Set(ini);
            return ini.Stringify();
        }

        private async Task<Game.BaseModeProperties> CreateModePropertiesAsync(CarObject car) {
            switch (_mode) {
                case QuickDriveMode.Hotlap:
                    return new Game.HotlapProperties { GhostCar = _ghostCar, Penalties = true };
                case QuickDriveMode.Race:
                    return new Game.RaceProperties {
                        BotCars = await CreateOpponentsAsync(car),
                        AiLevel = _aiLevel,
                        RaceLaps = _laps,
                        StartingPosition = ActualStartingPosition,
                        Penalties = _penalties,
                        JumpStartPenalty = _jumpStartPenalty,
                    };
                case QuickDriveMode.TrackDay:
                    return new Game.TrackdayProperties {
                        BotCars = await CreateOpponentsAsync(car),
                        AiLevel = _aiLevel,
                        Penalties = _penalties,
                    };
                case QuickDriveMode.Weekend:
                    return new Game.WeekendProperties {
                        BotCars = await CreateOpponentsAsync(car),
                        AiLevel = _aiLevel,
                        RaceLaps = _laps,
                        StartingPosition = ActualStartingPosition,
                        Penalties = _penalties,
                        JumpStartPenalty = _jumpStartPenalty,
                        PracticeDuration = _practiceDuration,
                        QualificationDuration = _qualificationDuration,
                    };
                case QuickDriveMode.TimeAttack:
                    return new Game.TimeAttackProperties { Penalties = _penalties };
                case QuickDriveMode.Drift:
                    return new Game.DriftProperties { Penalties = _penalties, StartType = _driftStartType ?? Game.StartType.Pit };
                case QuickDriveMode.Csp:
                    return await CreateCspModePropertiesAsync(car, _selectedCspMode);
                case QuickDriveMode.Drag:
                    return new Game.DragProperties {
                        AiLevel = _aiLevel,
                        MatchesCount = _dragMatches,
                        BotCar = (await CreateOpponentsAsync(car, 1)).FirstOrDefault(),
                    };
                default:
                    return new Game.PracticeProperties();
            }
        }

        /// <summary>As CM’s QuickDrive_Custom: the base session with the mode’s fixed values, or the user’s where it has none.</summary>
        private async Task<Game.BaseModeProperties> CreateCspModePropertiesAsync(CarObject car, CspNewMode m) {
            if (m == null) return new Game.PracticeProperties();
            var bots = m.HasOpponents ? await CreateOpponentsAsync(car, m.AiLimit < int.MaxValue ? Math.Min(OpponentsCount, m.AiLimit) : (int?)null) : null;
            var aiLevel = m.AiLevel != -1 ? m.AiLevel : _aiLevel;
            var penalties = m.Penalties ?? _penalties;
            switch (m.BaseSession) {
                case CspNewMode.Session.Race:
                    return new Game.RaceProperties {
                        SessionName = m.DisplayName, BotCars = bots, AiLevel = aiLevel, Penalties = penalties,
                        JumpStartPenalty = m.JumpStartPenalty ?? _jumpStartPenalty,
                        StartingPosition = m.StartingPosition != -1 ? m.StartingPosition : ActualStartingPosition,
                        RaceLaps = m.LapsCount > 0 ? m.LapsCount : _laps,
                    };
                case CspNewMode.Session.TrackDay:
                    return new Game.TrackdayProperties {
                        SessionName = m.DisplayName, BotCars = bots, AiLevel = aiLevel, Penalties = penalties,
                        JumpStartPenalty = Game.JumpStartPenaltyType.None, StartingPosition = 1, RaceLaps = _laps,
                        UsePracticeSessionType = SettingsHolder.Drive.QuickDriveTrackDayViaPractice, SpeedLimit = m.SpeedLimit,
                    };
                default:
                    return new Game.PracticeProperties { SessionName = m.DisplayName, Penalties = penalties, StartType = m.StartType };
            }
        }

        private static string DescribeResult(Game.Result result) {
            if (result == null) return "No result: the game closed before the session started.";
            var lines = result.Sessions?.Select(x => {
                // Car 0 is the player.
                var best = x.BestLaps?.Where(y => y.CarNumber == 0).OrderBy(y => y.Time).FirstOrDefault();
                var laps = x.Laps?.Count(y => y.CarNumber == 0) ?? 0;
                var line = best == null
                        ? $"{x.Name}: no laps"
                        : $"{x.Name}: best lap {best.Time:m\\:ss\\.fff}, {laps} {(laps == 1 ? "lap" : "laps")}";
                if (x.Type == Game.SessionType.Race && x.CarPerTakenPlace != null) {
                    var place = Array.IndexOf(x.CarPerTakenPlace, 0);
                    if (place >= 0) line += $", finished P{place + 1} of {x.CarPerTakenPlace.Length}";
                }
                return line;
            });
            return lines == null ? "Session finished." : string.Join(Environment.NewLine, lines);
        }
        #endregion

        /// <summary>A few items added or removed (new content on disk): changed in place, so lists keep their scroll position and selection.</summary>
        private static bool ReplaceInPlace<T>(ObservableCollection<T> target, IList<T> items) {
            var wanted = new HashSet<T>(items);
            var present = new HashSet<T>(target);
            if (wanted.Count != items.Count || present.Count != target.Count) return false; // duplicates
            var removed = target.Where(x => !wanted.Contains(x)).ToList();
            if (removed.Count + items.Count(x => !present.Contains(x)) > 20) return false;
            if (!target.Where(wanted.Contains).SequenceEqual(items.Where(present.Contains))) return false; // the order changed

            foreach (var item in removed) target.Remove(item);
            for (var i = 0; i < items.Count; i++) {
                if (i >= target.Count || !Equals(target[i], items[i])) target.Insert(i, items[i]);
            }
            return true;
        }

        /// <returns>True if the list was refilled: lists showing it lose their selection then, see Reselect().</returns>
        internal static bool Replace<T>(ObservableCollection<T> target, IList<T> items) {
            if (target.SequenceEqual(items) || ReplaceInPlace(target, items)) return false;
            target.Clear();
            foreach (var item in items) target.Add(item);
            return true;
        }

        /// <summary>Highlights the selected item again: bindings skip a value they already had, so it goes through null.</summary>
        internal static void Reselect<T>(ref T field, Action notify) where T : class {
            var value = field;
            field = null;
            notify();
            field = value;
            notify();
        }
    }
}
