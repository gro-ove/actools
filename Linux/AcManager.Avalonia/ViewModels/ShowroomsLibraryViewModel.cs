using System.Collections.Generic;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;

namespace AcManager.Avalonia.ViewModels {
    public sealed class ShowroomsLibraryViewModel : ContentListViewModel<ShowroomObject> {
        protected override IReadOnlyList<SortMode> CreateSortModes() => new[] { ByName, Newest };

        public ShowroomsLibraryViewModel() : base(ShowroomsManager.Instance, ShowroomObjectTester.Instance, "Showrooms") { }

        protected override string ItemsName => "showrooms";

        public string Description => ContentText.CleanDescription(Selected?.Description);

        public string Credits => Selected == null ? null
                : ContentText.Join(Selected.Author == null ? null : "by " + Selected.Author,
                        Selected.Version == null ? null : "v" + Selected.Version);

        public string SoundLabel => Selected?.SoundEnabled == true ? "Mute ambient sound" : "Enable ambient sound";

        public string ToggleLabel => Selected?.Enabled == false ? "Enable" : "Disable";

        protected override void OnSelectedChanged(ShowroomObject value) {
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(Credits));
            OnPropertyChanged(nameof(SoundLabel));
            OnPropertyChanged(nameof(ToggleLabel));
            value.PropertyChanged += (s, e) => {
                if (e.PropertyName == nameof(ShowroomObject.SoundEnabled) && value == Selected) OnPropertyChanged(nameof(SoundLabel));
            };
        }
    }
}
