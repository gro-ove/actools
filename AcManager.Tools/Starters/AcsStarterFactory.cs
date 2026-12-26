using System;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcTools.Processes;
using FirstFloor.ModernUI.Helpers;
using JetBrains.Annotations;

namespace AcManager.Tools.Starters {
    public static class AcsStarterFactory {
        [NotNull]
        private static IAcsStarter CreateFromSettings() {
#if LINUX
            // On Linux, AC always runs through Proton; Windows starter types don’t apply.
            return new AcTools.Platform.ProtonStarter();
#else
            var type = SettingsHolder.Drive.SelectedStarterType;

            if (type == SettingsHolder.DriveSettings.OfficialStarterType) {
                return new OfficialStarter();
            }

            if (type == SettingsHolder.DriveSettings.UiModuleStarterType) {
                if (SettingsHolder.Drive.StarterFallbackIfNotAvailable && !ModuleStarter.IsAvailable()) {
                    return new OfficialStarter();
                }

                return new ModuleStarter();
            }

            if (type == SettingsHolder.DriveSettings.NaiveStarterType) {
                return new NaiveStarter();
            }

            if (type == SettingsHolder.DriveSettings.SseStarterType) {
                return new SseStarter();
            }

            if (type == SettingsHolder.DriveSettings.SidePassageStarterType) {
                return new SidePassageStarter();
            }

            if (type == SettingsHolder.DriveSettings.SteamStarterType) {
                return new SteamStarter();
            }

            if (type == SettingsHolder.DriveSettings.AppIdStarterType) {
                return new AppIdStarter();
            }

            if (type == SettingsHolder.DriveSettings.DeveloperStarterType) {
                return new DeveloperStarter();
            }

            if (type == SettingsHolder.DriveSettings.TrickyStarterType) {
                return new TrickyStarter(AcRootDirectory.Instance.Value) {
                    Use32BitVersion = SettingsHolder.Drive.Use32BitVersion
                };
            }

            throw new ArgumentOutOfRangeException(nameof(SettingsHolder.Drive.SelectedStarterType));
#endif
        }

        private static void SetPlatform([NotNull] this IAcsStarter starter) {
            if (starter is IAcsPlatformSpecificStarter p) {
                p.Use32BitVersion = SettingsHolder.Drive.Use32BitVersion;
            }
        }

        [NotNull]
        private static IAcsStarter CreateFallback() {
#if LINUX
            return new AcTools.Platform.ProtonStarter();
#else
            return new TrickyStarter(AcRootDirectory.Instance.Value) {
                Use32BitVersion = SettingsHolder.Drive.Use32BitVersion
            };
#endif
        }

        [NotNull]
        public static IAcsStarter Create() {
            return PrepareCreated(CreateFromSettings());
        }

        [NotNull]
        public static IAcsStarter PrepareCreated([NotNull] IAcsStarter starter) {
            starter.SetPlatform();

            if (SettingsHolder.Drive.RunSteamIfNeeded) {
                starter.RunSteamIfNeeded = true;
            }

            Logging.Debug($"Starter created: {starter.GetType().Name}");

            if (starter is IAcsPrepareableStarter preparable && !preparable.TryToPrepare()) {
                Logging.Warning("Can’t prepare, using fallback starter instead.");
                starter = CreateFallback();
                starter.SetPlatform();
            }

            return starter;
        }
    }
}
