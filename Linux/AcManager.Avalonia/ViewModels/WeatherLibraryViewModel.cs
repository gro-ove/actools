using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using FirstFloor.ModernUI.Commands;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;

namespace AcManager.Avalonia.ViewModels {
    public sealed class WeatherLibraryViewModel : ContentListViewModel<WeatherObject> {
        protected override IReadOnlyList<SortMode> CreateSortModes() => new[] { ByName, Newest };

        public WeatherLibraryViewModel() : base(WeatherManager.Instance, WeatherObjectTester.Instance, "Weather") { }

        protected override string ItemsName => "weather types";

        /// <summary>“HeavyThunderstorm” → “Heavy thunderstorm”.</summary>
        public static string TypeName(AcManager.Tools.Data.WeatherType type) {
            var spaced = Regex.Replace(type.ToString(), "(?<!^)([A-Z])", " $1").ToLowerInvariant();
            return char.ToUpper(spaced[0]) + spaced.Substring(1);
        }

        public string Subtitle => Selected == null ? null
                : ContentText.Join(TypeName(Selected.Type), Selected.Author == null ? null : "by " + Selected.Author);

        public string ToggleLabel => Selected?.Enabled == false ? "Enable" : "Disable";

        public IReadOnlyList<SpecItem> Specs {
            get {
                var w = Selected;
                if (w == null) return new SpecItem[0];
                string F(double v, string unit = null) => v.ToString("0.##", CultureInfo.InvariantCulture) + unit;
                return new[] {
                    new SpecItem("Temperature range", w.DisplayTemperatureDiapason),
                    new SpecItem("Time range", w.DisplayTimeDiapason),
                    new SpecItem("Temperature effect", w.TemperatureCoefficient == 0 ? null : F(w.TemperatureCoefficient)),
                    new SpecItem("Clouds", w.CloudsNumber == 0 ? "none" : $"{w.CloudsNumber}, cover {F(w.CloudsCover * 100, "%")}"),
                    new SpecItem("Cloud speed", F(w.CloudsSpeedMultiplier)),
                    new SpecItem("Fog distance", F(w.FogDistance, " m")),
                    new SpecItem("Fog blend", F(w.FogBlend)),
                    new SpecItem("Car lights", w.ForceCarLights ? "forced on" : null),
                    new SpecItem("Shadows", w.DisableShadows ? "disabled" : null),
                }.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToList();
            }
        }

        private ICommand _updatePreviewCommand, _updatePreviewDirectCommand;

        public ICommand UpdatePreviewCommand => _updatePreviewCommand ?? (_updatePreviewCommand = new AsyncCommand(async () => {
            var weather = Selected;
            if (weather?.Enabled != true) return;
            await Platform.PreviewShots.ShotAndApplyAsync(weather.PreviewImage, false, Platform.PreviewShots.KeyWeather,
                    () => Views.MainWindow.Instance?.RunQuickDriveWithAsync(null, weather) ?? Task.CompletedTask);
        }));

        public ICommand UpdatePreviewDirectCommand => _updatePreviewDirectCommand ?? (_updatePreviewDirectCommand = new AsyncCommand(async () => {
            var weather = Selected;
            if (weather != null) await Platform.PreviewShots.ApplyExistingAsync(weather.PreviewImage, false);
        }));

        protected override void OnSelectedChanged(WeatherObject value) {
            value.EnsureLoadedExtended(); // Clouds, fog and colour curves are read on demand.
            OnPropertyChanged(nameof(Subtitle));
            OnPropertyChanged(nameof(Specs));
            OnPropertyChanged(nameof(ToggleLabel));
        }
    }
}
