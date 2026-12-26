using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI.Helpers;
using JetBrains.Annotations;

namespace AcManager.Tools.Helpers {
    public static class WindowsHelper {
        public const string RestartArg = "--restart";

        [Localizable(false), ContractAnnotation("=> halt")]
        public static void RestartCurrentApplication() {
            try {
                ProcessExtension.Start(MainExecutingFile.Location,
                        Environment.GetCommandLineArgs().Skip(1).ApartFrom(RestartArg)
                                   .Where(x => !x.StartsWith("acmanager:", StringComparison.OrdinalIgnoreCase)).Prepend(RestartArg));

                var app = Application.Current;
                if (app == null) {
                    Environment.Exit(0);
                } else {
                    app.Shutdown();
                }
            } catch (Exception e) {
                Logging.Warning(e);
            }
        }

        [Localizable(false)]
        public static void ViewDirectory([NotNull] string directory) {
#if LINUX
            XdgOpen(FileUtils.NormalizePath(directory));
#else
            ProcessExtension.Start(@"explorer", new [] { FileUtils.NormalizePath(directory) });
#endif
        }

#if LINUX
        private static void XdgOpen(string target) {
            try {
                Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { target }, UseShellExecute = false });
            } catch (Exception e) {
                NonfatalError.Notify("Can’t open", target, e);
            }
        }
#endif

        [Localizable(false)]
        public static void ViewFile([NotNull] string filename) {
#if LINUX
            // Ask the file manager to open the folder with the file selected (Dolphin, Nautilus, Nemo… support it).
            try {
                var uri = new Uri(Path.GetFullPath(filename)).AbsoluteUri;
                using (var p = Process.Start(new ProcessStartInfo("dbus-send") {
                    ArgumentList = { "--session", "--print-reply", "--dest=org.freedesktop.FileManager1", "/org/freedesktop/FileManager1",
                            "org.freedesktop.FileManager1.ShowItems", $"array:string:{uri}", "string:" },
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
                })) {
                    if (p != null && p.WaitForExit(3000) && p.ExitCode == 0) return;
                }
            } catch (Exception) {
                // No D-Bus file manager
            }
            XdgOpen(Path.GetDirectoryName(filename) ?? filename);
#else
            Process.Start(new ProcessStartInfo {
                FileName = "explorer",
                WorkingDirectory = Path.GetDirectoryName(filename) ?? "",
                Arguments = "/select,\"" + Path.GetFileName(filename) + "\""
            });
#endif
        }

        [Localizable(false)]
        public static void ViewInBrowser([CanBeNull] string url) {
            if (string.IsNullOrWhiteSpace(url)) return;

            url = url.IsWebUrl() ? url : $"http://{url}";
            try {
#if LINUX
                Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { url }, UseShellExecute = false });
#else
                Process.Start(url);
#endif
            } catch (Exception) {
                NonfatalError.Notify("Can’t open link", $"App tried to open: “{url}”");
            }
        }

        [Localizable(false)]
        public static void ViewInBrowser([CanBeNull] Uri url) {
            ViewInBrowser(url?.AbsoluteUri);
        }

        [Localizable(false)]
        public static void OpenFile([NotNull] string filename) {
            Process.Start(filename);
        }

#if !LINUX
        [NotNull]
        public static IEnumerable<string> GetInputFiles(this DragEventArgs e) {
            return e.Data.GetInputFiles();
        }
#endif

        [NotNull]
        public static IEnumerable<string> GetInputFiles(this IDataObject data) {
            return data.GetData(DataFormats.FileDrop) as string[] ??
                    (data.GetData(DataFormats.UnicodeText) as string)?.Split('\n')
                                                                        .Select(x => x.Trim())
                                                                        .Select(x => x.Length > 1 && x.StartsWith(@"""") && x.EndsWith(@"""")
                                                                                ? x.Substring(1, x.Length - 2) : x) ?? new string[0];
        }
    }
}
