using System;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FirstFloor.ModernUI.Helpers;
using ImageMagick;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Windows.Controls {
    /// <summary>
    /// Linux version of the static, non-visual part of BetterImage (Windows/Controls/BetterImage.cs): loading images
    /// into <see cref="Image"/> wrappers for data objects. The image control itself is part of the Linux UI.
    /// </summary>
    public static class BetterImage {
        public static int OptionDecodeImageSyncThreshold = 30 * 1000;
        public static long OptionCacheTotalSize = 100 * 1024 * 1024;
        public static object WineDecodeLock;

        /// <summary>Raised by <see cref="Refresh"/>; the UI reloads images showing that file.</summary>
        public static event EventHandler<string> FileRefreshed;

        public struct Image {
            // In most cases, it’s BitmapSource.
            public readonly ImageSource ImageSource;
            public readonly int Width, Height;
            public readonly bool Downsized;
            public readonly DateTime Date;

            // In bytes
            public int Size => Width * Height * 4;

            public static Image Empty => new Image();

            public Image(ImageSource source, int width, int height, bool downsized) {
                ImageSource = source;
                Width = width;
                Height = height;
                Downsized = downsized;
                Date = DateTime.Now;
            }

            public Image(ImageSource source) {
                ImageSource = source;
                Width = (int)source.Width;
                Height = (int)source.Height;
                Downsized = true;
                Date = DateTime.Now;
            }

            public Image(BitmapSource source) {
                ImageSource = source;
                Width = source.PixelWidth;
                Height = source.PixelHeight;
                Downsized = true;
                Date = DateTime.Now;
            }

            public bool IsBroken => ImageSource == null;
        }

        private static readonly HttpClient Http = new HttpClient();

        public static Image LoadBitmapSource(string filename, int decodeWidth = -1, int decodeHeight = -1) {
            if (string.IsNullOrEmpty(filename)) return Image.Empty;
            return LoadBitmapSourceAsync(filename, decodeWidth, decodeHeight).Result;
        }

        public static Image LoadBitmapSourceFromBytes([NotNull] byte[] data, int decodeWidth = -1, int decodeHeight = -1, int attempt = 0,
                [Localizable(false)] string sourceDebug = null) {
            return Decode(data, decodeWidth, decodeHeight, sourceDebug);
        }

        public static Image LoadBitmapSourceFromFilename([NotNull] string filename, int decodeWidth = -1, int decodeHeight = -1, int attempt = 0,
                [Localizable(false)] string sourceDebug = null) {
            try {
                return File.Exists(filename) ? Decode(File.ReadAllBytes(filename), decodeWidth, decodeHeight, filename) : Image.Empty;
            } catch (Exception e) {
                Logging.Warning($"Can’t read {filename}: {e.Message}");
                return Image.Empty;
            }
        }

        public static Image LoadBitmapSourceFromMemoryStream([NotNull] MemoryStream data, int decodeWidth = -1, int decodeHeight = -1, int attempt = 0,
                [Localizable(false)] string sourceDebug = null, Func<bool> cancelledCheck = null) {
            return Decode(data.ToArray(), decodeWidth, decodeHeight, sourceDebug);
        }

        [NotNull]
        public static async Task<Image> LoadBitmapSourceAsync([CanBeNull] string filename, int decodeWidth = -1, int decodeHeight = -1) {
            if (string.IsNullOrEmpty(filename)) return Image.Empty;
            try {
                if (filename.IsWebUrl()) {
                    var bytes = await Http.GetByteArrayAsync(filename).ConfigureAwait(false);
                    return Decode(bytes, decodeWidth, decodeHeight, filename);
                }
                if (!File.Exists(filename)) return Image.Empty;
                var data = await File.ReadAllBytesAsync(filename).ConfigureAwait(false);
                return await Task.Run(() => Decode(data, decodeWidth, decodeHeight, filename)).ConfigureAwait(false);
            } catch (Exception e) {
                Logging.Warning($"Can’t load {filename}: {e.Message}");
                return Image.Empty;
            }
        }

        public static void Refresh([CanBeNull] string filename) {
            if (string.IsNullOrWhiteSpace(filename)) return;
            FileRefreshed?.Invoke(null, filename);
        }

        private static bool IsCommonFormat(MagickFormat format) {
            switch (format) {
                case MagickFormat.Png:
                case MagickFormat.Png8:
                case MagickFormat.Png24:
                case MagickFormat.Png32:
                case MagickFormat.Jpeg:
                case MagickFormat.Jpg:
                case MagickFormat.Bmp:
                case MagickFormat.Gif:
                case MagickFormat.WebP:
                    return true;
                default:
                    return false;
            }
        }

        private static MagickReadSettings GetReadSettings(string source) {
            var extension = source == null ? null : Path.GetExtension(source).ToLowerInvariant();
            return extension == ".tga" ? new MagickReadSettings { Format = MagickFormat.Tga } : null;
        }

        /// <summary>Reads the size (and converts rarer formats like DDS or TGA to PNG); doesn’t decode pixels otherwise.</summary>
        private static Image Decode(byte[] data, int decodeWidth, int decodeHeight, string source) {
            if (data == null || data.Length == 0) return Image.Empty;
            try {
                // TGA has no signature: Magick can only read it when told the format, so use the file extension.
                var settings = GetReadSettings(source);
                var info = settings == null ? new MagickImageInfo(data) : new MagickImageInfo(data, settings);
                int width = (int)info.Width, height = (int)info.Height;

                if (!IsCommonFormat(info.Format)) {
                    using var image = settings == null ? new MagickImage(data) : new MagickImage(data, settings);
                    if (decodeWidth > 0 || decodeHeight > 0) {
                        image.Resize(new MagickGeometry((uint)Math.Max(decodeWidth, 0), (uint)Math.Max(decodeHeight, 0)));
                    }
                    data = image.ToByteArray(MagickFormat.Png32);
                    width = (int)image.Width;
                    height = (int)image.Height;
                }

                // Report the size it’ll be shown at, the way WPF does with DecodePixelWidth/Height.
                var shownWidth = width;
                var shownHeight = height;
                if (decodeWidth > 0 && decodeHeight <= 0) {
                    shownWidth = decodeWidth;
                    shownHeight = (int)Math.Round((double)height * decodeWidth / width);
                } else if (decodeHeight > 0 && decodeWidth <= 0) {
                    shownHeight = decodeHeight;
                    shownWidth = (int)Math.Round((double)width * decodeHeight / height);
                } else if (decodeWidth > 0 && decodeHeight > 0) {
                    shownWidth = decodeWidth;
                    shownHeight = decodeHeight;
                }

                var bitmap = new EncodedBitmapSource(data, shownWidth, shownHeight, decodeWidth, decodeHeight, source);
                return new Image(bitmap, shownWidth, shownHeight, shownWidth != width || shownHeight != height);
            } catch (Exception e) {
                Logging.Warning($"Can’t decode {source ?? "image"}: {e.Message}");
                return Image.Empty;
            }
        }
    }
}
