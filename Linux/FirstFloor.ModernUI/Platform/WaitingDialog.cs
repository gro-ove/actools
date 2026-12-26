using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using FirstFloor.ModernUI.Presentation;
using FirstFloor.ModernUI.Windows;
using JetBrains.Annotations;

namespace FirstFloor.ModernUI.Dialogs {
    /// <summary>
    /// Linux version of WaitingDialog (Dialogs/WaitingDialog.xaml.cs) with the same API. It holds the state (message,
    /// progress, cancellation) and asks the UI host to show it once it has been running for <see cref="FirstAppearDelay"/>.
    /// </summary>
    public class WaitingDialog : IInvokingNotifyPropertyChanged, IProgress<string>, IProgress<double?>, IProgress<Tuple<string, double?>>,
            IProgress<AsyncProgressEntry>, IDisposable, IProgress<double> {
        public static int BlockAttachmentCounter { get; set; }

        [NotNull]
        public static WaitingDialog Create(string reportValue) {
            var result = new WaitingDialog();
            result.Report(reportValue);
            return result;
        }

        public WaitingDialog(string title = null, string reportValue = null) {
            _title = title;
            if (reportValue != null) Report(reportValue);
        }

        private string _title;

        public string Title {
            get => _title;
            set => Apply(value, ref _title);
        }

        private string _message;

        public string Message {
            get => _message;
            set => Apply(value, ref _message);
        }

        private string _secondaryMessage;

        public string SecondaryMessage {
            get => _secondaryMessage;
            set => Apply(value, ref _secondaryMessage);
        }

        private string _details;

        public string Details {
            get => _details;
            private set => Apply(value, ref _details);
        }

        private bool _multiline;

        public bool Multiline {
            get => _multiline;
            private set => Apply(value, ref _multiline);
        }

        public void SetMultiline(bool multiline) => Multiline = multiline;
        public void SetDetails([CanBeNull] IEnumerable<string> details) => Details = details == null ? null : string.Join(Environment.NewLine, details);
        public void SetDetails([CanBeNull] params string[] details) => SetDetails((IEnumerable<string>)details);

        private string _imageFilename;

        public string ImageFilename {
            get => _imageFilename;
            private set => Apply(value, ref _imageFilename);
        }

        public void SetImage(string imageFilename) => ImageFilename = imageFilename;

        private bool _showProgressBar;

        public bool ShowProgressBar {
            get => _showProgressBar;
            set => Apply(value, ref _showProgressBar);
        }

        private double? _progress;

        public double? Progress {
            get => _progress;
            set => Apply(value, ref _progress);
        }

        private double? _secondaryProgress;

        public double? SecondaryProgress {
            get => _secondaryProgress;
            set => Apply(value, ref _secondaryProgress);
        }

        private bool _progressIndetermitate;

        public bool ProgressIndetermitate {
            get => _progressIndetermitate;
            set => Apply(value, ref _progressIndetermitate);
        }

        private bool _secondaryProgressIndetermitate;

        public bool SecondaryProgressIndetermitate {
            get => _secondaryProgressIndetermitate;
            set => Apply(value, ref _secondaryProgressIndetermitate);
        }

        private bool _isSecondary;

        public bool IsSecondaryVisible {
            get => _isSecondary;
            private set => Apply(value, ref _isSecondary);
        }

        public void SetSecondary(bool value) => IsSecondaryVisible = value;

        private string _cancellationText = UiStrings.Cancel;

        public string CancellationText {
            get => _cancellationText;
            set => Apply(value, ref _cancellationText);
        }

        private CancellationTokenSource _cancellationTokenSource;

        /// <summary>Accessing it makes the dialog cancellable.</summary>
        public CancellationToken CancellationToken {
            get {
                if (_cancellationTokenSource == null) {
                    _cancellationTokenSource = new CancellationTokenSource();
                    OnPropertyChanged(nameof(IsCancellable));
                }
                return _cancellationTokenSource.Token;
            }
        }

        public bool IsCancellable => _cancellationTokenSource != null;

        public bool IsCancelled => _cancellationTokenSource?.IsCancellationRequested == true;

        /// <summary>Called by the UI when the user cancels.</summary>
        public void Cancel() {
            if (_cancellationTokenSource == null || _cancellationTokenSource.IsCancellationRequested) return;
            _cancellationTokenSource.Cancel();
            OnPropertyChanged(nameof(IsCancelled));
        }

        public TimeSpan FirstAppearDelay { get; set; } = TimeSpan.FromMilliseconds(500);

        #region Showing
        private bool _showScheduled, _shown, _disposed;
        private TaskbarHolder _taskbarProgress;

        private void EnsureShown() {
            if (_showScheduled || _disposed) return;
            _showScheduled = true;
            Task.Delay(FirstAppearDelay).ContinueWith(_ => ActionExtension.InvokeInMainThreadAsync(() => {
                if (_disposed || _shown) return;
                _shown = true;
                UiHost.Current.ShowWaiting(this);
            }));
        }

        private void EnsureClosed() {
            if (_shown) {
                _shown = false;
                UiHost.Current.HideWaiting(this);
            }
            _showScheduled = false;
            if (_taskbarProgress != null) {
                _taskbarProgress.Dispose();
                _taskbarProgress = null;
            }
        }

        public void Dispose() {
            if (_disposed) return;
            _disposed = true;
            ActionExtension.InvokeInMainThreadAsync(EnsureClosed);
        }
        #endregion

        #region Reporting
        private void SetProgress(double value) {
            Progress = value;
            ProgressIndetermitate = Equals(value, 0d);
            ShowProgressBar = true;

            if (_taskbarProgress == null) {
                _taskbarProgress = TaskbarService.Create($"Waiting: {Title}", 1000d);
            }
            _taskbarProgress.Set(ProgressIndetermitate ? TaskbarState.Indeterminate : TaskbarState.Normal, ProgressIndetermitate ? 0.5 : value);
        }

        private void SetSecondaryProgress(double value) {
            SecondaryProgress = value;
            SecondaryProgressIndetermitate = Equals(value, 0d);
        }

        private static double Fraction(int n, int total) {
            var v = (double)n / total + 0.000001;
            return v < 0d ? 0d : v > 1d ? 1d : v;
        }

        public void Report(string value) {
            if (Message == value) return;
            ActionExtension.InvokeInMainThreadAsync(() => {
                if (value != null) {
                    EnsureShown();
                    Message = value;
                } else {
                    EnsureClosed();
                }
            });
        }

        public void Report(double? value) {
            if (_progress == value) return;
            ActionExtension.InvokeInMainThreadAsync(() => {
                if (value.HasValue) {
                    EnsureShown();
                    SetProgress(value.Value);
                } else {
                    EnsureClosed();
                }
            });
        }

        public void Report() => Report(0d);

        public void Report(double value) {
            if (_progress == value) return;
            ActionExtension.InvokeInMainThreadAsync(() => {
                EnsureShown();
                SetProgress(value);
            });
        }

        public void Report(int n, int total) => Report(Fraction(n, total));

        public void Report(AsyncProgressEntry value) => Report(Tuple.Create(value.Message, value.Progress));

        public void Report(Tuple<string, double?> value) {
            ActionExtension.InvokeInMainThreadAsync(() => {
                if (value.Item1 != null) {
                    EnsureShown();
                    Message = value.Item1;
                    SetProgress(value.Item2 ?? 0d);
                } else {
                    EnsureClosed();
                }
            });
        }

        public void ReportSecondary(string value) {
            ActionExtension.InvokeInMainThreadAsync(() => {
                SecondaryMessage = value;
                IsSecondaryVisible = value != null;
            });
        }

        public void ReportSecondary(double? value) {
            ActionExtension.InvokeInMainThreadAsync(() => {
                if (value.HasValue) SetSecondaryProgress(value.Value);
                else SecondaryProgress = null;
            });
        }

        public void ReportSecondary() => ReportSecondary(0d);

        public void ReportSecondary(double value) => ActionExtension.InvokeInMainThreadAsync(() => SetSecondaryProgress(value));

        public void ReportSecondary(int n, int total) => ReportSecondary(Fraction(n, total));

        public void ReportSecondary(AsyncProgressEntry value) => ReportSecondary(Tuple.Create(value.Message, value.Progress));

        public void ReportSecondary(Tuple<string, double?> value) {
            ActionExtension.InvokeInMainThreadAsync(() => {
                SecondaryMessage = value.Item1;
                IsSecondaryVisible = value.Item1 != null;
                if (value.Item2.HasValue) SetSecondaryProgress(value.Item2.Value);
            });
        }
        #endregion

        #region Property changes
        public event PropertyChangedEventHandler PropertyChanged;

        public void OnPropertyChanged([CallerMemberName] string propertyName = null) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void Apply<T>(T value, ref T field, [CallerMemberName] string propertyName = null) {
            if (EqualityComparer<T>.Default.Equals(value, field)) return;
            field = value;
            OnPropertyChanged(propertyName);
        }
        #endregion
    }
}
