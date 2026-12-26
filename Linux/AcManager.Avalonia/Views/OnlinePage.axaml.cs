using System;
using AcManager.Avalonia.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    public partial class OnlinePage : UserControl {
        public OnlinePage() {
            InitializeComponent();
            // Adds a server by address (use a test data folder): ACTOOLS_ONLINE_ADD_TEST=<ip:port>.
            var addTest = Environment.GetEnvironmentVariable("ACTOOLS_ONLINE_ADD_TEST");
            if (!string.IsNullOrEmpty(addTest)) {
                global::Avalonia.Threading.DispatcherTimer.RunOnce(async () => {
                    if (DataContext is OnlineViewModel vm) Logging.Write("Add server test: " + await vm.AddServersAsync(addTest));
                }, TimeSpan.FromSeconds(3));
            }
        }

        private async void OnAddServerClick(object sender, RoutedEventArgs e) {
            if (!(DataContext is OnlineViewModel vm)) return;
            var address = await Prompt.ShowAsync("Server address (ip:port; several or a range like 192.168.1.2-20:8081, comma-separated):",
                    "Add server", "", "127.0.0.1:8081");
            if (string.IsNullOrWhiteSpace(address)) return;
            if (sender is Button button) button.IsEnabled = false;
            try {
                var message = await vm.AddServersAsync(address);
                if (message != null) FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(message, "Add server", System.Windows.MessageBoxButton.OK);
            } catch (Exception ex) {
                NonfatalError.Notify("Can’t add the server", ex);
            } finally {
                if (sender is Button b) b.IsEnabled = true;
            }
        }
    }
}
