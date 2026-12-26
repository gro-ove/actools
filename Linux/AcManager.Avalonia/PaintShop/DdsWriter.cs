using System;
using System.IO;
using System.Numerics;
using AcTools.Render.Utils;
using ImageMagick;

namespace AcManager.Avalonia.PaintShop {
    /// <summary>
    /// Saves paint shop textures as DDS in the format a rule asks for, as CM’s DdsEncoder (NVIDIA Texture Tools) does:
    /// automatic formats pick uncompressed for up to 512×512 and DXT otherwise, all with mipmaps; HDR is saved as 32-bit
    /// floats, as CM saves its HDR render targets. DXT is compressed by Magick.NET, the rest is written here.
    /// </summary>
    public static class DdsWriter {
        public static void Save(string filename, PsImage image, PreferredDdsFormat format) {
            File.WriteAllBytes(filename, Encode(image, format));
        }

        public static byte[] Encode(PsImage image, PreferredDdsFormat format) {
            switch (format) {
                case PreferredDdsFormat.Auto:
                    return image.Width <= 512 && image.Height <= 512 ? Encode(image, PreferredDdsFormat.NoCompression)
                            : Encode(image, PreferredDdsFormat.DXT1);
                case PreferredDdsFormat.AutoTransparency:
                    return image.Width <= 512 && image.Height <= 512 ? Encode(image, PreferredDdsFormat.NoCompressionTransparency)
                            : Encode(image, PreferredDdsFormat.DXT5);
                case PreferredDdsFormat.DXT1:
                case PreferredDdsFormat.DXT5:
                    return EncodeDxt(image, format == PreferredDdsFormat.DXT5);
                case PreferredDdsFormat.HDR:
                case PreferredDdsFormat.AutoHDR:
                    return EncodeHdr(image);
                default:
                    return EncodeUncompressed(image, format);
            }
        }

        private static byte[] EncodeDxt(PsImage image, bool alpha) {
            // NVTT rounds to multiples of four for block compression.
            var w = Math.Max(4, (image.Width + 2) / 4 * 4);
            var h = Math.Max(4, (image.Height + 2) / 4 * 4);
            using (var magick = image.Resized(w, h).ToMagick(false)) {
                magick.Settings.SetDefine(MagickFormat.Dds, "compression", alpha ? "dxt5" : "dxt1");
                magick.Settings.SetDefine(MagickFormat.Dds, "mipmaps", (GetMipCount(w, h) - 1).ToString()); // levels below the first
                if (!alpha) magick.HasAlpha = false;
                return magick.ToByteArray(MagickFormat.Dds);
            }
        }

        private static int GetMipCount(int w, int h) {
            var count = 1;
            while (w > 1 || h > 1) {
                w = Math.Max(1, w / 2);
                h = Math.Max(1, h / 2);
                count++;
            }
            return count;
        }

        private static PsImage HalfSize(PsImage s) {
            var w = Math.Max(1, s.Width / 2);
            var h = Math.Max(1, s.Height / 2);
            var r = new PsImage(w, h);
            for (var y = 0; y < h; y++) {
                for (var x = 0; x < w; x++) {
                    var x0 = Math.Min(x * 2, s.Width - 1);
                    var y0 = Math.Min(y * 2, s.Height - 1);
                    var x1 = Math.Min(x0 + 1, s.Width - 1);
                    var y1 = Math.Min(y0 + 1, s.Height - 1);
                    r[x, y] = (s[x0, y0] + s[x1, y0] + s[x0, y1] + s[x1, y1]) / 4f;
                }
            }
            return r;
        }

        private const uint DdsdCaps = 0x1, DdsdHeight = 0x2, DdsdWidth = 0x4, DdsdPitch = 0x8, DdsdPixelFormat = 0x1000, DdsdMipMapCount = 0x20000;
        private const uint DdpfAlphaPixels = 0x1, DdpfFourCc = 0x4, DdpfRgb = 0x40, DdpfLuminance = 0x20000;
        private const uint CapsComplex = 0x8, CapsTexture = 0x1000, CapsMipMap = 0x400000;

        private static void WriteHeader(BinaryWriter w, int width, int height, int mips, uint pitch, uint pfFlags, uint fourCc, uint bits,
                uint r, uint g, uint b, uint a) {
            w.Write(0x20534444u); // “DDS ”
            w.Write(124u);
            w.Write(DdsdCaps | DdsdHeight | DdsdWidth | DdsdPitch | DdsdPixelFormat | (mips > 1 ? DdsdMipMapCount : 0));
            w.Write((uint)height);
            w.Write((uint)width);
            w.Write(pitch);
            w.Write(0u);
            w.Write((uint)mips);
            for (var i = 0; i < 11; i++) w.Write(0u);
            w.Write(32u);
            w.Write(pfFlags);
            w.Write(fourCc);
            w.Write(bits);
            w.Write(r);
            w.Write(g);
            w.Write(b);
            w.Write(a);
            w.Write(CapsTexture | (mips > 1 ? CapsComplex | CapsMipMap : 0));
            for (var i = 0; i < 4; i++) w.Write(0u);
        }

        private static byte B(float v) => (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));
        private static int N(float v, int max) => v <= 0f ? 0 : v >= 1f ? max : (int)(v * max + 0.5f);

        private static byte[] EncodeUncompressed(PsImage image, PreferredDdsFormat format) {
            uint flags, bits, r, g, b, a;
            switch (format) {
                case PreferredDdsFormat.NoCompression:
                    (flags, bits, r, g, b, a) = (DdpfRgb, 32, 0xff0000, 0xff00, 0xff, 0);
                    break;
                case PreferredDdsFormat.Luminance:
                    (flags, bits, r, g, b, a) = (DdpfLuminance, 8, 0xff, 0, 0, 0);
                    break;
                case PreferredDdsFormat.LuminanceTransparency:
                    (flags, bits, r, g, b, a) = (DdpfLuminance | DdpfAlphaPixels, 16, 0xff, 0, 0, 0xff00);
                    break;
                case PreferredDdsFormat.RGB565:
                    (flags, bits, r, g, b, a) = (DdpfRgb, 16, 0xf800, 0x7e0, 0x1f, 0);
                    break;
                case PreferredDdsFormat.RGBA4444:
                    (flags, bits, r, g, b, a) = (DdpfRgb | DdpfAlphaPixels, 16, 0xf00, 0xf0, 0xf, 0xf000);
                    break;
                default:
                    (flags, bits, r, g, b, a) = (DdpfRgb | DdpfAlphaPixels, 32, 0xff0000, 0xff00, 0xff, 0xff000000);
                    format = PreferredDdsFormat.NoCompressionTransparency;
                    break;
            }

            var mips = GetMipCount(image.Width, image.Height);
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream)) {
                WriteHeader(w, image.Width, image.Height, mips, (uint)(image.Width * bits / 8), flags, 0, bits, r, g, b, a);
                var level = image;
                for (var m = 0; m < mips; m++) {
                    for (var y = 0; y < level.Height; y++) {
                        for (var x = 0; x < level.Width; x++) {
                            var c = level[x, y];
                            switch (format) {
                                case PreferredDdsFormat.NoCompression:
                                    w.Write(B(c.Z));
                                    w.Write(B(c.Y));
                                    w.Write(B(c.X));
                                    w.Write((byte)255);
                                    break;
                                case PreferredDdsFormat.Luminance:
                                    w.Write(B(Luminance(c)));
                                    break;
                                case PreferredDdsFormat.LuminanceTransparency:
                                    w.Write(B(Luminance(c)));
                                    w.Write(B(c.W));
                                    break;
                                case PreferredDdsFormat.RGB565:
                                    w.Write((ushort)((N(c.X, 31) << 11) | (N(c.Y, 63) << 5) | N(c.Z, 31)));
                                    break;
                                case PreferredDdsFormat.RGBA4444:
                                    w.Write((ushort)((N(c.W, 15) << 12) | (N(c.X, 15) << 8) | (N(c.Y, 15) << 4) | N(c.Z, 15)));
                                    break;
                                default:
                                    w.Write(B(c.Z));
                                    w.Write(B(c.Y));
                                    w.Write(B(c.X));
                                    w.Write(B(c.W));
                                    break;
                            }
                        }
                    }
                    if (m < mips - 1) level = HalfSize(level);
                }
                w.Flush();
                return stream.ToArray();
            }
        }

        private static float Luminance(Vector4 c) => Math.Clamp(c.X * 0.299f + c.Y * 0.587f + c.Z * 0.114f, 0f, 1f);

        private static byte[] EncodeHdr(PsImage image) {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream)) {
                WriteHeader(w, image.Width, image.Height, 1, (uint)(image.Width * 16), DdpfFourCc, 0x30315844u /* “DX10” */, 0, 0, 0, 0, 0);
                w.Write(2u); // DXGI_FORMAT_R32G32B32A32_FLOAT
                w.Write(3u); // D3D10_RESOURCE_DIMENSION_TEXTURE2D
                w.Write(0u);
                w.Write(1u);
                w.Write(0u);
                foreach (var v in image.Data) w.Write(v);
                w.Flush();
                return stream.ToArray();
            }
        }
    }
}
