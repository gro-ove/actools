// #define AC_OLD_DB

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using AcManager.Tools.GameProperties;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.SemiGui;
using AcTools.LapTimes;
using AcTools.Processes;
using AcTools.Utils;
using AcTools.Utils.Helpers;
using FirstFloor.ModernUI;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;
using FirstFloor.ModernUI.Serialization;
using FirstFloor.ModernUI.Windows;
using FirstFloor.ModernUI.Windows.Controls;
using FirstFloor.ModernUI.Windows.Converters;
using JetBrains.Annotations;

namespace AcManager.Tools.Profile {
    public class LapTimesManager : NotifyPropertyChanged, IAcIdsProvider {
        public static readonly string CmSourceId = @"Content Manager";
        public static readonly string SidekickSourceId = "Sidekick";
        public static readonly string AcNewSourceId = "AC New";

#if AC_OLD_DB
        public static readonly string AcOldSourceId = "AC Old Database";
#endif

        public static readonly string RaceEssentialsSourceId = "Race Essentials";
        public static readonly string Ov1InfoSourceId = "OV1Info";

        private static LapTimesManager _instance;

        public static LapTimesManager Instance => _instance ?? (_instance = new LapTimesManager());

        private readonly LapTimesSource[] _sources;

        public ICollection<LapTimesSource> Sources => _sources;

        public IEnumerable<LapTimesSource> EnabledSources => _sources.Where(x => x.IsEnabled);

        private static string GetSidekickDirectory(){
            return Path.Combine(AcPaths.GetPythonAppsDirectory(AcRootDirectory.Instance.RequireValue), "Sidekick");
        }

        private static string GetRaceEssentialsDirectory(){
            return Path.Combine(AcPaths.GetPythonAppsDirectory(AcRootDirectory.Instance.RequireValue), "RaceEssentials");
        }

        private LapTimesManager() {
            _sources = new[] {
                new LapTimesSource(CmSourceId,
                        ToolsStrings.Code_f3f6e7b9, ToolsStrings.Code_4029c1a6,
                        "Settings.LapTimesSettings.SourceCm", true, true,
                        null, null),
                new LapTimesSource(AcNewSourceId,
                        ToolsStrings.Code_a361b5d7, ToolsStrings.Code_6fe69918,
                        "Settings.LapTimesSettings.SourceAcNew", true, true,
                        () => new AcLapTimesNewReader(AcPaths.GetDocumentsDirectory(), this), () => TracksManager.Instance.EnsureLoadedAsync()),
#if AC_OLD_DB
                new LapTimesSource(AcOldSourceId,
                        ToolsStrings.Code_c572560c, ToolsStrings.Code_d31dd16c,
                        "Settings.LapTimesSettings.SourceAcDb", false, false,
                        () => new AcLapTimesReader(FileUtils.GetDocumentsDirectory()), null),
#endif
                new LapTimesSource(SidekickSourceId,
                        ToolsStrings.Code_db9f9ded, ToolsStrings.Code_a9a6b062,
                        "Settings.LapTimesSettings.SourceSidekick", true, false,
                        () => new SidekickLapTimesReader(GetSidekickDirectory(), this), () => TracksManager.Instance.EnsureLoadedAsync()) {
                            DetailsUrl = "http://www.racedepartment.com/downloads/sidekick.11007/",
                            ExtraTools = { CreateSidekickFixTool(GetSidekickDirectory) }
                        },
                new LapTimesSource(RaceEssentialsSourceId,
                        ToolsStrings.Code_f74cd59a, ToolsStrings.Code_1b8b67ae,
                        "Settings.LapTimesSettings.SourceRaceEssentials", true, false,
                        () => new SidekickLapTimesReader(GetRaceEssentialsDirectory(), this), () => TracksManager.Instance.EnsureLoadedAsync()) {
                            DetailsUrl = "http://www.racedepartment.com/downloads/sidekick.11007/",
                            ExtraTools = { CreateSidekickFixTool(GetRaceEssentialsDirectory) }
                        },
                new LapTimesSource(Ov1InfoSourceId,
                        ToolsStrings.Code_e9bd2893,
                        ToolsStrings.Code_1147a5ac,
                        "Settings.LapTimesSettings.SourceOv1Info", false, false,
                        () => new Ov1InfoLapTimesReader(
                                Path.Combine(AcPaths.GetPythonAppsDirectory(AcRootDirectory.Instance.RequireValue), "OV1Info"),
                                this), () => TracksManager.Instance.EnsureLoadedAsync()),
            };

            Entries = new BetterObservableCollection<LapTimeEntry>();
        }

        private static LapTimesExtraTool CreateSidekickFixTool(Func<string> appDirectoryCallback) {
            return new LapTimesExtraTool(ToolsStrings.Code_a983c9f9,
                    ToolsStrings.Code_734002af,
                    new AsyncCommand(async () => {
                        try {
                            var fixedCount = 0;
                            using (var waiting = WaitingDialog.Create(ToolsStrings.Code_527ffcdb)) {
                                var directory = Path.Combine(appDirectoryCallback(), "personal_best");
                                if (Directory.Exists(directory)) {
                                    var files = await Task.Run(() => new DirectoryInfo(directory).GetFiles("*_pb.ini"));
                                    for (var i = 0; i < files.Length; i++) {
                                        var file = files[i];
                                        if (file.Length != 11) continue;

                                        var bytes = File.ReadAllBytes(file.FullName);
                                        if (bytes.Length != 11 || bytes[0] != 0x80 || bytes[1] != 3 || bytes[2] != (byte)'L') continue;

                                        waiting.Report(file.Name, i, files.Length);

                                        var value = BitConverter.ToInt64(bytes, 3);
                                        using (var writer = new BinaryWriter(File.Create(file.FullName))) {
                                            writer.Write(new byte[] { 0x80, 3, (byte)'L' });
                                            writer.Write(Encoding.ASCII.GetBytes(value.As<string>()));
                                            writer.Write((byte)'\n');
                                            writer.Write((byte)'.');
                                        }

                                        fixedCount++;
                                        await Task.Yield();
                                    }
                                }
                            }

                            Toast.Show(ToolsStrings.Code_b19119f9,
                                    fixedCount > 0 ? PluralizingConverter.PluralizeExt(fixedCount, "{0} error") + " fixed" : ToolsStrings.Code_6ea59846);
                        } catch (Exception e) {
                            NonfatalError.Notify(ToolsStrings.Code_08d6b6ba, e);
                        }
                    }));
        }

        public void SetListener() {
            GameWrapper.Ended += OnRaceFinished;
        }

        public event EventHandler LapTimesChanged;

        private void OnRaceFinished(object sender, GameEndedArgs e) {
            RaiseEntriesChanged();

            var basic = e.StartProperties.BasicProperties;

            var carId = basic?.CarId;
            var trackId = basic?.TrackId;

            if (trackId != null && basic.TrackConfigurationId != null) {
                trackId = $@"{trackId}/{basic.TrackConfigurationId}";
            }

            TimeSpan? time;

            if (e.Result?.GetExtraByType<Game.ResultExtraDrag>() != null) {
                if (CarsManager.Instance.GetById(carId ?? "")?.UseCustomData == true
                        && e.StartProperties.GetAdditional<CarCustomDataHelper>() != null) {
                    Logging.Warning("Race finished, but custom data was enabled");
                    return;
                }

                time = e.Result.Sessions?.Where(x => x.Type == Game.SessionType.Drag)
                        .SelectMany(x => x.BestLaps?.Where(y => y.CarNumber == 0) ?? new Game.ResultBestLap[0])
                        .MinEntryOrDefault(x => x.Time)?.Time;
            } else if (SettingsHolder.Drive.WatchForSharedMemory) {
                var last = PlayerStatsManager.Instance.Last;
                if (last == null) {
                    Logging.Warning("Race finished, but PlayerStatsManager.Instance.Last is missing");
                    return;
                }

                if (last.IsSpoiled) {
                    Logging.Warning("Race finished, but PlayerStatsManager.Instance.Last is spoiled: " + last.SpoiledReason);
                    return;
                }

                if (carId == null) {
                    carId = last.CarId;
                }

                if (trackId == null) {
                    trackId = last.TrackId;
                }

                var sharedTime = last.BestLap;
                if (!sharedTime.HasValue) {
                    Logging.Warning("No laptime has been set");
                    return;
                }

                time = sharedTime.Value;
            } else {
                var bestLap = e.Result?.GetExtraByType<Game.ResultExtraBestLap>();
                time = carId == null || trackId == null || bestLap == null ||
                        bestLap.IsCancelled ? (TimeSpan?)null : bestLap.Time;
            }

            if (time.HasValue && carId != null && trackId != null) {
                AddEntry(carId, trackId, DateTime.Now, time.Value).Ignore();
            } else {
                Logging.Warning($"Can’t save new lap time: time={time}, car={carId}, track={trackId}");
            }
        }

        [CanBeNull]
        private LapTimeEntry Get(string carId, string trackId) {
            trackId = trackId.Replace('/', '-');
            return Entries.FirstOrDefault(x => string.Equals(x.CarId, carId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.TrackAcId, trackId, StringComparison.OrdinalIgnoreCase));
        }

        public async Task AddEntry(string carId, string trackId, DateTime date, TimeSpan time) {
            await EnabledSources.Where(x => x.AutoAddEntries).Select(x => x.AddEntryAsync(new LapTimeEntry(x.DisplayName, carId, trackId, date, time)))
                                .WhenAll(2);
            RaiseEntriesChanged();
        }

        public BetterObservableCollection<LapTimeEntry> Entries { get; }

        private static void KeepBetterOnes([NotNull] List<LapTimeEntry> result, [NotNull] IEnumerable<LapTimeEntry> additional) {
            foreach (var entry in additional) {
                var existingIndex = result.FindIndex(x => x.Same(entry));
                if (existingIndex != -1) {
                    var existing = result[existingIndex];
                    if (existing.LapTime > entry.LapTime) {
                        result.RemoveAt(existingIndex);
                    } else {
                        continue;
                    }
                }

                result.Add(entry);
            }
        }

        private class LapTimeEntryComparer : IComparer<LapTimeEntry> {
            public int Compare(LapTimeEntry x, LapTimeEntry y) {
                if (x == null) return y == null ? 0 : 1;
                if (y == null) return -1;
                return -x.EntryDate.CompareTo(y.EntryDate);
            }
        }

        private static readonly LapTimeEntryComparer Comparer = new LapTimeEntryComparer();

        private async Task<List<LapTimeEntry>> GetList() {
            var list = new List<LapTimeEntry>();
            foreach (var source in EnabledSources) {
                KeepBetterOnes(list, await source.GetEntriesAsync().ConfigureAwait(false));
            }
            list.Sort(Comparer);
            return list;
        }

        private long _previousChecksum;

        private async Task UpdateAsyncInner() {
            try {
                await Task.Delay(50);

                var s = Stopwatch.StartNew();
                if (Entries.ReplaceIfDifferBy(await GetList())) {
                    LapTimesChanged?.Invoke(this, EventArgs.Empty);
                }

                Logging.Write($"{s.Elapsed.TotalMilliseconds:F2} ms");
            } finally {
                _updateTask = null;
            }
        }

        private Task _updateTask;

        public Task UpdateAsync() {
            if (_updateTask != null) {
                return _updateTask;
            }

            var checksum = EnabledSources.Aggregate(0L, (current, source) => (current * 397) ^ source.ChangeId);
            if (checksum == _previousChecksum) {
                return Task.Delay(0);
            }

            _previousChecksum = checksum;
            return _updateTask = UpdateAsyncInner();
        }

        public void ClearCache() {
            foreach (var source in EnabledSources) {
                source.ClearCache();
            }
        }

        IReadOnlyList<string> IAcIdsProvider.GetCarIds() {
            return CarsManager.Instance.WrappersList.Select(x => x.Id).ToList();
        }

        IReadOnlyList<Tuple<string, string>> IAcIdsProvider.GetTrackIds() {
            return TracksManager.Instance.Loaded
                                .SelectMany(x => x.MultiLayouts?.Select(y => new Tuple<string, string>(x.Id, y.LayoutId)) ??
                                        new[] { new Tuple<string, string>(x.Id, null) })
                                .ToList();
        }

        public async Task RemoveEntryAsync(LapTimeEntry entry) {
            if (EnabledSources.Any(x => x.ReadOnly)) {
                NonfatalError.Notify(ToolsStrings.Code_bc4667b3,
                        string.Format(ToolsStrings.Code_2f846988, EnabledSources.Where(x => x.ReadOnly).Select(x => x.DisplayName).JoinToReadableString()), solutions: new[] {
                            new NonfatalErrorSolution(ToolsStrings.Code_4580cde7, token => {
                                foreach (var source in EnabledSources) {
                                    source.IsEnabled = false;
                                }

                                RaiseEntriesChanged();
                                return Task.Delay(0);
                            }),
                        });
                return;
            }

            var car = CarsManager.Instance.GetById(entry.CarId)?.DisplayName ?? entry.CarId;
            var track = TracksManager.Instance.GetLayoutByKunosId(entry.TrackId)?.LayoutName ?? entry.TrackId;
            if (ModernDialog.ShowMessage(string.Format(ToolsStrings.Code_2c426a04, car, track), ToolsStrings.Code_4ee06cdf,
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;

            try {
                using (WaitingDialog.Create(ToolsStrings.Code_c7ac551e)) {
                    var changed = false;

                    foreach (var source in EnabledSources) {
                        changed |= await source.RemoveAsync(entry.CarId, entry.TrackId);
                    }

                    if (changed) {
                        Logging.Debug("Removed");
                        RaiseEntriesChanged();
                    }
                }
            } catch (Exception e) {
                NonfatalError.Notify(ToolsStrings.Code_03c5f7ee, e);
            }
        }

        private bool _raisingEntriesChanged;

        public async void RaiseEntriesChanged() {
            if (_raisingEntriesChanged) return;
            try {
                _raisingEntriesChanged = true;
                await Task.Delay(50);
                await UpdateAsync();
            } finally {
                _raisingEntriesChanged = false;
            }
        }
    }
}