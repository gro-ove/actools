// Linux copy of AcTools.Render/Kn5SpecificForward/PaintShopFontSource.cs: the original reads family names through
// GDI+ font collections (System.Drawing.Text), which don’t exist here, so fontconfig’s fc-scan tells the name.

using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using JetBrains.Annotations;

namespace AcTools.Render.Kn5SpecificForward {
    public sealed class PaintShopFontSource {
        private PaintShopFontSource([NotNull] string familyName, [CanBeNull] string filename, [CanBeNull] byte[] data) {
            FamilyName = familyName;
            _filenameLazier = Lazier.Create(() => {
                if (filename != null) return filename;
                if (data == null) return null;
                return SaveTemporary(data);
            });
        }

        private static string SaveTemporary(byte[] data) {
            string f;
            using (var sha1 = SHA1.Create()) {
                f = Path.Combine(Path.GetTempPath(), "font-" + sha1.ComputeHash(data).ToHexString().ToLowerInvariant() + ".ttf");
            }
            if (!File.Exists(f)) {
                File.WriteAllBytes(f, data);
            }
            return f;
        }

        [NotNull]
        private static string GetFamilyName([NotNull] string filename) {
            try {
                using (var process = Process.Start(new ProcessStartInfo("fc-scan", $"--format \"%{{family[0]}}\" \"{filename}\"") {
                    RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
                })) {
                    var output = process?.StandardOutput.ReadToEnd().Trim();
                    process?.WaitForExit(5000);
                    if (!string.IsNullOrWhiteSpace(output)) return output;
                }
            } catch (Exception e) {
                AcToolsLogging.Write(e);
            }
            return Path.GetFileNameWithoutExtension(filename);
        }

        [NotNull]
        public static PaintShopFontSource CreateDefault() {
            return new PaintShopFontSource("Arial", null, null);
        }

        [NotNull]
        public static PaintShopFontSource FromFamilyName([NotNull] string familyName) {
            return new PaintShopFontSource(familyName, null, null);
        }

        [NotNull]
        public static PaintShopFontSource FromFilename([NotNull] string filename) {
            return new PaintShopFontSource(GetFamilyName(filename), filename, null);
        }

        [NotNull]
        public static PaintShopFontSource FromMemory([NotNull] byte[] data) {
            var filename = SaveTemporary(data);
            return new PaintShopFontSource(GetFamilyName(filename), null, data);
        }

        [NotNull]
        public string FamilyName { get; }

        private readonly Lazier<string> _filenameLazier;

        [CanBeNull]
        public string Filename => _filenameLazier.Value;
    }
}
