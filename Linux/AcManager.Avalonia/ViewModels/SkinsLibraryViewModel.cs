using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Presentation;
using StringBasedFilter;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>The car list for the skins page; remembers its own selection.</summary>
    public sealed class SkinCarsViewModel : ContentListViewModel<CarObject> {
        public SkinCarsViewModel(System.Action<CarObject> selected) : base(CarsManager.Instance, CarObjectTester.Instance, "SkinsCar") {
            _onSelected = selected;
            if (Selected != null) selected(Selected);
        }

        private readonly System.Action<CarObject> _onSelected;

        protected override string ItemsName => "cars";

        protected override void OnSelectedChanged(CarObject value) => _onSelected?.Invoke(value);
    }

    /// <summary>
    /// Skins of one car: browse with large previews, edit what goes into ui_skin.json (name, driver, team, number,
    /// country) and save it through CM’s own code, enable/disable, open the folder, or drive with it.
    /// </summary>
    public sealed class SkinsLibraryViewModel : NotifyPropertyChanged {
        public SkinCarsViewModel Cars { get; }

        public ObservableCollection<CarSkinObject> Skins { get; } = new ObservableCollection<CarSkinObject>();

        public SkinsLibraryViewModel() {
            Cars = new SkinCarsViewModel(car => LoadAsync(car).Ignore());
        }

        private CarObject _car;

        public CarObject Car {
            get => _car;
            private set => Apply(value, ref _car);
        }

        private string _filter = "";

        public string Filter {
            get => _filter;
            set {
                if (Apply(value ?? "", ref _filter)) RefreshSkins();
            }
        }

        private string _summary;

        public string Summary {
            get => _summary;
            private set => Apply(value, ref _summary);
        }

        private async Task LoadAsync(CarObject car) {
            if (car == null || car == _car) return;
            if (_car != null) {
                _car.SkinsManager.WrappersList.CollectionChanged -= OnSkinsChanged;
                _car.SkinsManager.WrappersList.WrappedValueChanged -= OnSkinsChanged;
            }
            Car = car;
            Skins.Clear();
            await car.SkinsManager.EnsureLoadedAsync();
            if (car != _car) return;
            car.SkinsManager.WrappersList.CollectionChanged += OnSkinsChanged;
            car.SkinsManager.WrappersList.WrappedValueChanged += OnSkinsChanged;
            _selected = null;
            RefreshSkins();
            Selected = car.SelectedSkin ?? Skins.FirstOrDefault();
        }

        private bool _refreshQueued;

        // Enabling, disabling or adding skins on disk.
        private void OnSkinsChanged(object sender, System.EventArgs e) {
            if (_refreshQueued) return;
            _refreshQueued = true;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => {
                _refreshQueued = false;
                RefreshSkins();
            }, global::Avalonia.Threading.DispatcherPriority.Background);
        }

        private void RefreshSkins() {
            if (_car == null) return;
            var filter = string.IsNullOrWhiteSpace(_filter) ? null : StringBasedFilter.Filter.Create(CarSkinObjectTester.Instance, _filter);
            var all = _car.SkinsManager.Loaded.ToList();
            var list = all.Where(x => filter?.Test(x) != false)
                    .OrderBy(x => x.Enabled ? 0 : 1).ThenBy(x => x.Priority ?? int.MaxValue).ThenBy(x => x.DisplayName).ToList();
            var selectedId = _selected?.Id;
            QuickDriveViewModel.Replace(Skins, list);
            Summary = list.Count == all.Count ? $"{all.Count} skins, {all.Count(x => !x.Enabled)} disabled" : $"{list.Count} of {all.Count} skins";
            if (selectedId != null) Selected = list.FirstOrDefault(x => x.Id == selectedId) ?? _selected;
        }

        private CarSkinObject _selected;

        public CarSkinObject Selected {
            get => _selected;
            set {
                if (value == null || !Apply(value, ref _selected)) return;
                if (_car != null && value.Enabled) _car.SelectedSkin = value;
                OnPropertyChanged(nameof(ToggleLabel));
            }
        }

        public string ToggleLabel => _selected?.Enabled == false ? "Enable" : "Disable";

        private ICommand _driveCommand;

        public ICommand DriveCommand => _driveCommand ?? (_driveCommand = new DelegateCommand(() => {
            if (_car?.Enabled == true && _selected?.Enabled == true) Views.MainWindow.Instance?.Drive(_car, _selected, null);
        }));
    }
}
