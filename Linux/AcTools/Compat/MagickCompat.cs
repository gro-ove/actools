// The Windows build uses Magick.NET 7.0.4 (2016). The Linux build uses a current Magick.NET, which renamed a few
// members and switched sizes from int to uint. These adapters keep the shared ImageUtils code unchanged.
using ImageMagick;

namespace AcTools.Utils {
    internal static class MagickCompat {
        public static void Resize(this IMagickImage<byte> image, int width, int height) {
            image.Resize((uint)width, (uint)height);
        }

        public static void Crop(this IMagickImage<byte> image, int width, int height, Gravity gravity) {
            image.Crop((uint)width, (uint)height, gravity);
        }

        public static void AddProfile(this IMagickImage<byte> image, IImageProfile profile) {
            image.SetProfile(profile);
        }

        extension(IMagickImage<byte> image) {
            public CompressionMethod CompressionMethod => image.Compression;
        }
    }
}
