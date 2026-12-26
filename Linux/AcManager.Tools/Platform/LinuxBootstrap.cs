using System;
using System.Globalization;
using System.IO;
using AcManager.Internal;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Miscellaneous;
using AcTools;
using AcTools.AcdFile;
using AcTools.Platform;
using AcTools.Utils;
using FirstFloor.ModernUI;
using FirstFloor.ModernUI.Helpers;
using JetBrains.Annotations;
using Newtonsoft.Json;

namespace AcManager.Tools.Platform {
    /// <summary>
    /// The start-up sequence of the Windows app (AcManager/App.xaml.cs) that the content managers need, for the Linux
    /// app and the command-line tool.
    /// </summary>
    public static class LinuxBootstrap {
        /// <summary>~/.local/share/AcTools Content Manager (like %LOCALAPPDATA%\AcTools Content Manager on Windows).</summary>
        public static string DefaultDataDirectory {
            get {
                var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                if (string.IsNullOrEmpty(dataHome)) {
                    dataHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
                }
                return Path.Combine(dataHome, "AcTools Content Manager");
            }
        }

        public static string DataDirectory { get; private set; }
        public static string LogFilename { get; private set; }

        /// <param name="dataDirectory">Where settings, caches and logs go.</param>
        /// <param name="persistent">False keeps settings and caches in memory only.</param>
        /// <summary>CM’s Discord app (its rich presence images and invitations), from AcManager.Internal.</summary>
        public static string GetDiscordClientId() => InternalUtils.GetDiscordClientId();

        public static void Initialize([NotNull] string dataDirectory, bool persistent) {
            // Legacy code pages (437 for zip file names, 1251…): built into .NET Framework, a separate provider on .NET.
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            DataDirectory = dataDirectory;
            Directory.CreateDirectory(dataDirectory);

            FilesStorage.Initialize(dataDirectory);
            var now = DateTime.Now;
            LogFilename = FilesStorage.Instance.GetFilename("Logs",
                    $"Main Log_{now.Year % 100:D2}{now.Month:D2}{now.Day:D2}_{now.Hour:D2}{now.Minute:D2}{now.Second:D2}.log");
            Logging.Initialize(LogFilename, false);
            Logging.Write($"Linux build, .NET {Environment.Version}, {Environment.OSVersion}");

            Storage.TemporaryBackupsDirectory = FilesStorage.Instance.GetTemporaryDirectory("Storages Backups");
            if (persistent) {
                ValuesStorage.Initialize(FilesStorage.Instance.GetFilename("Values.data"), InternalUtils.GetValuesStorageEncryptionKey());
                CacheStorage.Initialize(FilesStorage.Instance.GetFilename("Cache.data"));
                AuthenticationStorage.Initialize(FilesStorage.Instance.GetFilename("Authentication.data"));
            } else {
                ValuesStorage.Initialize();
                CacheStorage.Initialize();
                AuthenticationStorage.Initialize();
            }
            NonfatalError.Initialize();
            AcManager.Tools.Managers.Presets.PresetsManager.Initialize(FilesStorage.Instance.GetDirectory("Presets")); // CM’s saved presets.

            Acd.Factory = new AcTools.AcdEncryption.AcdFactory(); // Decrypts cars’ data.acd.
            Lazier.SyncAction = ActionExtension.InvokeInMainThreadAsync;
            JsonConvert.DefaultSettings = () => new JsonSerializerSettings {
                Formatting = Formatting.None,
                NullValueHandling = NullValueHandling.Ignore,
                DefaultValueHandling = DefaultValueHandling.Include,
                Culture = CultureInfo.InvariantCulture
            };
            AcToolsLogging.Logger = (s, m, p, l) => Logging.Write($"{s} (AcTools)", m, p, l);
            AcToolsLogging.NonFatalErrorHandler = (s, c, e, b) => {
                if (b) NonfatalError.NotifyBackground(s, c, e);
                else NonfatalError.Notify(s, c, e);
            };

            // Installers report every new file; Windows CM queues them for NTFS compression, nothing to do on Linux.
            AcManager.Tools.ContentInstallation.NewFilesReporter.NewFileCreated += (sender, filename) => { };
            LimitedSpace.Initialize(); // Remembers selected skins and layouts.
            // Game controllers through evdev, reported the way AC sees them under Proton.
            SlimDX.DirectInput.DirectInput.Provider = new EvdevJoystickProvider();
            DataProvider.Initialize();
            // CM’s data pack (countries, driver names, Kunos content lists…): checked a moment after start-up and
            // every few days, downloaded from CM’s server into Data/. Only for the app, not for throwaway CLI runs.
            if (persistent) DataUpdater.Initialize();
            SteamIdHelper.Initialize();

            // Proton’s copy of AC is used unless the user picked another folder.
            // ACTOOLS_AC_ROOT, when set, wins over the saved choice for this run only (handy for testing against a copy
            // of AC): AcRootDirectory saves the folder it starts with, so the saved choice is put back afterwards.
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT"))) {
                AcRootDirectory.Initialize(ValuesStorage.Get<string>(AcRootDirectory.Key) ?? ProtonEnvironment.Instance.AcRoot);
            } else {
                var saved = ValuesStorage.Get<string>(AcRootDirectory.Key);
                AcRootDirectory.Initialize(ProtonEnvironment.Instance.AcRoot);
                if (saved != null) ValuesStorage.Set(AcRootDirectory.Key, saved);
                else ValuesStorage.Remove(AcRootDirectory.Key);
            }
            CupClient.Initialize();
            Superintendent.Initialize();
        }
    }
}
