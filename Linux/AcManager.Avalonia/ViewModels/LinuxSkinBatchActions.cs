using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Helpers;
using AcManager.Tools.Objects;
using AcTools.Utils;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// The skin batch actions from CM’s skins list page (CarSkinsListPage.xaml.cs, a WPF file), repeated with the same
    /// names, options and saved values. Liveries and previews, which render, are in LinuxRenderBatchActions.
    /// </summary>
    public static class LinuxSkinBatchActions {
        public static IReadOnlyList<BatchAction> All {
            get {
                var list = CommonBatchActions.GetDefaultSet<CarSkinObject>().Where(x => !(x is CommonBatchActions.BatchAction_Compress))
                        .Concat(new BatchAction[] {
                            NameFromId.Instance, AddNamePrefix.Instance, ResetPriority.Instance, RemoveNumbers.Instance,
                            RemoveUiSkinJson.Instance, CreateMissingUiSkinJson.Instance, PackSkins.Instance,
                            LinuxRenderBatchActions.BatchAction_UpdateLivery.Instance, LinuxRenderBatchActions.BatchAction_UpdateSkinPreviews.Instance
                        });
                return list.OrderByDescending(x => x.Priority).ThenBy(x => x.GroupPath ?? "").ThenBy(x => x.DisplayName).ToList();
            }
        }

        public sealed class AddNamePrefix : BatchAction<CarSkinObject> {
            public static readonly AddNamePrefix Instance = new AddNamePrefix();

            private AddNamePrefix() : base("Add prefix or postfix", "Add prefix or postfix to skins’ names", "UI", "Batch.AddNamePrefix") {
                DisplayApply = "Add";
            }

            private string _prefix = ValuesStorage.Get("_ba.addNamePrefix.prefix", "");

            public string Prefix {
                get => _prefix;
                set {
                    if (Equals(value, _prefix)) return;
                    _prefix = value;
                    OnPropertyChanged();
                    ValuesStorage.Set("_ba.addNamePrefix.prefix", value);
                    RaiseAvailabilityChanged();
                }
            }

            private bool _postfixMode = ValuesStorage.Get("_ba.addNamePrefix.postfixMode", true);

            public bool PostfixMode {
                get => _postfixMode;
                set {
                    if (Equals(value, _postfixMode)) return;
                    _postfixMode = value;
                    OnPropertyChanged();
                    ValuesStorage.Set("_ba.addNamePrefix.postfixMode", value);
                    RaiseAvailabilityChanged();
                }
            }

            private bool _skipExisting = ValuesStorage.Get("_ba.addNamePrefix.skipExisting", true);

            public bool SkipExisting {
                get => _skipExisting;
                set {
                    if (Equals(value, _skipExisting)) return;
                    _skipExisting = value;
                    OnPropertyChanged();
                    ValuesStorage.Set("_ba.addNamePrefix.skipExisting", value);
                    RaiseAvailabilityChanged();
                }
            }

            private bool _keepSpace = ValuesStorage.Get("_ba.addNamePrefix.keepSpace", true);

            public bool KeepSpace {
                get => _keepSpace;
                set {
                    if (Equals(value, _keepSpace)) return;
                    _keepSpace = value;
                    OnPropertyChanged();
                    ValuesStorage.Set("_ba.addNamePrefix.keepSpace", value);
                }
            }

            private bool IsSet(CarSkinObject obj) {
                if (string.IsNullOrWhiteSpace(Prefix)) return true;
                if (!SkipExisting) return false;
                return (PostfixMode ? obj.NameEditable?.EndsWith(Prefix) : obj.NameEditable?.StartsWith(Prefix)) == true;
            }

            // Unlike CM, an empty prefix keeps the action listed (with no items), so the prefix can be typed in.
            public override bool IsAvailable(CarSkinObject obj) => !IsSet(obj);

            public override int OnSelectionChanged(IList list) => Math.Max(base.OnSelectionChanged(list), string.IsNullOrWhiteSpace(Prefix) ? 1 : 0);

            protected override void ApplyOverride(CarSkinObject obj) {
                if (IsSet(obj)) return;
                var v = Prefix;
                if (KeepSpace) v = PostfixMode ? " " + v.Trim() : v.Trim() + " ";
                obj.NameEditable = PostfixMode ? obj.NameEditable + v : v + obj.NameEditable;
            }
        }

        public sealed class NameFromId : BatchAction<CarSkinObject> {
            public static readonly NameFromId Instance = new NameFromId();

            private NameFromId() : base("Set name from ID", "Update name based on skins’ IDs", "UI", null) {
                DisplayApply = "Update";
            }

            public override bool IsAvailable(CarSkinObject obj) => true;

            protected override void ApplyOverride(CarSkinObject obj) {
                obj.NameEditable = AcStringValues.NameFromId(obj.Id);
            }
        }

        public sealed class RemoveNumbers : BatchAction<CarSkinObject> {
            public static readonly RemoveNumbers Instance = new RemoveNumbers();

            private RemoveNumbers() : base("Remove numbers", "In case they set incorrectly", "UI", null) {
                DisplayApply = "Reset";
            }

            public override bool IsAvailable(CarSkinObject obj) => obj.SkinNumber != null;

            protected override void ApplyOverride(CarSkinObject obj) {
                obj.SkinNumber = null;
            }
        }

        public sealed class ResetPriority : BatchAction<CarSkinObject> {
            public static readonly ResetPriority Instance = new ResetPriority();

            private ResetPriority() : base("Reset priorities", "Set all priorities to 0", "UI", null) {
                DisplayApply = "Reset";
            }

            public override bool IsAvailable(CarSkinObject obj) => obj.Priority != null;

            protected override void ApplyOverride(CarSkinObject obj) {
                obj.Priority = null;
            }
        }

        public sealed class RemoveUiSkinJson : BatchAction<CarSkinObject> {
            public static readonly RemoveUiSkinJson Instance = new RemoveUiSkinJson();

            private RemoveUiSkinJson() : base("Remove UI files", "Easy way to clean up", "UI file", null) {
                DisplayApply = "Remove";
            }

            public override bool IsAvailable(CarSkinObject obj) => obj.HasData;

            public override Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                return Task.Run(() => FileUtils.Recycle(OfType(list).Select(x => x.JsonFilename).ToArray()));
            }
        }

        public sealed class CreateMissingUiSkinJson : BatchAction<CarSkinObject> {
            public static readonly CreateMissingUiSkinJson Instance = new CreateMissingUiSkinJson();

            private CreateMissingUiSkinJson() : base("Create missing UI files", "And generate names from IDs", "UI file", null) {
                DisplayApply = "Check";
            }

            public override bool IsAvailable(CarSkinObject obj) => !obj.HasData;

            protected override Task ApplyOverrideAsync(CarSkinObject obj) => obj.SaveAsync();
        }

        public sealed class PackSkins : CommonBatchActions.BatchAction_Pack<CarSkinObject> {
            public static readonly PackSkins Instance = new PackSkins();

            private PackSkins() : base("Batch.PackCarSkins") { }

            private bool _cmForFlag = ValuesStorage.Get("_ba.packSkins.cmForFlag", true);

            public bool CmForFlag {
                get => _cmForFlag;
                set {
                    if (Equals(value, _cmForFlag)) return;
                    _cmForFlag = value;
                    ValuesStorage.Set("_ba.packSkins.cmForFlag", value);
                    OnPropertyChanged();
                }
            }

            private bool _cmPaintShopValues = ValuesStorage.Get("_ba.packSkins.cmPaintShopValues", true);

            public bool CmPaintShopValues {
                get => _cmPaintShopValues;
                set {
                    if (Equals(value, _cmPaintShopValues)) return;
                    _cmPaintShopValues = value;
                    ValuesStorage.Set("_ba.packSkins.cmPaintShopValues", value);
                    OnPropertyChanged();
                }
            }

            private bool _packWithSkinIni = ValuesStorage.Get("_ba.packSkins.packWithSkinIni", true);

            public bool PackWithSkinIni {
                get => _packWithSkinIni;
                set {
                    if (Equals(value, _packWithSkinIni)) return;
                    _packWithSkinIni = value;
                    ValuesStorage.Set("_ba.packSkins.packWithSkinIni", value);
                    OnPropertyChanged();
                }
            }

            protected override AcCommonObject.AcCommonObjectPackerParams GetParams() {
                return new CarSkinObject.CarSkinPackerParams { CmForFlag = CmForFlag, CmPaintShopValues = CmPaintShopValues, PackWithSkinIni = PackWithSkinIni };
            }
        }
    }
}
