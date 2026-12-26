using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AcManager.Tools.GameProperties;
using AcTools;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Windows.Controls;
using ImageMagick;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s “Update preview” for tracks and weather (TrackPreviewsCreator, SelectedWeatherPage): a race with the last Quick
    /// Drive settings and that track or weather, in which the player takes screenshots (F8); afterwards, one of the new
    /// screenshots is picked and becomes the preview, cut to AC’s size. Or an existing image is used (the “…” button).
    /// </summary>
    public static class PreviewShots {
        // CM’s keys, so the how-to shows once for both.
        public const string KeyTrack = "SelectTrackPage.UpdatePreviewMessageShown", KeyWeather = "swp.upms";

        // CM’s “Track Previews How-To” (AcManager/About/ImportantTips), with the Linux keys spelled out.
        private const string HowTo = "To make a new preview, a race starts as usual, but instead of driving, take some picturesque "
                + "shots: you’ll choose one of them afterwards.\n\n"
                + " • Press F8 to take a shot;\n"
                + " • Press F7 for the free camera (enable it in AC’s settings), arrows to move it, Ctrl or Shift for its speed;\n"
                + " • PageUp and PageDown tune exposure;\n"
                + " • The shot is cut and resized to match Kunos previews.";

        /// <summary>For tests (ACTOOLS_PREVIEW_SHOT_TEST): after the race (replaced by a race.ini dump there), copies this image
        /// into AC’s screenshots folder, and picks the first new shot without asking.</summary>
        internal static string TestShot;

        public static async Task ShotAndApplyAsync(string previewImage, bool trackSize, string howToKey, Func<Task> run) {
            if (TestShot == null && !ValuesStorage.Get<bool>(howToKey)
                    && ModernDialog.ShowMessage(HowTo, "How to", System.Windows.MessageBoxButton.OKCancel) != System.Windows.MessageBoxResult.OK) {
                return;
            }

            var directory = AcPaths.GetDocumentsScreensDirectory();
            var shots = FileUtils.GetFilesSafe(directory);

            await run();
            if (TestShot != null) {
                Directory.CreateDirectory(directory);
                var copy = Path.Combine(directory, $"Screenshot_test_{DateTime.Now:yyyyMMdd-HHmmss}{Path.GetExtension(TestShot)}");
                File.Copy(TestShot, copy);
                Console.WriteLine("[preview-shot] test shot: " + copy);
            }

            if (ScreenshotsConverter.CurrentConversion?.IsCompleted == false) {
                await ScreenshotsConverter.CurrentConversion;
            }

            var newShots = FileUtils.GetFilesSafe(directory)
                    .Where(x => !shots.ArrayContains(x) && Regex.IsMatch(x, @"\.(jpe?g|png|bmp)$", RegexOptions.IgnoreCase)).ToList();
            if (newShots.Count == 0) {
                NonfatalError.Notify("Can’t update preview", "No new screenshots: press F8 in the race to take one.");
                return;
            }

            ValuesStorage.Set(howToKey, true);
            var shot = TestShot != null ? newShots[0] : PickShot(newShots);
            if (shot == null) return;
            await ApplyAsync(shot, previewImage, trackSize);
        }

        public static async Task ApplyExistingAsync(string previewImage, bool trackSize) {
            var file = await PickImageAsync();
            if (file != null) await ApplyAsync(file, previewImage, trackSize);
        }

        private static async Task ApplyAsync(string source, string previewImage, bool trackSize) {
            try {
                await Task.Run(() => {
                    if (trackSize) {
                        LinuxSolutions.ApplyPreview(source, previewImage);
                    } else {
                        // CM: ImageUtils.ApplyPreview at AC’s preview size (ImageMagick, JPEG); the old one goes to the bin.
                        // CM lets it delete the chosen image afterwards; here the screenshot (or picked file) is kept.
                        using (var t = FileUtils.RecycleOriginal(previewImage)) {
                            ImageUtils.ApplyPreview(source, t.Filename, CommonAcConsts.PreviewWidth, CommonAcConsts.PreviewHeight, null, true);
                        }
                    }
                });
                Controls.CachedImage.Forget(Path.GetDirectoryName(previewImage));
            } catch (Exception e) {
                NonfatalError.Notify("Can’t update preview", e);
            }
        }

        // CM’s ImageViewer.SelectDialog: the new shots side by side, one picked.
        private static string PickShot(IReadOnlyList<string> shots) {
            string result = null;
            var dialog = new DialogWindow("Choose a shot for the preview", "", 900);
            var list = new ListBox { MaxHeight = 520, Width = 860 };
            list.ItemsPanel = new FuncTemplate<Panel>(() => new WrapPanel());
            var items = new List<ListBoxItem>();
            foreach (var shot in shots) {
                Bitmap bitmap = null;
                try {
                    using (var stream = File.OpenRead(shot)) bitmap = Bitmap.DecodeToWidth(stream, 260);
                } catch (Exception e) {
                    Logging.Warning(e.Message);
                }
                items.Add(new ListBoxItem {
                    Tag = shot, Margin = new Thickness(4),
                    Content = new StackPanel {
                        Children = {
                            new Image { Source = bitmap, Width = 260, Height = 146, Stretch = Stretch.UniformToFill },
                            new TextBlock { Text = Path.GetFileName(shot), FontSize = 11, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 }
                        }
                    }
                });
            }
            list.ItemsSource = items;
            list.SelectedIndex = items.Count - 1;
            list.DoubleTapped += (s, e) => {
                result = (list.SelectedItem as ListBoxItem)?.Tag as string;
                if (result != null) dialog.Close();
            };
            dialog.AddContent(list);
            dialog.AddButton("Use", () => {
                result = (list.SelectedItem as ListBoxItem)?.Tag as string;
                dialog.Close();
            }, true);
            dialog.AddButton("Cancel", () => dialog.Close(), false, true);
            dialog.ShowModalBlocking(Views.MainWindow.Instance?.IsVisible == true ? Views.MainWindow.Instance : null);
            return result;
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
                    Title = "Select image for preview", AllowMultiple = false, SuggestedStartLocation = start,
                    FileTypeFilter = new[] { new FilePickerFileType("Images") { Patterns = new[] { "*.jpg", "*.jpeg", "*.png", "*.bmp" } } }
                });
                return files.FirstOrDefault()?.TryGetLocalPath();
            });
        }
    }
}
