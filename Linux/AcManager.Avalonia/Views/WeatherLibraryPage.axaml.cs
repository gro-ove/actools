using Avalonia.Controls;

namespace AcManager.Avalonia.Views {
    public partial class WeatherLibraryPage : UserControl {
        public WeatherLibraryPage() {
            InitializeComponent();
            // CM’s batch actions for several selected items (Ctrl/Shift-click).
            DataContextChanged += (s, e) => {
                if (DataContext is ViewModels.WeatherLibraryViewModel vm) {
                    BatchHost.Content = new Controls.BatchBar(List, vm.BatchActions, vm.Wrap);
                    Controls.BatchBar.ScrollSelectionIntoView(List);
                    Controls.BatchBar.AddItemMenu(List);
                }
            };
        }
    }
}
