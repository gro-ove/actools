using System.Collections.Generic;
using System.Linq;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Helpers;
using AcManager.Tools.Objects;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// CM’s batch actions for each content type (CommonBatchActions plus the packing actions that live in CM’s WPF
    /// list pages, repeated here with the same options and saved values).
    /// </summary>
    public static class LinuxBatchActions {
        public static IReadOnlyList<BatchAction> For<T>() where T : AcObjectNew {
            // “Compress” is NTFS compression, which Linux file systems don’t have.
            var list = CommonBatchActions.GetDefaultSet<T>().Where(x => !(x is CommonBatchActions.BatchAction_Compress)).ToList();
            if (typeof(T) == typeof(CarObject)) {
                list.Add(PackCars.Instance);
                list.AddRange(LinuxCarBatchActions.All);
            }
            else if (typeof(T) == typeof(ShowroomObject)) list.Add(PackShowrooms.Instance);
            else if (typeof(T) == typeof(WeatherObject)) list.Add(PackWeather.Instance);
            return list.OrderByDescending(x => x.Priority).ThenBy(x => x.GroupPath ?? "").ThenBy(x => x.DisplayName).ToList();
        }

        public sealed class PackCars : CommonBatchActions.BatchAction_Pack<CarObject> {
            public static readonly PackCars Instance = new PackCars();

            private PackCars() : base("Batch.PackCars") { }

            private bool _packData = ValuesStorage.Get("_ba.packCars.data", true);

            public bool PackData {
                get => _packData;
                set {
                    if (Equals(value, _packData)) return;
                    _packData = value;
                    ValuesStorage.Set("_ba.packCars.data", value);
                    OnPropertyChanged();
                }
            }

            private bool _includeTemplates = ValuesStorage.Get("_ba.packCars.templates", true);

            public bool IncludeTemplates {
                get => _includeTemplates;
                set {
                    if (Equals(value, _includeTemplates)) return;
                    _includeTemplates = value;
                    ValuesStorage.Set("_ba.packCars.templates", value);
                    OnPropertyChanged();
                }
            }

            protected override AcCommonObject.AcCommonObjectPackerParams GetParams() {
                return new CarObject.CarPackerParams { PackData = PackData, IncludeTemplates = IncludeTemplates };
            }
        }

        public sealed class PackShowrooms : CommonBatchActions.BatchAction_Pack<ShowroomObject> {
            public static readonly PackShowrooms Instance = new PackShowrooms();
            private PackShowrooms() { }
            protected override AcCommonObject.AcCommonObjectPackerParams GetParams() => null;
        }

        public sealed class PackWeather : CommonBatchActions.BatchAction_Pack<WeatherObject> {
            public static readonly PackWeather Instance = new PackWeather();
            private PackWeather() { }
            protected override AcCommonObject.AcCommonObjectPackerParams GetParams() => new AcCommonObject.AcCommonObjectPackerParams();
        }
    }
}
