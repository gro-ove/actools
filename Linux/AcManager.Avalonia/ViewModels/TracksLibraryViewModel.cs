using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using FirstFloor.ModernUI.Commands;

namespace AcManager.Avalonia.ViewModels {
    public sealed class TracksLibraryViewModel : ContentListViewModel<TrackObject> {
        protected override IReadOnlyList<SortMode> CreateSortModes() => new[] {
            ByName,
            ByText("Country", x => x.Country),
            By("Length", x => x.SpecsLengthValue > 0 ? x.SpecsLengthValue : (double?)null, true),
            WithGroup(By("Year", x => x.Year, true), x => x.Year?.ToString() ?? "Unknown year"),
            Newest,
        };

        public TracksLibraryViewModel() : base(TracksManager.Instance, TrackObjectTester.Instance, "Tracks") { }

        protected override string ItemsName => "tracks";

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
                if (Selected?.MultiLayouts != null) Selected.SelectedLayout = value;
                OnPropertyChanged(nameof(Subtitle));
                OnPropertyChanged(nameof(Description));
                OnPropertyChanged(nameof(Credits));
                OnPropertyChanged(nameof(Specs));
                OnPropertyChanged(nameof(Tags));
            }
        }

        public string Subtitle => _selectedLayout == null ? null
                : ContentText.Join(_selectedLayout.City, _selectedLayout.Country, _selectedLayout.Year?.ToString());

        public string Description => ContentText.CleanDescription(_selectedLayout?.Description);

        public IReadOnlyList<string> Tags => _selectedLayout?.Tags.ToList() ?? new List<string>();

        public string Credits => _selectedLayout == null ? null
                : ContentText.Join(_selectedLayout.Author == null ? null : "by " + _selectedLayout.Author,
                        _selectedLayout.Version == null ? null : "v" + _selectedLayout.Version);

        public IReadOnlyList<SpecItem> Specs => _selectedLayout == null ? new SpecItem[0] : new[] {
            new SpecItem("Length", _selectedLayout.SpecsLength),
            new SpecItem("Width", _selectedLayout.SpecsWidth),
            new SpecItem("Pit boxes", _selectedLayout.SpecsPitboxes),
            new SpecItem("Layouts", HasLayouts ? _layouts.Count.ToString() : null),
        }.Where(x => !string.IsNullOrWhiteSpace(x.Value) && x.Value.Any(char.IsDigit)).ToList();

        public string ToggleLabel => Selected?.Enabled == false ? "Enable" : "Disable";

        private ICommand _driveCommand;

        /// <summary>Opens Quick Drive with this track and layout.</summary>
        public ICommand DriveCommand => _driveCommand ?? (_driveCommand = new DelegateCommand(() => {
            if (Selected?.Enabled == true) Views.MainWindow.Instance?.Drive(null, null, SelectedLayout);
        }));

        private ICommand _updatePreviewCommand, _updatePreviewDirectCommand;

        public ICommand UpdatePreviewCommand => _updatePreviewCommand ?? (_updatePreviewCommand = new AsyncCommand(async () => {
            var layout = SelectedLayout;
            if (layout?.Enabled != true) return;
            await Platform.PreviewShots.ShotAndApplyAsync(layout.PreviewImage, true, Platform.PreviewShots.KeyTrack,
                    () => Views.MainWindow.Instance?.RunQuickDriveWithAsync(layout, null) ?? Task.CompletedTask);
        }));

        public ICommand UpdatePreviewDirectCommand => _updatePreviewDirectCommand ?? (_updatePreviewDirectCommand = new AsyncCommand(async () => {
            var layout = SelectedLayout;
            if (layout != null) await Platform.PreviewShots.ApplyExistingAsync(layout.PreviewImage, true);
        }));

        protected override void OnSelectedChanged(TrackObject value) {
            Layouts = value.MultiLayouts?.ToList() ?? new List<TrackObjectBase> { value };
            OnPropertyChanged(nameof(HasLayouts));
            OnPropertyChanged(nameof(ToggleLabel));
            _selectedLayout = null;
            SelectedLayout = value.SelectedLayout ?? Layouts.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedLayout));
        }
    }
}
