using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace AcTools.Platform {
    /// <summary>
    /// Linux versions of the file operations FileUtils does through shell32/kernel32 on Windows.
    /// </summary>
    public static class LinuxFileOperations {
        [DllImport("libc", SetLastError = true)]
        private static extern int link(string oldpath, string newpath);

        public static bool HardLink(string source, string destination) {
            return link(source, destination) == 0;
        }

        [DllImport("libc", SetLastError = true, EntryPoint = "stat")]
        private static extern int StatX64(string path, byte[] buffer);

        /// <summary>
        /// Device, inode and link count of a file (null if it can’t be read). Reads glibc’s struct stat directly on x86-64
        /// (st_dev, st_ino, st_nlink are the first three 64-bit fields), and asks coreutils’ stat elsewhere.
        /// </summary>
        public static Tuple<ulong, ulong, ulong> GetFileIdentity(string path) {
            try {
                if (RuntimeInformation.ProcessArchitecture == Architecture.X64) {
                    var buffer = new byte[256];
                    if (StatX64(path, buffer) != 0) return null;
                    return Tuple.Create(BitConverter.ToUInt64(buffer, 0), BitConverter.ToUInt64(buffer, 8), BitConverter.ToUInt64(buffer, 16));
                }

                var info = new ProcessStartInfo("stat", "-L -c \"%d %i %h\" -- \"" + path.Replace("\"", "\\\"") + "\"") {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var process = Process.Start(info)) {
                    var output = process?.StandardOutput.ReadToEnd().Trim().Split(' ');
                    process?.WaitForExit();
                    if (output == null || output.Length != 3) return null;
                    return Tuple.Create(ulong.Parse(output[0], CultureInfo.InvariantCulture), ulong.Parse(output[1], CultureInfo.InvariantCulture),
                            ulong.Parse(output[2], CultureInfo.InvariantCulture));
                }
            } catch (Exception e) {
                AcToolsLogging.Write(e);
                return null;
            }
        }

        /// <summary>
        /// Topmost folder above <paramref name="filename"/> on the same file system (what Windows calls the volume path).
        /// </summary>
        public static string GetMountPoint(string filename) {
            var current = Path.GetFullPath(filename);
            var device = GetFileIdentity(current)?.Item1;
            if (device == null) return Path.GetPathRoot(current) ?? "/";
            while (true) {
                var parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || GetFileIdentity(parent)?.Item1 != device) {
                    return current.EndsWith("/") ? current : current + "/";
                }
                current = parent;
            }
        }

        /// <summary>
        /// Paths of a file’s hard links. Linux can’t list them directly, so the folder two levels above the file is searched
        /// (enough for CM’s track skins, where links go between the skins’ folders). Links outside it are returned
        /// as <paramref name="mountPoint"/>, so callers still see that the file has other links.
        /// </summary>
        public static string[] GetFileSiblingHardLinks(string filename, string mountPoint) {
            var identity = GetFileIdentity(filename);
            if (identity == null) return new string[0];
            var full = Path.GetFullPath(filename);
            if (identity.Item3 <= 1) return new[] { full };

            var result = new System.Collections.Generic.List<string> { full };
            var scope = Path.GetDirectoryName(Path.GetDirectoryName(full));
            if (!string.IsNullOrEmpty(scope)) {
                try {
                    var size = new FileInfo(full).Length;
                    foreach (var candidate in Directory.EnumerateFiles(scope, "*", SearchOption.AllDirectories)) {
                        if (candidate == full || new FileInfo(candidate).Length != size) continue;
                        var other = GetFileIdentity(candidate);
                        if (other != null && other.Item1 == identity.Item1 && other.Item2 == identity.Item2) result.Add(candidate);
                    }
                } catch (Exception e) {
                    AcToolsLogging.Write(e);
                }
            }
            while ((ulong)result.Count < identity.Item3) result.Add(mountPoint);
            return result.ToArray();
        }

        /// <summary>
        /// Delete files or folders. With <paramref name="toTrash"/> they go to the desktop trash (the freedesktop.org
        /// Trash, which file managers show as the bin) the way Windows sends them to the Recycle Bin.
        /// </summary>
        public static bool Delete(string[] paths, bool toTrash) {
            if (paths.Length == 0) return false;
            try {
                if (toTrash) {
                    if (TryGioTrash(paths)) return true;
                    foreach (var path in paths) MoveToHomeTrash(path);
                } else {
                    foreach (var path in paths) {
                        if (Directory.Exists(path)) Directory.Delete(path, true);
                        else File.Delete(path);
                    }
                }
                return true;
            } catch (Exception e) {
                AcToolsLogging.Write(e);
                return false;
            }
        }

        /// <summary>gio knows about per-mount trash folders, so prefer it when it is installed.</summary>
        private static bool TryGioTrash(string[] paths) {
            try {
                var info = new ProcessStartInfo("gio") {
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                };
                info.ArgumentList.Add("trash");
                info.ArgumentList.Add("--");
                foreach (var path in paths) info.ArgumentList.Add(path);

                using var process = Process.Start(info);
                if (process == null) return false;
                process.WaitForExit(30000);
                return process.HasExited && process.ExitCode == 0 && paths.All(x => !File.Exists(x) && !Directory.Exists(x));
            } catch (Exception) {
                return false;
            }
        }

        /// <summary>Fallback without gio: the home trash, as described by the freedesktop.org Trash spec.</summary>
        private static void MoveToHomeTrash(string path) {
            var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(dataHome)) {
                dataHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            }

            var trash = Path.Combine(dataHome, "Trash");
            var files = Path.Combine(trash, "files");
            var info = Path.Combine(trash, "info");
            Directory.CreateDirectory(files);
            Directory.CreateDirectory(info);

            var fullPath = Path.GetFullPath(path).TrimEnd('/');
            var name = Path.GetFileName(fullPath);
            var target = name;
            for (var i = 2; File.Exists(Path.Combine(files, target)) || Directory.Exists(Path.Combine(files, target))
                    || File.Exists(Path.Combine(info, target + ".trashinfo")); i++) {
                target = $"{name}.{i}";
            }

            File.WriteAllText(Path.Combine(info, target + ".trashinfo"),
                    $"[Trash Info]\nPath={Uri.EscapeDataString(fullPath).Replace("%2F", "/")}\n"
                            + $"DeletionDate={DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\n");

            if (Directory.Exists(fullPath)) Directory.Move(fullPath, Path.Combine(files, target));
            else File.Move(fullPath, Path.Combine(files, target));
        }
    }
}
