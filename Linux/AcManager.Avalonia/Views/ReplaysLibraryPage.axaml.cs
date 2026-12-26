using Avalonia.Controls;

namespace AcManager.Avalonia.Views {
    public partial class ReplaysLibraryPage : UserControl {
        public ReplaysLibraryPage() {
            InitializeComponent();
            // CM’s batch actions for several selected items (Ctrl/Shift-click).
            DataContextChanged += (s, e) => {
                if (DataContext is ViewModels.ReplaysLibraryViewModel vm) {
                    BatchHost.Content = new Controls.BatchBar(List, vm.BatchActions, vm.Wrap);
                    Controls.BatchBar.ScrollSelectionIntoView(List);
                    Controls.BatchBar.AddItemMenu(List);
                    // Moves the selected replay to a folder (use a sandbox prefix, ACTOOLS_COMPAT_DATA).
                    var folderTest = System.Environment.GetEnvironmentVariable("ACTOOLS_REPLAY_FOLDER_TEST");
                    if (folderTest != null) global::Avalonia.Threading.DispatcherTimer.RunOnce(() => {
                        vm.NewCategory = folderTest;
                        if (vm.RenameCommand.CanExecute()) vm.RenameCommand.Execute();
                    }, System.TimeSpan.FromSeconds(2));
                }
            };
        }
    }
}
