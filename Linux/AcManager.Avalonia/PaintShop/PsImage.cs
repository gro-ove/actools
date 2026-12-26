using System;
using System.Numerics;
using System.Threading.Tasks;
using ImageMagick;

namespace AcManager.Avalonia.PaintShop {
    /// <summary>
    /// A texture for the paint shop’s CPU renderer: RGBA floats (0–1 for ordinary textures, any value for HDR), as the
    /// render targets of CM’s DirectX renderer hold them. Sampling follows the shader’s samplers.
    /// </summary>
    public sealed class PsImage {
        public readonly int Width, Height;
        public readonly float[] Data;

        public PsImage(int width, int height) {
            Width = Math.Max(width, 1);
            Height = Math.Max(height, 1);
            Data = new float[Width * Height * 4];
        }

        public static PsImage Filled(int width, int height, Vector4 color) {
            var r = new PsImage(width, height);
            for (var i = 0; i < r.Data.Length; i += 4) {
                r.Data[i] = color.X;
                r.Data[i + 1] = color.Y;
                r.Data[i + 2] = color.Z;
                r.Data[i + 3] = color.W;
            }
            return r;
        }

        public Vector4 this[int x, int y] {
            get {
                var i = (y * Width + x) * 4;
                return new Vector4(Data[i], Data[i + 1], Data[i + 2], Data[i + 3]);
            }
            set {
                var i = (y * Width + x) * 4;
                Data[i] = value.X;
                Data[i + 1] = value.Y;
                Data[i + 2] = value.Z;
                Data[i + 3] = value.W;
            }
        }

        /// <summary>Linear filtering with clamped coordinates (the shader’s samLinear).</summary>
        public Vector4 Sample(float u, float v) {
            var fx = u * Width - 0.5f;
            var fy = v * Height - 0.5f;
            var x0 = (int)MathF.Floor(fx);
            var y0 = (int)MathF.Floor(fy);
            var tx = fx - x0;
            var ty = fy - y0;
            int Cx(int x) => x < 0 ? 0 : x >= Width ? Width - 1 : x;
            int Cy(int y) => y < 0 ? 0 : y >= Height ? Height - 1 : y;
            var a = this[Cx(x0), Cy(y0)];
            var b = this[Cx(x0 + 1), Cy(y0)];
            var c = this[Cx(x0), Cy(y0 + 1)];
            var d = this[Cx(x0 + 1), Cy(y0 + 1)];
            return Vector4.Lerp(Vector4.Lerp(a, b, tx), Vector4.Lerp(c, d, tx), ty);
        }

        /// <summary>Linear filtering with a border colour outside of 0–1 (the shader’s samPiece).</summary>
        public Vector4 SampleBorder(float u, float v, Vector4 border) {
            var fx = u * Width - 0.5f;
            var fy = v * Height - 0.5f;
            var x0 = (int)MathF.Floor(fx);
            var y0 = (int)MathF.Floor(fy);
            var tx = fx - x0;
            var ty = fy - y0;
            Vector4 P(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? border : this[x, y];
            return Vector4.Lerp(Vector4.Lerp(P(x0, y0), P(x0 + 1, y0), tx), Vector4.Lerp(P(x0, y0 + 1), P(x0 + 1, y0 + 1), tx), ty);
        }

        /// <summary>Calls the function for every pixel with its texture coordinates (pixel centres), in parallel.</summary>
        public static PsImage Render(int width, int height, Func<float, float, Vector4> pixel, bool saturate) {
            var r = new PsImage(width, height);
            Parallel.For(0, r.Height, y => {
                var v = (y + 0.5f) / r.Height;
                for (var x = 0; x < r.Width; x++) {
                    var value = pixel((x + 0.5f) / r.Width, v);
                    r[x, y] = saturate ? Vector4.Clamp(value, Vector4.Zero, Vector4.One) : value;
                }
            });
            return r;
        }

        public PsImage Resized(int width, int height) {
            if (width == Width && height == Height) return this;
            if (width >= Width && height >= Height) return Render(width, height, Sample, false);
            // Downsampling: an area average, like CM’s DownsampleHelper.
            using (var image = ToMagick(false)) {
                image.FilterType = FilterType.Box;
                image.Resize(new MagickGeometry((uint)width, (uint)height) { IgnoreAspectRatio = true });
                return FromMagick(image);
            }
        }

        public static PsImage FromMagick(IMagickImage<byte> image) {
            var r = new PsImage((int)image.Width, (int)image.Height);
            using (var pixels = image.GetPixels()) {
                var bytes = pixels.ToByteArray(PixelMapping.RGBA);
                if (bytes == null) return r;
                for (var i = 0; i < bytes.Length && i < r.Data.Length; i++) {
                    r.Data[i] = bytes[i] / 255f;
                }
            }
            return r;
        }

        public static PsImage FromBytes(byte[] data) {
            using (var image = new MagickImage(data)) {
                image.HasAlpha = true;
                return FromMagick(image);
            }
        }

        public static PsImage FromFile(string filename) {
            using (var image = new MagickImage(filename)) {
                image.HasAlpha = true;
                return FromMagick(image);
            }
        }

        public MagickImage ToMagick(bool premultiplyForPreview) {
            var bytes = new byte[Width * Height * 4];
            for (var i = 0; i < bytes.Length; i++) {
                var v = Data[i];
                bytes[i] = (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));
            }
            var image = new MagickImage(MagickColors.Transparent, (uint)Width, (uint)Height);
            image.HasAlpha = true;
            using (var pixels = image.GetPixels()) {
                pixels.SetBytePixels(bytes);
            }
            if (premultiplyForPreview) {
                image.HasAlpha = false;
            }
            return image;
        }

        public bool AnyOutOfRange() {
            foreach (var v in Data) {
                if (v < 0f || v > 1f) return true;
            }
            return false;
        }
    }

    /// <summary>The shader’s ChannelsParams: which channel goes where (−2 is zero, −1 is one), then add and multiply.</summary>
    public struct PsChannels {
        public Vector4 Map, Add, Multiply;

        public static readonly PsChannels Default = new PsChannels {
            Map = new Vector4(0, 1, 2, 3), Add = Vector4.Zero, Multiply = Vector4.One
        };

        private static float Pick(Vector4 value, float index) {
            if (index < 0f) return index + 2f;
            switch ((int)index) {
                case 0:
                    return value.X;
                case 1:
                    return value.Y;
                case 2:
                    return value.Z;
                default:
                    return value.W;
            }
        }

        public Vector4 Apply(Vector4 value) {
            return Add + new Vector4(Pick(value, Map.X), Pick(value, Map.Y), Pick(value, Map.Z), Pick(value, Map.W)) * Multiply;
        }
    }

    /// <summary>A prepared source (CM’s SourceReady): a texture with its channel parameters. Null sources read as zero.</summary>
    public sealed class PsSource {
        public readonly PsImage Image;
        public readonly PsChannels Channels;

        public PsSource(PsImage image, PsChannels channels) {
            Image = image;
            Channels = channels;
        }

        public int Width => Image.Width;
        public int Height => Image.Height;
        public long Area => (long)Image.Width * Image.Height;
    }

    public static class PsSourceExtension {
        /// <summary>The shader’s GetSource(): sample, then map channels. An unbound texture gives zeros.</summary>
        public static Vector4 Get(this PsSource source, float u, float v) {
            return source == null ? Vector4.Zero : source.Channels.Apply(source.Image.Sample(u, v));
        }
    }
}
