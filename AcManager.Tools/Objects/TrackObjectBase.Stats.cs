using System;
using System.IO;
using System.Windows;
using AcManager.Tools.Profile;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Dialogs;

namespace AcManager.Tools.Objects {
    public abstract partial class TrackObjectBase {
        private double? _totalDrivenDistance;

        public double TotalDrivenDistance => _totalDrivenDistance ?? (_totalDrivenDistance = PlayerStatsManager.Instance.GetDistanceDrivenAtTrack(IdWithLayout)).Value;
        public double TotalDrivenDistanceKm => TotalDrivenDistance / 1e3;

        public void RaiseTotalDrivenDistanceChanged() {
            OnPropertyChanged(nameof(TotalDrivenDistance));
            OnPropertyChanged(nameof(TotalDrivenDistanceKm));
        }

        private DateTime? _lastUsedAt;

        public DateTime LastUsedAt => _lastUsedAt ?? (_lastUsedAt = PlayerStatsManager.Instance.GetLastUsedTrack(Id)).Value;

        public bool LastUsedSet => LastUsedAt.Year > 1971;

        public void RaiseLastUsedChanged() {
            _lastUsedAt = null;
            OnPropertyChanged(nameof(LastUsedAt));
            OnPropertyChanged(nameof(LastUsedSet));
        }

        private AsyncCommand _clearStatsCommand;

        public AsyncCommand ClearStatsCommand => _clearStatsCommand ?? (_clearStatsCommand = new AsyncCommand(async () => {
            if (MessageDialog.Show(ToolsStrings.Code_4764bb04, ToolsStrings.Code_d7dc66cd, MessageDialogButton.YesNo)
                    != MessageBoxResult.Yes) return;
            using (WaitingDialog.Create(ToolsStrings.Code_73c5ef3d)) {
                await PlayerStatsManager.Instance.RemoveTrackLayoutAsync(IdWithLayout);
                RaiseTotalDrivenDistanceChanged();
                RaiseLastUsedChanged();
            }
        }));

        private AsyncCommand _clearStatsAllCommand;

        public AsyncCommand ClearStatsAllCommand => _clearStatsAllCommand ?? (_clearStatsAllCommand = new AsyncCommand(async () => {
            if (MessageDialog.Show(ToolsStrings.Code_baa4d524, ToolsStrings.Code_d7dc66cd, MessageDialogButton.YesNo)
                    != MessageBoxResult.Yes) return;
            using (WaitingDialog.Create(ToolsStrings.Code_73c5ef3d)) {
                await PlayerStatsManager.Instance.RemoveTrackAsync(Id);
                RaiseTotalDrivenDistanceChanged();
                RaiseLastUsedChanged();
            }
        }));

        private bool? _isTrafficPlannerReady;

        public bool IsTrafficPlannerReady => _isTrafficPlannerReady ?? (_isTrafficPlannerReady = File.Exists(Path.Combine(DataDirectory, "traffic.json"))).Value;
    }
}
