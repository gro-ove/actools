using System;
using System.Threading;
using AcManager.Avalonia.Views;
using AcManager.Tools.Helpers.AcLog;
using AcManager.Tools.Managers;
using AcManager.Tools.SemiGui;
using AcTools.Processes;
using AcTools.Utils.Helpers;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s race UI (GameWrapper calls it while AC starts, runs and finishes): progress in an overlay over the main
    /// window, then a window with the results. On Windows this is GameDialog.
    /// </summary>
    public class AvaloniaGameUi : IGameUi {
        public class Factory : IAnyFactory<IGameUi> {
            public IGameUi Create() => new AvaloniaGameUi();
        }

        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private Game.StartProperties _properties;
        private GameMode _mode;
        private string _message;

        public CancellationToken CancellationToken => _cancellation.Token;

        private static void OnUi(Action action) {
            if (Dispatcher.UIThread.CheckAccess()) action();
            else Dispatcher.UIThread.Post(action);
        }

        public void Show(Game.StartProperties properties, GameMode mode) {
            _properties = properties;
            _mode = mode;
            var title = mode == GameMode.Replay ? "Replay" : mode == GameMode.Benchmark ? "Benchmark" : DescribeMode(properties);
            var details = DescribeSetup(properties);
            OnUi(() => MainWindow.Instance?.ShowRace(title, details, Cancel));
            OnProgress("Preparing…");
        }

        private void Cancel() {
            if (!_cancellation.IsCancellationRequested) _cancellation.Cancel();
        }

        public void OnProgress(string message, AsyncProgressEntry? subProgress = null, Action subCancellationCallback = null) {
            _message = message;
            OnUi(() => MainWindow.Instance?.UpdateRace(message, subProgress, subCancellationCallback));
        }

        public void OnProgress(Game.ProgressState progress) {
            switch (progress) {
                case Game.ProgressState.Preparing:
                    OnProgress("Preparing…");
                    break;
                case Game.ProgressState.Launching:
                    OnProgress("Starting Assetto Corsa through Proton…");
                    break;
                case Game.ProgressState.Waiting:
                    _message = _mode == GameMode.Race
                            ? "Assetto Corsa is running. The results appear here when you leave the game."
                            : "Assetto Corsa is running.";
                    OnUi(() => MainWindow.Instance?.UpdateRace(_message, null, null, "Close the game"));
                    break;
                case Game.ProgressState.Finishing:
                    OnProgress("Reading the results…");
                    break;
            }
        }

        public void OnResult(Game.Result result, ReplayHelper replayHelper) {
            var cancelled = _cancellation.IsCancellationRequested;
            var properties = _properties;
            var mode = _mode;
            OnUi(() => {
                MainWindow.Instance?.HideRace();
                if (mode != GameMode.Race || cancelled && result == null) return;
                if (result == null && replayHelper?.IsAvailable != true) {
                    var whatsGoingOn = properties?.GetAdditional<WhatsGoingOn>();
                    MainWindow.Instance?.Notify("No results",
                            whatsGoingOn?.GetDescription() ?? "The game closed before a session started.",
                            global::Avalonia.Controls.Notifications.NotificationType.Warning);
                    return;
                }
                RaceResultWindow.Show(properties, result, replayHelper);
            });
        }

        public void OnError(Exception exception) {
            OnUi(() => {
                MainWindow.Instance?.HideRace();
                if (exception is UserCancelledException || exception.IsCancelled()) return;
                NonfatalError.Notify("Can’t start the race", exception);
            });
        }

        public string GetCurrentMessage() => _message;

        public void Dispose() {
            OnUi(() => MainWindow.Instance?.HideRace());
            _cancellation.Dispose();
        }

        internal static string DescribeMode(Game.StartProperties properties) {
            switch (properties?.ModeProperties) {
                case Game.WeekendProperties _: return "Weekend";
                case Game.TrackdayProperties _: return "Track day";
                case Game.RaceProperties _: return "Race";
                case Game.HotlapProperties _: return "Hotlap";
                case Game.TimeAttackProperties _: return "Time attack";
                case Game.DriftProperties _: return "Drift";
                case Game.DragProperties _: return "Drag race";
                case Game.OnlineProperties _: return "Online";
                default: return "Practice";
            }
        }

        internal static string DescribeSetup(Game.StartProperties properties) {
            var basic = properties?.BasicProperties;
            if (basic == null) return null;
            var car = basic.CarId == null ? null : CarsManager.Instance.GetById(basic.CarId)?.DisplayName ?? basic.CarId;
            var trackId = string.IsNullOrEmpty(basic.TrackConfigurationId) ? basic.TrackId : basic.TrackId + "/" + basic.TrackConfigurationId;
            var track = trackId == null ? null : TracksManager.Instance.GetLayoutById(trackId)?.LayoutName ?? trackId;
            return car == null ? track : track == null ? car : $"{car} at {track}";
        }
    }
}
