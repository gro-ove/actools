using System;
using System.Diagnostics;
using System.IO;
using AcTools.Platform;
using AcTools.Utils;
using JetBrains.Annotations;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s Custom Showroom (its own DirectX car viewer, “Custom Showroom.exe”), built from this repository for Windows
    /// by packaging/build-showroom.sh and run in AC’s Proton prefix, where DXVK turns DirectX into Vulkan. It needs
    /// .NET Framework 4.8 in that prefix (GE-Proton’s fix for AC installs it; otherwise protontricks 244210 dotnet48).
    /// </summary>
    public static class CustomShowroom {
        private const string ExeName = "Custom Showroom.exe";

        [CanBeNull]
        public static string FindExecutable() => WindowsTools.Find("CustomShowroom", ExeName, "ACTOOLS_CUSTOM_SHOWROOM");

        public static bool HasNetFramework() => WindowsTools.HasNetFramework();

        /// <summary>Null when it can start; otherwise what’s missing, for the user.</summary>
        [CanBeNull]
        public static string WhyUnavailable() => WindowsTools.WhyUnavailable(FindExecutable(), "Custom Showroom");

        /// <summary>Opens the car in Custom Showroom (doesn’t wait for it). Returns the started process.</summary>
        public static Process Start([NotNull] string carDirectory) {
            var why = WhyUnavailable();
            if (why != null) throw new InvalidOperationException(why);
            var kn5 = AcPaths.GetMainCarFilename(carDirectory, false)
                    ?? throw new InvalidOperationException("This car has no model (.kn5) to show.");
            var env = ProtonEnvironment.Instance;
            var info = new ProtonStarter(env).CreateStartInfo(FindExecutable());
            info.ArgumentList.Add(env.ToWindowsPath(kn5));
            // Its own folder, so its settings and logs stay next to it and AC’s folder isn’t touched.
            info.WorkingDirectory = Path.GetDirectoryName(FindExecutable());
            return Process.Start(info);
        }
    }
}
