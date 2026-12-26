using System;
using System.ComponentModel;
using AcManager.Tools.AcObjectsNew;
using AcManager.Tools.Miscellaneous;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// A content update from CM’s CUP registries for the car or track in DataContext: version and author, Install,
    /// Ignore, and Report (tells the registry an update is broken, as CM’s “Report” does). Hidden without an update.
    /// </summary>
    public sealed class CupUpdateBar : Border {
        private ICupSupportedObject _object;

        public CupUpdateBar() {
            Margin = new Thickness(0, 6, 0, 0);
            HorizontalAlignment = HorizontalAlignment.Left;
            IsVisible = false;
            DataContextChanged += (s, e) => {
                if (_object is INotifyPropertyChanged old) old.PropertyChanged -= OnPropertyChanged;
                _object = DataContext as ICupSupportedObject;
                if (_object is INotifyPropertyChanged now) now.PropertyChanged += OnPropertyChanged;
                Fill();
            };
        }

        private void OnPropertyChanged(object sender, PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(ICupSupportedObject.IsCupUpdateAvailable)) Dispatcher.UIThread.Post(Fill);
        }

        private void Fill() {
            var obj = _object;
            var info = obj?.IsCupUpdateAvailable == true ? obj.CupUpdateInformation : null;
            IsVisible = info != null;
            if (info == null || !(obj is AcObjectNew ac)) {
                Child = null;
                return;
            }

            var text = new TextBlock {
                Text = string.IsNullOrEmpty(info.Version) ? "Update available" : $"v{info.Version} available",
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0)
            };
            ToolTip.SetTip(text, (string.IsNullOrEmpty(info.Author) ? "" : "By " + info.Author + ". ")
                    + (info.IsToUpdateManually ? "Download it from the author’s page." : "Installing goes through the install page, where you confirm it."));
            Platform.Appearance.Bind(text, TextBlock.ForegroundProperty, "SystemAccentColor");

            var install = new Button { Content = info.IsToUpdateManually ? "Open page" : "Install update", Classes = { "accent" } };
            install.Click += async (s, e) => {
                install.IsEnabled = false;
                try {
                    if (await CupClient.Instance.InstallUpdateAsync(obj.CupContentType, ac.Id)) Views.MainWindow.Instance?.ShowInstall();
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t install the update", ex);
                } finally {
                    install.IsEnabled = true;
                }
            };
            var ignore = new Button { Content = "Ignore" };
            ToolTip.SetTip(ignore, "Don’t show this update again");
            ignore.Click += (s, e) => {
                CupClient.Instance.IgnoreUpdate(obj.CupContentType, ac.Id);
                Fill();
            };
            var report = new Button { Content = "Report" };
            ToolTip.SetTip(report, "Tell the registry this update is broken");
            report.Click += async (s, e) => {
                report.IsEnabled = false;
                try {
                    var done = await CupClient.Instance.ReportUpdateAsync(obj.CupContentType, ac.Id);
                    report.Content = done ? "Reported" : "Report";
                    report.IsEnabled = !done;
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t report the update", ex);
                    report.IsEnabled = true;
                }
            };

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto") };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { install, ignore, report } };
            Grid.SetColumn(buttons, 1);
            grid.Children.Add(text);
            grid.Children.Add(buttons);
            Child = grid;
        }
    }
}
