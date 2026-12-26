using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Tools.AcErrors;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcManager.Tools.SemiGui;
using AcTools.Processes;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Presentation;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// Replays from AC’s Documents/Assetto Corsa/replay (CM’s ReplaysManager): newest first, with the car, track and
    /// conditions CM reads from each file; rename, watch through Proton, delete to the bin.
    /// </summary>
    public sealed class ReplaysLibraryViewModel : ContentListViewModel<ReplayObject> {
        protected override IReadOnlyList<SortMode> CreateSortModes() => new[] {
            Newest,
            ByName,
            By("Size", x => x.Size, true),
            WithGroup(ByText("Folder", x => x.Category), x => x.Category ?? "Main folder"),
        };

        public ReplaysLibraryViewModel() : base(ReplaysManager.Instance, ReplayObjectTester.Instance, "Replays") { }

        protected override string ItemsName => "replays";

        public CarObject Car => Selected?.CarId == null ? null : CarsManager.Instance.GetById(Selected.CarId);
        public string CarPreview => Car == null ? null : (Selected.CarSkinId == null ? null : Car.GetSkinById(Selected.CarSkinId))?.PreviewImage
                ?? Car.SelectedSkin?.PreviewImage;
        public TrackObjectBase Track => Selected?.TrackId == null ? null
                : TracksManager.Instance.GetLayoutById(Selected.TrackId, Selected.TrackConfiguration);

        public string Subtitle => Selected == null ? null
                : ContentText.Join(Car?.DisplayName ?? Selected.CarId, Track?.LayoutName ?? Track?.DisplayName ?? Selected.TrackId,
                        Selected.Category == null ? null : "folder " + Selected.Category);

        public IReadOnlyList<SpecItem> Specs {
            get {
                var r = Selected;
                if (r == null) return new SpecItem[0];
                return new[] {
                    new SpecItem("Recorded", r.CreationDateTime.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture)),
                    new SpecItem("Length", r.Duration?.ToString(r.Duration.Value.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss")),
                    new SpecItem("Size", r.Size.ToReadableSize()),
                    new SpecItem("Driver", r.DriverName),
                    new SpecItem("Cars", r.CarsNumber?.ToString()),
                    new SpecItem("Time of day", r.TimeRange),
                    new SpecItem("Weather", r.WeatherId == null ? null : WeatherManager.Instance.GetById(r.WeatherId)?.DisplayName ?? r.WeatherId),
                    new SpecItem("Quality", r.RecordingQuality == null ? null : $"{r.RecordingQuality} Hz"),
                }.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToList();
            }
        }

        private string _newName;

        public string NewName {
            get => _newName;
            set => Apply(value, ref _newName, () => _renameCommand?.RaiseCanExecuteChanged());
        }

        private string _newCategory;

        /// <summary>CM’s replay categories: subfolders of AC’s replay folder (empty: the main folder).</summary>
        public string NewCategory {
            get => _newCategory;
            set => Apply(value, ref _newCategory, () => _renameCommand?.RaiseCanExecuteChanged());
        }

        public IReadOnlyList<string> Categories => ReplaysManager.Instance.Loaded.Select(x => x.Category).Where(x => x != null)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();

        private static string CleanCategory(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('/', '\\');

        private AsyncCommand _renameCommand;

        public AsyncCommand RenameCommand => _renameCommand ??= new AsyncCommand(async () => {
            var replay = Selected;
            if (replay == null || string.IsNullOrWhiteSpace(NewName)) return;
            replay.EditableCategory = CleanCategory(NewCategory);
            replay.NameEditable = NewName.Trim();
            await replay.SaveAsync();
        }, () => Selected != null && !string.IsNullOrWhiteSpace(NewName)
                && (NewName.Trim() != Selected.Name || CleanCategory(NewCategory) != Selected.Category)
                && CleanCategory(NewCategory)?.IndexOfAny(new[] { '/', '\\', ':', '[', ']' }) is null or -1);

        private AsyncCommand _watchCommand;

        /// <summary>Same as CM’s replay page: AC starts in replay mode with the replay’s car, track and weather.</summary>
        public AsyncCommand WatchCommand => _watchCommand ??= new AsyncCommand(async () => {
            var r = Selected;
            if (r == null) return;
            try {
                await GameWrapper.StartReplayAsync(new Game.StartProperties(new Game.ReplayProperties {
                    Name = r.Id,
                    CarId = r.CarId,
                    TrackId = r.TrackId,
                    TrackConfiguration = r.TrackConfiguration,
                    WeatherId = r.WeatherId,
                    SunAngle = r.CustomTime.HasValue ? Game.ConditionProperties.GetSunAngle(r.CustomTime.Value) : (double?)null
                }));
            } catch (Exception e) when (!e.IsCancelled()) {
                NonfatalError.Notify("Can’t watch replay", e);
            }
        }, () => Selected != null && !Selected.HasError(AcErrorType.Replay_TrackIsMissing));

        protected override void OnSelectedChanged(ReplayObject value) {
            NewName = value.Name;
            NewCategory = value.Category;
            OnPropertyChanged(nameof(Categories));
            OnPropertyChanged(nameof(Car));
            OnPropertyChanged(nameof(CarPreview));
            OnPropertyChanged(nameof(Track));
            OnPropertyChanged(nameof(Subtitle));
            OnPropertyChanged(nameof(Specs));
            _watchCommand?.RaiseCanExecuteChanged();
            _renameCommand?.RaiseCanExecuteChanged();
        }
    }
}
