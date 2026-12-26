using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.AcErrors;
using AcManager.Tools.AcErrors.Solutions;
using AcManager.Tools.AcManagersNew;
using AcManager.Tools.Objects;
using AcTools;
using AcTools.Utils;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;
using ImageMagick;
using JetBrains.Annotations;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// The content-error fixes that CM does with its renderers (SolutionsFactory), with the Linux tools: skin previews
    /// (CM’s previews tool under Proton), livery icons (CM’s livery pieces), track maps and outlines (TrackMapTool under
    /// Proton) and track previews from an existing screenshot.
    /// </summary>
    internal static class LinuxSolutions {
        private static IEnumerable<CarSkinObject> Skins(IEnumerable<IAcError> errors) => errors.Select(x => x.Target).OfType<CarSkinObject>();

        private static void ShowEditor(Control editor) {
            Dispatcher.UIThread.Post(() => Views.MainWindow.Instance?.ShowEditor(editor));
        }

        private static void CloseEditor() => Views.MainWindow.Instance?.ShowEditor(null);

        [NotNull]
        public static IEnumerable<ISolution> SkinPreviewIsMissing() {
            if (PreviewUpdater.WhyUnavailable() != null) return new ISolution[0];
            return new ISolution[] {
                new AsyncMultiSolution("Generate new preview",
                        "Shoot it with CM’s previews tool (through Proton) and the preset last used for previews",
                        async errors => {
                            var skins = Skins(errors).ToList();
                            if (skins.Count == 0) throw new SolvingException();
                            await LinuxRenderBatchActions.BatchAction_UpdateSkinPreviews.Instance.ApplyAsync(
                                    skins.Select(x => (object)new AcItemWrapper(x)).ToList(), null, default);
                            if (skins.Any(x => !File.Exists(x.PreviewImage))) throw new SolvingException("The previews tool didn’t make a preview");
                        })
            };
        }

        [NotNull]
        public static IEnumerable<ISolution> SkinLiveryIsMissing() {
            return new ISolution[] {
                new AsyncMultiSolution("Generate livery",
                        "With the style and shape last used in the livery icon editor, colours from the skin",
                        errors => LinuxRenderBatchActions.BatchAction_UpdateLivery.Instance.UpdateAsync(Skins(errors).ToList(), false, null, default)),
                new AsyncMultiSolution("Generate random livery",
                        "With the style last used in the livery icon editor, a random shape and colours from the skin",
                        errors => LinuxRenderBatchActions.BatchAction_UpdateLivery.Instance.UpdateAsync(Skins(errors).ToList(), true, null, default)),
                new MultiSolution("Setup livery",
                        "Open the livery icon editor for this skin",
                        e => {
                            ShowEditor(new Controls.LiveryIconEditor((CarSkinObject)e.Target, CloseEditor));
                            throw new SolvingException();
                        }) { IsUiSolution = true }
            };
        }

        [NotNull]
        public static IEnumerable<ISolution> TrackMapIsMissing(TrackObjectBase track) {
            if (TrackMaps.WhyUnavailable() != null) return new ISolution[0];
            return new ISolution[] {
                new Solution(TrackMaps.HasAiLane(track) ? "Create map from surfaces or AI lane" : "Create map from surfaces",
                        "Open the map editor (CM’s map renderer, through Proton)",
                        e => {
                            var t = (TrackObjectBase)e.Target;
                            ShowEditor(new Controls.TrackMapEditor(t, CloseEditor, () => Controls.CachedImage.Forget(t.MainTrackObject.Location)));
                            throw new SolvingException();
                        }) { IsUiSolution = true }
            };
        }

        [NotNull]
        public static IEnumerable<ISolution> TrackOutlineIsMissing(TrackObjectBase track) {
            if (TrackMaps.WhyUnavailable() != null) return new ISolution[0];
            return new ISolution[] {
                File.Exists(track.MapImage) ? new AsyncMultiSolution("Create outline",
                        "Create a new outline from the track’s map with CM’s default settings",
                        async errors => {
                            foreach (var t in errors.Select(x => x.Target).OfType<TrackObjectBase>()) {
                                if (!File.Exists(t.MapImage)) continue;
                                var work = TrackMaps.CreateWorkFolder();
                                try {
                                    await TrackMaps.RenderOutlineAsync(t.MapImage, new TrackMaps.OutlineOptions(), work, default);
                                    TrackMaps.SaveOutline(t, work);
                                    Controls.CachedImage.Forget(t.MainTrackObject.Location);
                                } finally {
                                    FileUtils.TryToDelete(work);
                                }
                            }
                        }) : null,
                new Solution("Setup outline",
                        "Open the map editor, which also makes outlines",
                        e => {
                            var t = (TrackObjectBase)e.Target;
                            ShowEditor(new Controls.TrackMapEditor(t, CloseEditor, () => Controls.CachedImage.Forget(t.MainTrackObject.Location)));
                            throw new SolvingException();
                        }) { IsUiSolution = true }
            }.Where(x => x != null);
        }

        [NotNull]
        public static IEnumerable<ISolution> TrackPreviewIsMissing() {
            return new ISolution[] {
                new AsyncSolution("Use existing screenshot",
                        "Pick any image (AC’s screenshots folder first); it’s cropped to the middle at AC’s preview size",
                        async e => {
                            var track = (TrackObjectBase)e.Target;
                            var file = await PickImageAsync();
                            if (file == null) throw new SolvingException();
                            await Task.Run(() => ApplyPreview(file, track.PreviewImage));
                        }) { IsUiSolution = true }
            };
        }

        private static async Task<string> PickImageAsync() {
            return await Dispatcher.UIThread.InvokeAsync(async () => {
                var top = Views.MainWindow.Instance;
                if (top == null) return null;
                IStorageFolder start = null;
                try {
                    var screens = AcPaths.GetDocumentsScreensDirectory();
                    if (Directory.Exists(screens)) start = await top.StorageProvider.TryGetFolderFromPathAsync(screens);
                } catch (Exception) {
                    // No screenshots folder: the picker opens where it likes.
                }
                var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                    Title = "Image for the preview", AllowMultiple = false, SuggestedStartLocation = start,
                    FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = new[] { "*.jpg", "*.jpeg", "*.png", "*.bmp" } } }
                });
                return files.FirstOrDefault()?.TryGetLocalPath();
            });
        }

        /// <summary>CM crops in its image editor; here the image is scaled to cover AC’s preview size and cut to the middle.
        /// The old preview goes to the bin.</summary>
        internal static void ApplyPreview(string source, string previewImage) {
            using (var image = new MagickImage(source)) {
                var size = new MagickGeometry((uint)CommonAcConsts.TrackPreviewWidth, (uint)CommonAcConsts.TrackPreviewHeight) { FillArea = true };
                image.Resize(size);
                image.Crop((uint)CommonAcConsts.TrackPreviewWidth, (uint)CommonAcConsts.TrackPreviewHeight, Gravity.Center);
                image.ResetPage();
                image.Quality = 95;
                if (File.Exists(previewImage)) FileUtils.Recycle(previewImage);
                FileUtils.EnsureFileDirectoryExists(previewImage);
                image.Write(previewImage, MagickFormat.Png);
            }
        }
    }
}
