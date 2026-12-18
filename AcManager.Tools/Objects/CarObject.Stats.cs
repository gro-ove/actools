using System;
using System.Windows;
using AcManager.Tools.Profile;
using FirstFloor.ModernUI.Commands;
using FirstFloor.ModernUI.Dialogs;

namespace AcManager.Tools.Objects {
    public sealed partial class CarObject {
        private double? _totalDrivenDistance;

        /// <summary>
        /// Meters!
        /// </summary>
        public double TotalDrivenDistance => _totalDrivenDistance ?? (_totalDrivenDistance = PlayerStatsManager.Instance.GetDistanceDrivenByCar(Id)).Value;

        public double TotalDrivenDistanceKm => TotalDrivenDistance / 1e3;

        public void RaiseTotalDrivenDistanceChanged() {
            _totalDrivenDistance = null;
            OnPropertyChanged(nameof(TotalDrivenDistance));
            OnPropertyChanged(nameof(TotalDrivenDistanceKm));
        }

        private double? _maxSpeedAchieved;

        public double MaxSpeedAchieved => _maxSpeedAchieved ?? (_maxSpeedAchieved = PlayerStatsManager.Instance.GetMaxSpeedByCar(Id)).Value;

        public void RaiseMaxSpeedAchievedChanged() {
            _maxSpeedAchieved = null;
            OnPropertyChanged(nameof(MaxSpeedAchieved));
        }

        private DateTime? _lastUsedAt;

        public DateTime LastUsedAt => _lastUsedAt ?? (_lastUsedAt = PlayerStatsManager.Instance.GetLastUsedCar(Id)).Value;

        public bool LastUsedSet => LastUsedAt.Year > 1971;

        public void RaiseLastUsedChanged() {
            _lastUsedAt = null;
            OnPropertyChanged(nameof(LastUsedAt));
            OnPropertyChanged(nameof(LastUsedSet));
        }

        private AsyncCommand _clearStatsCommand;

        public AsyncCommand ClearStatsCommand => _clearStatsCommand ?? (_clearStatsCommand = new AsyncCommand(async () => {
            if (MessageDialog.Show(ToolsStrings.Code_be18063c, ToolsStrings.Code_d7dc66cd, MessageDialogButton.YesNo)
                    != MessageBoxResult.Yes) return;
            using (WaitingDialog.Create(ToolsStrings.Code_73c5ef3d)) {
                await PlayerStatsManager.Instance.RemoveCarAsync(Id);
                RaiseTotalDrivenDistanceChanged();
                RaiseMaxSpeedAchievedChanged();
                RaiseLastUsedChanged();
            }
        }));
    }
}