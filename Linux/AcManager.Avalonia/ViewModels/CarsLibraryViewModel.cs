using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Commands;

namespace AcManager.Avalonia.ViewModels {
    public sealed class CarsLibraryViewModel : ContentListViewModel<CarObject> {
        protected override IReadOnlyList<SortMode> CreateSortModes() => new[] {
            ByName,
            ByText("Brand", x => x.Brand),
            WithGroup(By("Year", x => x.Year, true), x => x.Year?.ToString() ?? "Unknown year"),
            ByText("Country", x => x.Country),
            ByText("Class", x => x.CarClass),
            By("Power", x => AcTools.Utils.Helpers.FlexibleParser.TryParseDouble(x.SpecsBhp), true),
            By("Weight", x => AcTools.Utils.Helpers.FlexibleParser.TryParseDouble(x.SpecsWeight), false),
            Newest,
        };

        public CarsLibraryViewModel() : base(CarsManager.Instance, CarObjectTester.Instance, "Cars") { }

        protected override string ItemsName => "cars";

        private IReadOnlyList<CarSkinObject> _skins = new CarSkinObject[0];

        public IReadOnlyList<CarSkinObject> Skins {
            get => _skins;
            private set => Apply(value, ref _skins);
        }

        private CarSkinObject _selectedSkin;

        public CarSkinObject SelectedSkin {
            get => _selectedSkin;
            set {
                if (!Apply(value, ref _selectedSkin)) return;
                if (value != null && Selected != null) Selected.SelectedSkin = value;
            }
        }

        public string Subtitle => Selected == null ? null
                : ContentText.Join(Selected.Brand, Selected.CarClass, Selected.Year?.ToString(), Selected.Country);

        public string Description => ContentText.CleanDescription(Selected?.Description);

        public string Credits => Selected == null ? null
                : ContentText.Join(Selected.Author == null ? null : "by " + Selected.Author,
                        Selected.Version == null ? null : "v" + Selected.Version);

        public string ParentInfo => Selected?.Parent == null ? null : "Variant of " + Selected.Parent.DisplayName;

        public IReadOnlyList<SpecItem> Specs => Selected == null ? new SpecItem[0] : new[] {
            new SpecItem("Power", Selected.SpecsBhp),
            new SpecItem("Torque", Selected.SpecsTorque),
            new SpecItem("Weight", Selected.SpecsWeight),
            new SpecItem("Power/weight", Selected.SpecsPwRatio),
            new SpecItem("Top speed", Selected.SpecsTopSpeed),
            new SpecItem("0–100 km/h", Selected.SpecsAcceleration),
        }.Where(x => !string.IsNullOrWhiteSpace(x.Value) && x.Value.Any(char.IsDigit)).ToList();

        public string ToggleLabel => Selected?.Enabled == false ? "Enable" : "Disable";

        private ICommand _driveCommand;

        /// <summary>Opens Quick Drive with this car and skin.</summary>
        public ICommand DriveCommand => _driveCommand ?? (_driveCommand = new DelegateCommand(() => {
            if (Selected?.Enabled == true) Views.MainWindow.Instance?.Drive(Selected, SelectedSkin, null);
        }));

        /// <summary>Enabled showrooms, for opening the car in AC’s own showroom (acShowroom.exe through Proton).</summary>
        public IReadOnlyList<ShowroomObject> Showrooms => ShowroomsManager.Instance.Enabled.OrderBy(x => x.DisplayName).ToList();

        private bool _showroomRunning;

        /// <summary>As CM’s “Kunos showroom” option: writes cfg/showroom.ini with the car, skin and showroom, then runs AC’s showroom.</summary>
        public async Task OpenInShowroomAsync(ShowroomObject showroom) {
            var car = Selected;
            if (car == null || showroom == null || _showroomRunning) return;
            _showroomRunning = true;
            try {
                FirstFloor.ModernUI.Helpers.ValuesStorage.Set("Linux.Showroom.Last", showroom.Id);
                var skinId = SelectedSkin?.Id;
                await Task.Run(() => AcTools.Processes.Showroom.Start(new AcTools.Processes.Showroom.ShowroomProperties {
                    AcRoot = AcManager.Tools.Managers.AcRootDirectory.Instance.Value,
                    CarId = car.Id,
                    CarSkinId = skinId,
                    ShowroomId = showroom.Id,
                    CameraFov = 30d
                }));
            } catch (Exception e) {
                FirstFloor.ModernUI.Helpers.NonfatalError.Notify("Can’t open the showroom", e);
            } finally {
                _showroomRunning = false;
            }
        }

        protected override void OnSelectedChanged(CarObject value) {
            Skins = new CarSkinObject[0];
            SelectedSkin = null;
            OnPropertyChanged(nameof(Subtitle));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(Credits));
            OnPropertyChanged(nameof(ParentInfo));
            OnPropertyChanged(nameof(Specs));
            OnPropertyChanged(nameof(ToggleLabel));
            LoadSkinsAsync(value).Ignore();
        }

        /// <summary>Reloads the skins’ pictures after they were rewritten (new previews).</summary>
        public async Task RefreshSkinImagesAsync() {
            var car = Selected;
            if (car == null) return;
            var skinId = SelectedSkin?.Id;
            Controls.CachedImage.Forget(car.Location);
            Skins = new CarSkinObject[0];
            SelectedSkin = null;
            await LoadSkinsAsync(car);
            if (car == Selected) SelectedSkin = Skins.FirstOrDefault(x => x.Id == skinId) ?? SelectedSkin;
        }

        private async Task LoadSkinsAsync(CarObject car) {
            await car.SkinsManager.EnsureLoadedAsync();
            if (car != Selected) return;
            Skins = car.SkinsManager.Loaded.OrderBy(x => x.Enabled ? 0 : 1).ThenBy(x => x.DisplayName).ToList();
            SelectedSkin = car.SelectedSkin ?? Skins.FirstOrDefault();
        }
    }

    public sealed class SpecItem {
        public SpecItem(string name, string value) {
            Name = name;
            Value = value;
        }

        public string Name { get; }
        public string Value { get; }
    }
}
