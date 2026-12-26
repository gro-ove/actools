using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Miscellaneous;
using AcManager.Tools.Objects;
using AcTools;
using AcTools.AcdFile;
using AcTools.Kn5File;
using AcTools.DataFile;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using AcTools.Utils.Physics;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// The car batch actions from CM’s cars list page (CarsListPage.xaml.cs, a WPF file), repeated with the same
    /// names, options and saved values. Recalculating curves and fixing specs format are CM’s car page code, repeated
    /// here; previews render through Proton (LinuxRenderBatchActions).
    /// </summary>
    public static class LinuxCarBatchActions {
        public static IEnumerable<BatchAction> All => new BatchAction[] {
            AnalyzeCar.Instance, FixBrand.Instance, FixCarClass.Instance, SortAndCleanUpTags.Instance, RecalculateWeight.Instance, UpdatePwRatio.Instance,
            RecalculateCurves.Instance, FixSpecsFormat.Instance,
            SetBrandBadge.Instance, SyncCarLogo.Instance, UnpackCarData.Instance, PackCarData.Instance, ResaveCarModel.Instance,
            LinuxRenderBatchActions.BatchAction_UpdatePreviews.Instance, LinuxRenderBatchActions.BatchAction_UpdateAmbientShadows.Instance
        };

        private static string SpecsFormat(string format, object value) => format.Replace("…", Convert.ToString(value, CultureInfo.InvariantCulture));

        // CM’s spec formats (AppStrings.CarSpecs_*_FormatTooltip).
        private const string FormatPower = "… bhp", FormatPowerAtWheels = "… whp", FormatTorque = "… Nm", FormatWeight = "… kg",
                FormatTopSpeed = "… km/h", FormatAcceleration = "… s 0–100", FormatPwRatio = "… kg/hp";

        /// <summary>CM’s “Recalculate curves” (CarsListPage.BatchAction_RecalculateCurves).</summary>
        public sealed class RecalculateCurves : BatchAction<CarObject> {
            public static readonly RecalculateCurves Instance = new RecalculateCurves();

            private RecalculateCurves() : base("Recalculate curves", "I don’t recommend to use it for Kunos cars", "UI", "Batch.RecalculateCurves") {
                DisplayApply = "Recalculate";
            }

            private bool _scaleToMaxValues = ValuesStorage.Get("_ba.recalculateCurves.scaleToMaxValues", true);

            public bool ScaleToMaxValues {
                get => _scaleToMaxValues;
                set {
                    if (Equals(value, _scaleToMaxValues)) return;
                    _scaleToMaxValues = value;
                    ValuesStorage.Set("_ba.recalculateCurves.scaleToMaxValues", value);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(UpdateMaxValues));
                    RaiseAvailabilityChanged();
                }
            }

            private double _transmissionLoss = ValuesStorage.Get("_ba.recalculateCurves.cleanUp", 0.13);

            public double TransmissionLoss {
                get => _transmissionLoss;
                set {
                    value = value.Clamp(0, 0.5);
                    if (Equals(value, _transmissionLoss)) return;
                    _transmissionLoss = value;
                    ValuesStorage.Set("_ba.recalculateCurves.cleanUp", value);
                    OnPropertyChanged();
                }
            }

            private bool _rebuildFromData = ValuesStorage.Get("_ba.recalculateCurves.rebuildFromData", true);

            public bool RebuildFromData {
                get => _rebuildFromData;
                set {
                    if (Equals(value, _rebuildFromData)) return;
                    _rebuildFromData = value;
                    ValuesStorage.Set("_ba.recalculateCurves.rebuildFromData", value);
                    OnPropertyChanged();
                    RaiseAvailabilityChanged();
                }
            }

            private bool _updateMaxValues = ValuesStorage.Get("_ba.recalculateCurves.updateMaxValues", true);

            public bool UpdateMaxValues {
                get => !_scaleToMaxValues && _updateMaxValues;
                set {
                    if (Equals(value, _updateMaxValues)) return;
                    _updateMaxValues = value;
                    ValuesStorage.Set("_ba.recalculateCurves.updateMaxValues", value);
                    OnPropertyChanged();
                }
            }

            public override bool IsAvailable(CarObject obj) => ScaleToMaxValues || RebuildFromData;

            protected override void ApplyOverride(CarObject obj) {
                Lut torqueCurve, powerCurve;
                if (RebuildFromData) {
                    var data = obj.AcdData;
                    if (data == null) return;
                    try {
                        torqueCurve = TorquePhysicUtils.LoadCarTorque(data);
                        powerCurve = TorquePhysicUtils.TorqueToPower(torqueCurve);
                    } catch (Exception e) {
                        Logging.Warning(e);
                        return;
                    }
                } else {
                    powerCurve = obj.SpecsPowerCurve?.ToLut();
                    torqueCurve = obj.SpecsTorqueCurve?.ToLut();
                }

                if (ScaleToMaxValues) {
                    var power = FlexibleParser.TryParseDouble(obj.SpecsBhp);
                    var torque = FlexibleParser.TryParseDouble(obj.SpecsTorque);
                    if (!power.HasValue && !torque.HasValue) return;
                    if (!torque.HasValue) {
                        if (powerCurve == null) return;
                        powerCurve.ScaleToSelf(power.Value);
                        var temporaryCurve = TorquePhysicUtils.PowerToTorque(powerCurve);
                        temporaryCurve.UpdateBoundingBox();
                        torqueCurve?.ScaleToSelf(temporaryCurve.MaxY);
                    } else if (!power.HasValue) {
                        if (torqueCurve == null) return;
                        torqueCurve.ScaleToSelf(torque.Value);
                        var temporaryCurve = TorquePhysicUtils.TorqueToPower(torqueCurve);
                        temporaryCurve.UpdateBoundingBox();
                        powerCurve?.ScaleToSelf(temporaryCurve.MaxY);
                    } else {
                        powerCurve?.ScaleToSelf(power.Value);
                        torqueCurve?.ScaleToSelf(torque.Value);
                    }
                } else {
                    var multiplier = 1d / (1d - TransmissionLoss);
                    torqueCurve?.TransformSelf(x => x.Y * multiplier);
                    powerCurve?.TransformSelf(x => x.Y * multiplier);
                }

                if (powerCurve != null) obj.SpecsPowerCurve = new GraphData(powerCurve);
                if (torqueCurve != null) obj.SpecsTorqueCurve = new GraphData(torqueCurve);

                if (UpdateMaxValues) {
                    // MaxY values were updated while creating new GraphData instances above.
                    if (torqueCurve != null) {
                        obj.SpecsTorque = SpecsFormat(FormatTorque, torqueCurve.MaxY.ToString("F0", CultureInfo.InvariantCulture))
                                + (TransmissionLoss == 0d ? "*" : "");
                    }
                    if (powerCurve != null) {
                        obj.SpecsBhp = SpecsFormat(TransmissionLoss == 0d ? FormatPowerAtWheels : FormatPower,
                                powerCurve.MaxY.ToString("F0", CultureInfo.InvariantCulture));
                    }
                }
            }
        }

        /// <summary>CM’s “Fix specs format” (the car page’s FixFormatCommand for every spec).</summary>
        public sealed class FixSpecsFormat : BatchAction<CarObject> {
            public static readonly FixSpecsFormat Instance = new FixSpecsFormat();

            private FixSpecsFormat() : base("Fix specs format", "This way, they’ll be more readable", "UI", null) {
                DisplayApply = "Fix";
            }

            public override bool IsAvailable(CarObject obj) => true;

            private static readonly Regex FixAccelerationRegex = new Regex(@"0\s*[-–—]\s*\d\d+", RegexOptions.Compiled);

            private static string Fix(string format, string value, bool power) {
                if (value == null) return null;
                if (power && (value.IndexOf('*') != -1 || value.IndexOf("whp", StringComparison.OrdinalIgnoreCase) != -1)) {
                    var fixedPower = FixAccelerationRegex.Replace(value, "");
                    return SpecsFormat(FormatPowerAtWheels,
                            FlexibleParser.TryParseDouble(fixedPower, out var p) ? p.Round(0.01).ToInvariantString() : "--");
                }
                var fixedValue = FixAccelerationRegex.Replace(value, "");
                fixedValue = SpecsFormat(format, FlexibleParser.TryParseDouble(fixedValue, out var v) ? v.Round(0.01).ToInvariantString() : "--");
                return value.IndexOf('*') == -1 ? fixedValue : fixedValue + "*";
            }

            protected override void ApplyOverride(CarObject obj) {
                // As CM’s command with no key: every spec, correct ones come out the same.
                obj.SpecsBhp = Fix(FormatPower, obj.SpecsBhp, true);
                obj.SpecsTorque = Fix(FormatTorque, obj.SpecsTorque, false);
                obj.SpecsWeight = Fix(FormatWeight, obj.SpecsWeight, false);
                obj.SpecsTopSpeed = Fix(FormatTopSpeed, obj.SpecsTopSpeed, false);
                obj.SpecsAcceleration = Fix(FormatAcceleration, obj.SpecsAcceleration, false);
                obj.SpecsPwRatio = Fix(FormatPwRatio, obj.SpecsPwRatio, false);
            }
        }

        public sealed class FixBrand : BatchAction<CarObject> {
            public static readonly FixBrand Instance = new FixBrand();

            private FixBrand() : base("Fix brand", "Try to guess brand if it’s not in the list", "UI", "Batch.FixBrand") {
                DisplayApply = "Try";
            }

            private bool _updateBrandBadge = ValuesStorage.Get("_ba.fixBrand.badge", SettingsHolder.Content.ChangeBrandIconAutomatically);

            public bool UpdateBrandBadge {
                get => _updateBrandBadge;
                set {
                    if (Equals(value, _updateBrandBadge)) return;
                    _updateBrandBadge = value;
                    ValuesStorage.Set("_ba.fixBrand.badge", value);
                    OnPropertyChanged();
                }
            }

            private bool _searchInTags = ValuesStorage.Get("_ba.fixBrand.fromTags", true);

            public bool SearchInTags {
                get => _searchInTags;
                set {
                    if (Equals(value, _searchInTags)) return;
                    _searchInTags = value;
                    ValuesStorage.Set("_ba.fixBrand.fromTags", value);
                    OnPropertyChanged();
                }
            }

            private bool _searchInTheMiddle = ValuesStorage.Get("_ba.fixBrand.fromMiddle", true);

            public bool SearchInTheMiddle {
                get => _searchInTheMiddle;
                set {
                    if (Equals(value, _searchInTheMiddle)) return;
                    _searchInTheMiddle = value;
                    ValuesStorage.Set("_ba.fixBrand.fromMiddle", value);
                    OnPropertyChanged();
                }
            }

            private bool _updateName = ValuesStorage.Get("_ba.fixBrand.name", true);

            public bool UpdateName {
                get => _updateName;
                set {
                    if (Equals(value, _updateName)) return;
                    _updateName = value;
                    ValuesStorage.Set("_ba.fixBrand.name", value);
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FixNamesWithoutBrands));
                }
            }

            private bool _fixNamesWithoutBrands = ValuesStorage.Get("_ba.fixBrand.fixName", true);

            public bool FixNamesWithoutBrands {
                get => _fixNamesWithoutBrands && _updateName;
                set {
                    if (Equals(value, _fixNamesWithoutBrands)) return;
                    _fixNamesWithoutBrands = value;
                    ValuesStorage.Set("_ba.fixBrand.fixName", value);
                    OnPropertyChanged();
                    RaiseAvailabilityChanged();
                }
            }

            public override bool IsAvailable(CarObject obj) {
                return obj.Brand == null || FixNamesWithoutBrands && obj.Name?.StartsWith(obj.Brand) == false
                        || !SuggestionLists.CarBrandsList.Contains(obj.Brand);
            }

            private string[] _brands;

            public override Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                _brands = SuggestionLists.CarBrandsList.ToArray();
                return base.ApplyAsync(list, progress, cancellation);
            }

            protected override void ApplyOverride(CarObject obj) {
                if (obj.Brand != null && Array.IndexOf(_brands, obj.Brand) != -1
                        && (!FixNamesWithoutBrands || obj.Name?.StartsWith(obj.Brand) != false)) return;

                var newBrand = (obj.Brand == null ? null : _brands.FirstOrDefault(x => string.Equals(x, obj.Brand.Trim(), StringComparison.InvariantCultureIgnoreCase)))
                        ?? _brands.FirstOrDefault(x => Regex.IsMatch(obj.DisplayName, $@"^\W*{Regex.Escape(x)}\b", RegexOptions.IgnoreCase))
                        ?? (SearchInTheMiddle ? _brands.FirstOrDefault(x => Regex.IsMatch(obj.DisplayName, $@"\b{Regex.Escape(x)}\b", RegexOptions.IgnoreCase)) : null)
                        ?? (SearchInTags ? _brands.FirstOrDefault(x => obj.Tags.ContainsIgnoringCase(x)) : null);
                if (newBrand == null) return;

                obj.Brand = newBrand;
                if (UpdateBrandBadge) {
                    var entry = FilesStorage.Instance.GetContentFile(ContentCategory.BrandBadges, newBrand + ".png");
                    if (entry.Exists) {
                        try {
                            File.Copy(entry.Filename, obj.BrandBadge, true);
                        } catch (Exception ex) {
                            Logging.Warning(ex);
                        }
                    }
                }

                if (UpdateName && obj.Name != null) {
                    var name = newBrand + " " + Regex.Replace(obj.Name, $@"\b{Regex.Escape(newBrand)}\b", "", RegexOptions.IgnoreCase);
                    obj.NameEditable = Regex.Replace(name, @"\s+", " ").Trim();
                }
            }
        }

        public sealed class FixCarClass : BatchAction<CarObject> {
            public static readonly FixCarClass Instance = new FixCarClass();

            private FixCarClass() : base("Fix car class", "If wrong, try to guess from data and model", "UI", "Batch.FixCarClass") {
                DisplayApply = "Fix";
            }

            public override bool IsAvailable(CarObject obj) {
                return UpdateAll || obj.CarClass != "race" && obj.CarClass != "street";
            }

            private bool _updateAll = ValuesStorage.Get<bool>("_ba.fixCarClass.updateAll");

            public bool UpdateAll {
                get => _updateAll;
                set {
                    if (Equals(value, _updateAll)) return;
                    _updateAll = value;
                    ValuesStorage.Set("_ba.fixCarClass.updateAll", value);
                    OnPropertyChanged();
                    RaiseAvailabilityChanged();
                }
            }

            protected override async Task ApplyOverrideAsync(CarObject obj) {
                if (!IsAvailable(obj)) return;
                obj.CarClass = await Task.Run(() => CarUtils.TryToGuessCarClass(obj));
            }
        }

        public sealed class SortAndCleanUpTags : BatchAction<CarObject> {
            public static readonly SortAndCleanUpTags Instance = new SortAndCleanUpTags();

            private SortAndCleanUpTags() : base("Sort & clean tags", "This way, they’ll be more readable", "UI", "Batch.SortAndCleanUpTags") {
                DisplayApply = "Fix";
            }

            private bool _sortTags = ValuesStorage.Get("_ba.sortOutTags.sort", true);

            public bool SortTags {
                get => _sortTags;
                set {
                    if (Equals(value, _sortTags)) return;
                    _sortTags = value;
                    ValuesStorage.Set("_ba.sortOutTags.sort", value);
                    OnPropertyChanged();
                    RaiseAvailabilityChanged();
                }
            }

            private bool _cleanUpTags = ValuesStorage.Get("_ba.sortOutTags.cleanUp", true);

            public bool CleanUpTags {
                get => _cleanUpTags;
                set {
                    if (Equals(value, _cleanUpTags)) return;
                    _cleanUpTags = value;
                    ValuesStorage.Set("_ba.sortOutTags.cleanUp", value);
                    OnPropertyChanged();
                    RaiseAvailabilityChanged();
                }
            }

            public override bool IsAvailable(CarObject obj) => true;

            public override int OnSelectionChanged(IList list) {
                return SortTags || CleanUpTags ? base.OnSelectionChanged(list) : 0;
            }

            protected override void ApplyOverride(CarObject obj) {
                if (SortTags) {
                    if (CleanUpTags) obj.TagsCleanUpAndSortCommand.Execute();
                    else obj.TagsSortCommand.Execute();
                } else if (CleanUpTags) {
                    obj.TagsCleanUpCommand.Execute();
                }
            }
        }

        public sealed class RecalculateWeight : BatchAction<CarObject> {
            public static readonly RecalculateWeight Instance = new RecalculateWeight();

            private RecalculateWeight() : base("Recalculate weight", "Set weight to physics value", "UI", null) {
                DisplayApply = "Recalculate";
            }

            public override bool IsAvailable(CarObject obj) => true;

            protected override void ApplyOverride(CarObject obj) {
                var data = obj.AcdData;
                var weight = data?.GetIniFile("car.ini")["BASIC"].GetInt("TOTALMASS", 0);
                if (weight == null || data.IsEmpty || weight < CommonAcConsts.DriverWeight) return;
                obj.SpecsWeight = SpecsFormat("… kg", (weight.Value - CommonAcConsts.DriverWeight).ToString("F0", CultureInfo.InvariantCulture));
            }
        }

        public sealed class UpdatePwRatio : BatchAction<CarObject> {
            public static readonly UpdatePwRatio Instance = new UpdatePwRatio();

            private UpdatePwRatio() : base("Update P/W Ratio", "Simply divide car’s weight by its BHP", "UI", null) {
                DisplayApply = "Update";
            }

            public override bool IsAvailable(CarObject obj) => true;

            protected override void ApplyOverride(CarObject obj) {
                if (!FlexibleParser.TryParseDouble(obj.SpecsBhp, out var power) || !FlexibleParser.TryParseDouble(obj.SpecsWeight, out var weight)) return;
                obj.SpecsPwRatio = SpecsFormat("… kg/hp", (weight / power).Round(0.01));
            }
        }

        public sealed class SetBrandBadge : BatchAction<CarObject> {
            public static readonly SetBrandBadge Instance = new SetBrandBadge();

            private SetBrandBadge() : base("Update brand badge", "Will be updated if exists in library", "UI", null) { }

            private List<FilesStorage.ContentEntry> _badges;

            public override bool IsAvailable(CarObject obj) => true;

            public override Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                _badges = FilesStorage.Instance.GetContentFiles(ContentCategory.BrandBadges).ToList();
                return base.ApplyAsync(list, progress, cancellation);
            }

            protected override void ApplyOverride(CarObject obj) {
                var badge = _badges.FirstOrDefault(x => string.Equals(x.Name, obj.Brand, StringComparison.OrdinalIgnoreCase));
                if (badge == null) return;
                if (File.Exists(obj.BrandBadge)) FileUtils.Recycle(obj.BrandBadge);
                File.Copy(badge.Filename, obj.BrandBadge);
            }
        }

        public sealed class SyncCarLogo : BatchAction<CarObject> {
            public static readonly SyncCarLogo Instance = new SyncCarLogo();

            private SyncCarLogo() : base("Update car’s logo", "Replace them by brand badges", "Look", "Batch.SyncCarLogo") { }

            public override bool IsAvailable(CarObject obj) => true;

            private bool _differentOnly = ValuesStorage.Get("_ba.syncCarLogos.differentOnly", true);

            public bool DifferentOnly {
                get => _differentOnly;
                set {
                    if (Equals(value, _differentOnly)) return;
                    _differentOnly = value;
                    ValuesStorage.Set("_ba.syncCarLogos.differentOnly", value);
                    OnPropertyChanged();
                }
            }

            private bool _preferHardlinks = ValuesStorage.Get("_ba.syncCarLogos.hardlinks", true);

            public bool PreferHardlinks {
                get => _preferHardlinks;
                set {
                    if (Equals(value, _preferHardlinks)) return;
                    _preferHardlinks = value;
                    ValuesStorage.Set("_ba.syncCarLogos.hardlinks", value);
                    OnPropertyChanged();
                }
            }

            protected override void ApplyOverride(CarObject obj) {
                var brandBadge = new FileInfo(obj.BrandBadge);
                if (!brandBadge.Exists) return;
                var logo = new FileInfo(obj.LogoIcon);
                if (DifferentOnly && logo.Exists && logo.Length == brandBadge.Length && logo.LastWriteTime == brandBadge.LastWriteTime) return;
                if (PreferHardlinks) FileUtils.HardLinkOrCopy(brandBadge.FullName, logo.FullName, true);
                else File.Copy(brandBadge.FullName, logo.FullName, true);
            }
        }

        public sealed class UnpackCarData : BatchAction<CarObject> {
            public static readonly UnpackCarData Instance = new UnpackCarData();

            private UnpackCarData() : base("Unpack car data",
                    "Extract “data.acd” into “data” folders (if there is already such a folder, new one will be created next to it)", "Developer", null) {
                DisplayApply = "Unpack";
            }

            public override bool IsAvailable(CarObject obj) => true;

            protected override void ApplyOverride(CarObject obj) {
                try {
                    var source = Path.Combine(obj.Location, "data.acd");
                    if (!File.Exists(source)) return;
                    Acd.FromFile(source).ExportDirectory(FileUtils.EnsureUnique(Path.Combine(obj.Location, "data")));
                } catch (Exception e) {
                    NonfatalError.NotifyBackground("Can’t read data", e);
                }
            }
        }

        public sealed class PackCarData : BatchAction<CarObject> {
            public static readonly PackCarData Instance = new PackCarData();

            private PackCarData() : base("Pack car data", "Pack “data” folder into “data.acd” if there is no such file", "Developer", "Batch.PackCarData") {
                DisplayApply = "Pack";
            }

            private bool _overrideExisting = ValuesStorage.Get("BatchAction_AnalyzeCar.OverrideExisting", false);

            public bool OverrideExisting {
                get => _overrideExisting;
                set {
                    if (Equals(value, _overrideExisting)) return;
                    _overrideExisting = value;
                    ValuesStorage.Set("BatchAction_AnalyzeCar.OverrideExisting", value);
                    OnPropertyChanged();
                }
            }

            public override bool IsAvailable(CarObject obj) => true;

            protected override void ApplyOverride(CarObject obj) {
                try {
                    var destination = Path.Combine(obj.Location, "data.acd");
                    var dataDirectory = Path.Combine(obj.Location, "data");
                    if (!Directory.Exists(dataDirectory) || !OverrideExisting && File.Exists(destination)) return;
                    if (OverrideExisting && File.Exists(destination)) FileUtils.Recycle(destination);
                    Acd.FromDirectory(dataDirectory).Save(destination);
                } catch (Exception e) {
                    NonfatalError.NotifyBackground("Can’t pack data", "Make sure there is enough space.", e);
                }
            }
        }
        /// <summary>CM’s “Analyze” (CarsListPage.BatchAction_AnalyzeCar): opens the car analyzer for the selected cars.</summary>
        public sealed class AnalyzeCar : BatchAction<CarObject> {
            public static readonly AnalyzeCar Instance = new AnalyzeCar();

            private AnalyzeCar() : base("Analyze", "Check for common issues", null, "Batch.AnalyzeCar") {
                DisplayApply = "Analyze";
                InternalWaitingDialog = true;
                Priority = 1;
            }

            private bool _checkModels = ValuesStorage.Get("BatchAction_AnalyzeCar.CheckModels", true);

            public bool CheckModels {
                get => _checkModels;
                set {
                    if (Equals(value, _checkModels)) return;
                    _checkModels = value;
                    ValuesStorage.Set("BatchAction_AnalyzeCar.CheckModels", value);
                    OnPropertyChanged();
                }
            }

            public override bool IsAvailable(CarObject obj) => true;

            public override Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                var cars = OfType(list).OrderBy(x => x.Name).ToList();
                Views.MainWindow.Instance?.ShowEditor(new Controls.CarAnalyzerView(cars, CheckModels, cars.Count == 1,
                        () => Views.MainWindow.Instance?.ShowEditor(null)));
                return Task.CompletedTask;
            }
        }

        /// <summary>CM’s “Re-save car model” (CarsListPage.BatchAction_ResaveCarModel).</summary>
        public sealed class ResaveCarModel : BatchAction<CarObject> {
            public static readonly ResaveCarModel Instance = new ResaveCarModel();

            private ResaveCarModel() : base("Re-save car model", "Might help with some damaged models", "Developer", null) {
                DisplayApply = "Re-save";
            }

            public override bool IsAvailable(CarObject obj) => true;

            protected override void ApplyOverride(CarObject obj) {
                try {
                    var kn5 = Kn5.FromFile(AcPaths.GetMainCarFilename(obj.Location, obj.AcdData, false) ?? throw new Exception());
                    kn5.SaveRecyclingOriginal(kn5.OriginalFilename);
                } catch (Exception e) {
                    NonfatalError.NotifyBackground("Can’t re-save model", e);
                }
            }
        }
    }
}
