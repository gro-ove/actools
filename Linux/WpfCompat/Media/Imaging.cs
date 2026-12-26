using System.IO;

namespace System.Windows {
    public struct Int32Rect {
        public Int32Rect(int x, int y, int width, int height) {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public static Int32Rect Empty => new Int32Rect();
        public bool IsEmpty => Width == 0 && Height == 0;
    }

    /// <summary>Linux stand-in for WPF’s Freezable: frozen objects are read-only and safe to share between threads.</summary>
    public abstract class Freezable {
        public bool IsFrozen { get; private set; }
        public bool CanFreeze => true;
        public void Freeze() => IsFrozen = true;
    }

    public enum VerticalAlignment {
        Top,
        Center,
        Bottom,
        Stretch
    }

    public enum HorizontalAlignment {
        Left,
        Center,
        Right,
        Stretch
    }

    public enum TextWrapping {
        WrapWithOverflow,
        NoWrap,
        Wrap
    }

    public struct FontWeight : IEquatable<FontWeight> {
        public FontWeight(int weight) {
            Weight = weight;
        }

        public int Weight { get; }
        public int ToOpenTypeWeight() => Weight;
        public static FontWeight FromOpenTypeWeight(int weight) => new FontWeight(weight);
        public bool Equals(FontWeight other) => Weight == other.Weight;
        public override bool Equals(object obj) => obj is FontWeight w && Equals(w);
        public override int GetHashCode() => Weight;
        public static bool operator ==(FontWeight a, FontWeight b) => a.Weight == b.Weight;
        public static bool operator !=(FontWeight a, FontWeight b) => a.Weight != b.Weight;
    }

    public static class FontWeights {
        public static FontWeight Thin => new FontWeight(100);
        public static FontWeight Light => new FontWeight(300);
        public static FontWeight Normal => new FontWeight(400);
        public static FontWeight Medium => new FontWeight(500);
        public static FontWeight SemiBold => new FontWeight(600);
        public static FontWeight Bold => new FontWeight(700);
        public static FontWeight Black => new FontWeight(900);
    }
}

namespace System.Windows.Media {
    /// <summary>
    /// Linux stand-in for WPF’s ImageSource. Non-visual code passes images around as these; the Linux UI turns them
    /// into real bitmaps when they are shown.
    /// </summary>
    public abstract class ImageSource : Freezable {
        public virtual double Width => 0d;
        public virtual double Height => 0d;
    }
}

namespace System.Windows.Media.Imaging {
    public abstract class BitmapSource : ImageSource {
        public abstract int PixelWidth { get; }
        public abstract int PixelHeight { get; }
        public double DpiX => 96d;
        public double DpiY => 96d;
        public override double Width => PixelWidth;
        public override double Height => PixelHeight;
    }

    /// <summary>
    /// An image kept in an encoded format every Linux UI backend can read (PNG, JPEG, BMP, GIF or WebP), plus its size.
    /// <see cref="DecodeWidth"/>/<see cref="DecodeHeight"/> say how large it was asked to be decoded, like WPF’s DecodePixelWidth.
    /// </summary>
    public sealed class EncodedBitmapSource : BitmapSource {
        public EncodedBitmapSource(byte[] data, int pixelWidth, int pixelHeight, int decodeWidth = -1, int decodeHeight = -1,
                string sourceFilename = null) {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            PixelWidth = pixelWidth;
            PixelHeight = pixelHeight;
            DecodeWidth = decodeWidth;
            DecodeHeight = decodeHeight;
            SourceFilename = sourceFilename;
            Freeze();
        }

        public byte[] Data { get; }
        public override int PixelWidth { get; }
        public override int PixelHeight { get; }
        public int DecodeWidth { get; }
        public int DecodeHeight { get; }
        public string SourceFilename { get; }

        public Stream OpenStream() => new MemoryStream(Data, false);
    }

    /// <summary>A part of another bitmap (used for font glyph previews).</summary>
    public sealed class CroppedBitmap : BitmapSource {
        public CroppedBitmap() { }

        public CroppedBitmap(BitmapSource source, Int32Rect sourceRect) {
            Source = source;
            SourceRect = sourceRect;
        }

        public BitmapSource Source { get; set; }
        public Int32Rect SourceRect { get; set; }
        public override int PixelWidth => SourceRect.IsEmpty ? Source?.PixelWidth ?? 0 : SourceRect.Width;
        public override int PixelHeight => SourceRect.IsEmpty ? Source?.PixelHeight ?? 0 : SourceRect.Height;
    }
}
