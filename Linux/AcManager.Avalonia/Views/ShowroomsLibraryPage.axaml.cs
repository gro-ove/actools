using Avalonia.Controls;

namespace AcManager.Avalonia.Views {
    public partial class ShowroomsLibraryPage : UserControl {
        public ShowroomsLibraryPage() {
            InitializeComponent();
            // CM’s batch actions for several selected items (Ctrl/Shift-click).
            DataContextChanged += (s, e) => {
                if (DataContext is ViewModels.ShowroomsLibraryViewModel vm) {
                    BatchHost.Content = new Controls.BatchBar(List, vm.BatchActions, vm.Wrap);
                    Controls.BatchBar.ScrollSelectionIntoView(List);
                    Controls.BatchBar.AddItemMenu(List);
                }
            };
        }
    }
}
