using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Avalonia.Platform;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Managers.Presets;
using AcManager.Tools.Objects;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// CM’s batch actions that render, under the same names: car and skin previews (CustomPreviewUpdater through Proton,
    /// with one of CM’s Custom Previews presets) and livery icons (CM’s livery styles, drawn by Avalonia).
    /// </summary>
    public static class LinuxRenderBatchActions {
        private const string KeyPreset = "Linux.Previews.Preset";

        private static IReadOnlyList<string> PresetNames() => PreviewUpdater.GetPresets().Select(x => x.DisplayName).ToList();

        private static ISavedPresetEntry FindPreset(string name)
            => PreviewUpdater.GetPresets().FirstOrDefault(x => x.DisplayName == name) ?? PreviewUpdater.GetPresets().FirstOrDefault()
                    ?? throw new InvalidOperationException("No Custom Previews presets (they come with CM’s data)");

        private static void Forget(IEnumerable<CarObject> cars) {
            var locations = cars.Select(x => x.Location).ToList();
            Dispatcher.UIThread.Post(() => {
                foreach (var location in locations) Controls.CachedImage.Forget(location);
            });
        }

        /// <summary>CM’s cars list: “Update ambient shadows”, with the settings last used in Custom Showroom’s tool.</summary>
        public sealed class BatchAction_UpdateAmbientShadows : BatchAction<CarObject> {
            public static readonly BatchAction_UpdateAmbientShadows Instance = new BatchAction_UpdateAmbientShadows();

            private BatchAction_UpdateAmbientShadows() : base("Update ambient shadows", "Using previously used params", "Graphics", null) {
                DisplayApply = "Update";
            }

            public override bool IsAvailable(CarObject obj) => AmbientShadows.WhyUnavailable() == null;

            public override async Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                var cars = OfType(list).ToList();
                for (var i = 0; i < cars.Count; i++) {
                    cancellation.ThrowIfCancellationRequested();
                    progress?.Report(new AsyncProgressEntry(cars[i].DisplayName, (double)i / cars.Count));
                    try {
                        await AmbientShadows.UpdateAsync(cars[i], cancellation);
                    } catch (Exception e) when (!(e is OperationCanceledException)) {
                        NonfatalError.Notify($"Can’t update ambient shadows of {cars[i].DisplayName}", e);
                    }
                }
                Forget(cars);
            }
        }

        /// <summary>CM’s cars list: “Update previews”, every skin of the selected cars, in one run of the tool.</summary>
        public sealed class BatchAction_UpdatePreviews : BatchAction<CarObject> {
            public static readonly BatchAction_UpdatePreviews Instance = new BatchAction_UpdatePreviews();

            private BatchAction_UpdatePreviews() : base("Update previews", "With CM’s renderer (through Proton) and a Custom Previews preset", "Look", null) {
                DisplayApply = "Update";
                Priority = 1;
            }

            private string _preset = ValuesStorage.Get<string>(KeyPreset);

            public string Preset {
                get => _preset ?? PresetOptions.FirstOrDefault();
                set {
                    if (Equals(value, _preset)) return;
                    _preset = value;
                    OnPropertyChanged();
                    ValuesStorage.Set(KeyPreset, value);
                }
            }

            public IReadOnlyList<string> PresetOptions => PresetNames();

            public override bool IsAvailable(CarObject obj) => PreviewUpdater.WhyUnavailable() == null;

            public override async Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                var cars = OfType(list).ToList();
                if (cars.Count == 0) return;
                progress?.Report(new AsyncProgressEntry($"Shooting previews for {cars.Count} car{(cars.Count == 1 ? "" : "s")}…", null));
                await PreviewUpdater.UpdateAsync(cars.Select(x => x.Id).ToList(), FindPreset(Preset), cancellation);
                Forget(cars);
            }
        }

        /// <summary>
        /// CM’s skins list: “Update previews” for the selected skins. The tool shoots every skin of a car, so the other
        /// skins’ previews are put back afterwards.
        /// </summary>
        public sealed class BatchAction_UpdateSkinPreviews : BatchAction<CarSkinObject> {
            public static readonly BatchAction_UpdateSkinPreviews Instance = new BatchAction_UpdateSkinPreviews();

            private BatchAction_UpdateSkinPreviews() : base("Update previews", "With CM’s renderer (through Proton) and a Custom Previews preset", "Look", null) {
                DisplayApply = "Update";
                Priority = 1;
            }

            public string Preset {
                get => BatchAction_UpdatePreviews.Instance.Preset;
                set {
                    BatchAction_UpdatePreviews.Instance.Preset = value;
                    OnPropertyChanged();
                }
            }

            public IReadOnlyList<string> PresetOptions => PresetNames();

            public override bool IsAvailable(CarSkinObject obj) => PreviewUpdater.WhyUnavailable() == null;

            public override async Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation) {
                var skins = OfType(list).ToList();
                var cars = skins.Select(x => x.CarId).Distinct().Select(CarsManager.Instance.GetById).Where(x => x != null).ToList();
                if (cars.Count == 0) return;
                var selected = new HashSet<string>(skins.Select(x => x.Location));

                // The other skins’ previews, kept aside and put back.
                var kept = new List<(string Original, string Copy)>();
                var folder = Path.Combine(Path.GetTempPath(), "cm-kept-previews-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(folder);
                try {
                    foreach (var car in cars) {
                        await car.SkinsManager.EnsureLoadedAsync();
                        foreach (var skin in car.SkinsManager.Loaded.Where(x => !selected.Contains(x.Location) && File.Exists(x.PreviewImage))) {
                            var copy = Path.Combine(folder, kept.Count + ".jpg");
                            File.Copy(skin.PreviewImage, copy);
                            kept.Add((skin.PreviewImage, copy));
                        }
                    }
                    progress?.Report(new AsyncProgressEntry($"Shooting previews for {skins.Count} skin{(skins.Count == 1 ? "" : "s")}…", null));
                    var output = await PreviewUpdater.UpdateAsync(cars.Select(x => x.Id).ToList(), FindPreset(Preset), cancellation);
                    Logging.Write("Previews tool: " + output);
                } finally {
                    foreach (var (original, copy) in kept) {
                        try {
                            File.Copy(copy, original, true);
                        } catch (Exception e) {
                            Logging.Warning($"Can’t put back {original}: {e.Message}");
                        }
                    }
                    try {
                        Directory.Delete(folder, true);
                    } catch (Exception) {
                        // Temporary folder.
                    }
                }
                Forget(cars);
            }
        }

        /// <summary>CM’s skins list: “Update liveries”, with the style and shape last used in the livery icon editor.</summary>
        public sealed class BatchAction_UpdateLivery : BatchAction<CarSkinObject> {
            public static readonly BatchAction_UpdateLivery Instance = new BatchAction_UpdateLivery();

            private BatchAction_UpdateLivery() : base("Update liveries", "With previously used params", "Look", "Batch.UpdateLivery") {
                DisplayApply = "Update";
                Priority = 2;
            }

            private bool _randomShape = ValuesStorage.Get("_ba.updateLivery.random", true);

            public bool RandomShape {
                get => _randomShape;
                set {
                    if (Equals(value, _randomShape)) return;
                    _randomShape = value;
                    OnPropertyChanged();
                    ValuesStorage.Set("_ba.updateLivery.random", value);
                }
            }

            public override bool IsAvailable(CarSkinObject obj) => true;

            public override Task ApplyAsync(IList list, IProgress<AsyncProgressEntry> progress, CancellationToken cancellation)
                    => UpdateAsync(OfType(list).ToList(), RandomShape, progress, cancellation);

            /// <summary>New livery icons for the skins: the style, shape and number style last used in the livery icon editor
            /// (or a random shape), colours guessed per skin. Also used by the content-error fixes.</summary>
            public async Task UpdateAsync(IReadOnlyList<CarSkinObject> skins, bool randomShape, IProgress<AsyncProgressEntry> progress,
                    CancellationToken cancellation) {
                var styles = LiveryResource.List("Styles");
                var shapes = LiveryResource.List("Shapes");
                var numbers = LiveryResource.List("Numbers");
                var style = styles.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>("__LiveryIconEditor.style")) ?? styles.FirstOrDefault()
                        ?? throw new InvalidOperationException("CM’s livery pieces weren’t found (they come with CM’s data)");
                var shape = shapes.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>("__LiveryIconEditor.shape")) ?? shapes.FirstOrDefault();
                var number = numbers.FirstOrDefault(x => x.Id == ValuesStorage.Get<string>("__LiveryIconEditor.numbers")) ?? numbers.FirstOrDefault();
                var random = new Random();
                var cars = new HashSet<CarObject>();
                for (var i = 0; i < skins.Count; i++) {
                    cancellation.ThrowIfCancellationRequested();
                    var skin = skins[i];
                    progress?.Report(new AsyncProgressEntry(skin.DisplayName, (double)i / skins.Count));
                    var colors = await LiveryIcons.GuessColorsAsync(skin);
                    var noNumber = string.IsNullOrWhiteSpace(skin.SkinNumber) || skin.SkinNumber == "0" || skin.SkinNumberFromId;
                    var values = new LiveryValues {
                        Color = colors[0], SecondaryColor = colors[1], TertiaryColor = colors[2], TextColor = global::Avalonia.Media.Colors.White,
                        Shape = randomShape && shapes.Count > 0 ? shapes[random.Next(shapes.Count)] : shape,
                        Numbers = noNumber ? null : number, Value = string.IsNullOrWhiteSpace(skin.SkinNumber) ? "0" : skin.SkinNumber
                    };
                    var png = await Dispatcher.UIThread.InvokeAsync(() => LiveryIcons.Render(style, values));
                    if (png == null) continue;
                    LiveryIcons.Save(skin, png);
                    var car = CarsManager.Instance.GetById(skin.CarId);
                    if (car != null) cars.Add(car);
                }
                Forget(cars);
            }
        }
    }
}
