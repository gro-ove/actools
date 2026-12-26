using System;
using System.Collections.Generic;
using System.IO;
using ImageMagick;

namespace System.Windows.Media.Imaging {
    /// <summary>A frame for <see cref="PngBitmapEncoder"/>; wraps a Linux bitmap stand-in.</summary>
    public sealed class BitmapFrame {
        private BitmapFrame(BitmapSource source) {
            Source = source;
        }

        public BitmapSource Source { get; }

        public static BitmapFrame Create(BitmapSource source) => new BitmapFrame(source ?? throw new ArgumentNullException(nameof(source)));
    }

    /// <summary>Encodes the Linux bitmap stand-ins (EncodedBitmapSource, CroppedBitmap) as PNG with Magick.NET.</summary>
    public sealed class PngBitmapEncoder {
        public IList<BitmapFrame> Frames { get; } = new List<BitmapFrame>();

        public void Save(Stream stream) {
            if (Frames.Count == 0) throw new InvalidOperationException("No frames to encode");
            using var image = ToMagick(Frames[0].Source);
            image.Write(stream, MagickFormat.Png32);
        }

        internal static MagickImage ToMagick(BitmapSource source) {
            switch (source) {
                case EncodedBitmapSource encoded: {
                    var image = new MagickImage(encoded.Data);
                    if (image.Width != encoded.PixelWidth || image.Height != encoded.PixelHeight) {
                        image.Resize(new MagickGeometry((uint)encoded.PixelWidth, (uint)encoded.PixelHeight) { IgnoreAspectRatio = true });
                    }
                    return image;
                }
                case CroppedBitmap cropped: {
                    var image = ToMagick(cropped.Source ?? throw new InvalidOperationException("CroppedBitmap without a source"));
                    if (!cropped.SourceRect.IsEmpty) {
                        var r = cropped.SourceRect;
                        image.Crop(new MagickGeometry(r.X, r.Y, (uint)r.Width, (uint)r.Height));
                        image.ResetPage();
                    }
                    return image;
                }
                default:
                    throw new NotSupportedException($"Can’t encode {source.GetType().Name}");
            }
        }
    }
}
