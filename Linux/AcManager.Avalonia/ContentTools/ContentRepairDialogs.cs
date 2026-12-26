// Linux versions of the CM pieces that CM’s UI-side content repairs (AcManager/Tools/ContentRepairUi/*.cs, compiled as
// they are) call: the transmission loss dialog, the tyres replacement entry point and the specs formatter. Same names and
// namespaces, so those files build unchanged.
using System;
using System.Globalization;
using System.Threading.Tasks;
using AcManager.Avalonia.Platform;
using AcManager.Tools;
using AcManager.Tools.Filters.Testers;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Windows.Controls;
using StringBasedFilter;
using System.Linq;

namespace AcManager.Pages.Selected {
    public static class SelectedAcObjectViewModel {
        // SelectedAcObjectViewModel.SpecsFormat.
        public static string SpecsFormat(string format, object value) {
            return format.Replace(@"…", value.ToInvariantString()).Replace(@"...", value.ToInvariantString());
        }
    }
}

namespace AcManager.Pages.Dialogs {
    internal static class LinuxDialogOwner {
        public static Window Get() {
            var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            return window?.IsVisible == true ? window : null;
        }
    }

    /// <summary>
    /// CM’s CarTransmissionLossSelector: how much of the engine’s power the transmission loses, for turning power at the
    /// wheels (from data) into the brochure’s power. The value is kept per car in the cache, starting at 13%.
    /// </summary>
    public class CarTransmissionLossSelector {
        public double DataTorque { get; }
        public double DataPower { get; }
        public CarObject Car { get; }

        private readonly string _key;
        private double _value = double.NaN;

        public double Value {
            get => _value;
            set {
                value = value.Clamp(0d, 0.95d);
                if (value == _value) return;
                _value = value;
                Multiplier = 1d / (1d - value);
                CacheStorage.Set(_key, value);
            }
        }

        public double Multiplier { get; private set; }
        public double UiTorque => DataTorque * Multiplier;
        public double UiPower => DataPower * Multiplier;
        public bool IsResultOk { get; private set; }

        public CarTransmissionLossSelector(CarObject car, double dataTorque, double dataPower) {
            DataTorque = dataTorque;
            DataPower = dataPower;
            Car = car;
            _key = ".CarTransmissionLossSelector:" + car.Id;
            Value = CacheStorage.Get(_key, 0.13d);
        }

        /// <summary>For tests (ACTOOLS_ANALYZER_TEST): answer the dialog without showing it.</summary>
        internal static double? AutoAnswer;

        public void ShowDialog() {
            if (AutoAnswer.HasValue) {
                Value = AutoAnswer.Value;
                IsResultOk = true;
                return;
            }

            var dialog = new DialogWindow(AppStrings.CarSpecs_TransmissionLoss, "");
            var label = new TextBlock();
            var slider = new Slider { Minimum = 0, Maximum = 50, TickFrequency = 5, IsSnapToTickEnabled = false, Value = Value * 100d, Width = 360 };
            var values = new TextBlock { TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };

            void Update() {
                label.Text = $"{AppStrings.CarSpecs_TransmissionLoss}: {Value * 100d:F1}%";
                values.Text = $"Power: {DataPower:F0} {ToolsStrings.Units_WHP} → {UiPower:F0} {ToolsStrings.Units_BHP}\n"
                        + $"Torque: {DataTorque:F0} {ToolsStrings.Units_Nm} → {UiTorque:F0} {ToolsStrings.Units_Nm}";
            }

            slider.PropertyChanged += (s, e) => {
                if (e.Property != RangeBase.ValueProperty) return;
                Value = (slider.Value / 100d).Round(0.001);
                Update();
            };
            Update();

            dialog.AddContent(label);
            dialog.AddContent(slider);
            dialog.AddContent(values);
            dialog.AddContent(new TextBlock {
                Text = "Asterisk (“*”) will be added to mark values as wheels’ power and torque.",
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, Opacity = 0.7
            });
            dialog.AddButton("OK", () => {
                IsResultOk = true;
                dialog.Close();
            }, true);
            dialog.AddButton("Cancel", () => dialog.Close(), false, true);
            dialog.ShowModalBlocking(LinuxDialogOwner.Get());
        }
    }

    /// <summary>
    /// CM’s SelectCarDialog.Show(filter), used by the sound repairs: a car list with CM’s filter box (starting at the given
    /// filter), returning the picked car or null.
    /// </summary>
    public static class SelectCarDialog {
        /// <summary>For tests (ACTOOLS_ANALYZER_TEST): the car ID to pick without showing the dialog.</summary>
        internal static string AutoAnswer;

        public static CarObject Show(string filter = null) {
            CarsManager.Instance.EnsureLoaded();
            if (AutoAnswer != null) return CarsManager.Instance.GetById(AutoAnswer);

            var all = CarsManager.Instance.Loaded.OrderBy(x => x.DisplayName).ToList();
            var dialog = new DialogWindow("Select car", "", 640);
            var filterBox = new TextBox { Text = filter ?? "", Watermark = "Filter (as in CM, e.g. “bmw & year>2000”)" };
            var list = new ListBox { Height = 380, Width = 600 };
            var count = new TextBlock { Opacity = 0.7 };
            CarObject result = null;

            void Refresh() {
                IFilter<CarObject> f = null;
                try {
                    f = string.IsNullOrWhiteSpace(filterBox.Text) ? null : Filter.Create(CarObjectTester.Instance, filterBox.Text);
                } catch (Exception e) {
                    Logging.Warning(e.Message);
                }
                var items = all.Where(x => f?.Test(x) != false).ToList();
                list.ItemsSource = items.Select(x => new ListBoxItem { Content = x.DisplayName, Tag = x }).ToList();
                count.Text = $"{items.Count} of {all.Count} cars";
            }

            filterBox.TextChanged += (s, e) => Refresh();
            list.DoubleTapped += (s, e) => {
                if ((list.SelectedItem as ListBoxItem)?.Tag is CarObject car) {
                    result = car;
                    dialog.Close();
                }
            };
            Refresh();

            dialog.AddContent(filterBox);
            dialog.AddContent(list);
            dialog.AddContent(count);
            dialog.AddButton("Select", () => {
                result = (list.SelectedItem as ListBoxItem)?.Tag as CarObject;
                if (result != null) dialog.Close();
            }, true);
            dialog.AddButton("Cancel", () => dialog.Close(), false, true);
            dialog.ShowModalBlocking(LinuxDialogOwner.Get());
            return result;
        }
    }

    /// <summary>
    /// CM’s tyres replacement dialog (taking tyres from other cars, or CM’s neural tyres generator) isn’t ported: it needs
    /// the FANN plugin, a Windows native library. The repairs that offer it say so instead.
    /// </summary>
    public static class CarReplaceTyresDialog {
        public static Task<bool> RunAsync(CarObject car) {
            ModernDialog.ShowMessage(
                    "Replacing tyres isn’t available on Linux yet: CM’s tyres tool needs the FANN plugin, which only exists for Windows. "
                            + "Copy the tyres from a donor car into “tyres.ini” by hand, or use CM on Windows for this fix.",
                    "Replace tyres", System.Windows.MessageBoxButton.OK);
            return Task.FromResult(false);
        }
    }
}
