using System.Diagnostics;
using System.IO;

namespace System.Media {
    /// <summary>Plays WAV data through PipeWire/PulseAudio (paplay) or ALSA (aplay).</summary>
    public sealed class SoundPlayer : IDisposable {
        private readonly byte[] _data;

        public SoundPlayer(Stream stream) {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            _data = ms.ToArray();
        }

        public SoundPlayer(string soundLocation) {
            _data = File.ReadAllBytes(soundLocation);
        }

        public void Load() { }

        public void Play() => Threading.Tasks.Task.Run(PlaySync);

        public void PlaySync() {
            var file = Path.Combine(Path.GetTempPath(), $"actools-sound-{Guid.NewGuid():N}.wav");
            try {
                File.WriteAllBytes(file, _data);
                if (!LinuxSound.Run("paplay", file)) LinuxSound.Run("aplay", "-q", file);
            } finally {
                try {
                    File.Delete(file);
                } catch {
                    // ignored
                }
            }
        }

        public void Dispose() { }
    }

    public sealed class SystemSound {
        private readonly string _eventId;

        internal SystemSound(string eventId) {
            _eventId = eventId;
        }

        /// <summary>Plays the desktop theme’s sound (libcanberra), if available.</summary>
        public void Play() => Threading.Tasks.Task.Run(() => LinuxSound.Run("canberra-gtk-play", "-i", _eventId));
    }

    public static class SystemSounds {
        public static SystemSound Asterisk { get; } = new SystemSound("dialog-information");
        public static SystemSound Beep { get; } = new SystemSound("bell");
        public static SystemSound Exclamation { get; } = new SystemSound("dialog-warning");
        public static SystemSound Hand { get; } = new SystemSound("dialog-error");
        public static SystemSound Question { get; } = new SystemSound("dialog-question");
    }

    internal static class LinuxSound {
        public static bool Run(string program, params string[] args) {
            try {
                var info = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
                foreach (var arg in args) info.ArgumentList.Add(arg);
                using var process = Process.Start(info);
                if (process == null) return false;
                process.WaitForExit(30000);
                return process.ExitCode == 0;
            } catch {
                return false;
            }
        }
    }
}
