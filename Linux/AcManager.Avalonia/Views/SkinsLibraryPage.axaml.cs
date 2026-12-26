using Avalonia.Controls;

namespace AcManager.Avalonia.Views {
    public partial class SkinsLibraryPage : UserControl {
        public SkinsLibraryPage() {
            InitializeComponent();
            DataContextChanged += (s, e) => {
                if (!(DataContext is ViewModels.SkinsLibraryViewModel vm) || BatchHost.Content != null) return;
                // Ctrl/Shift-click selects several skins; CM’s skin batch actions work on the selected car’s skins.
                BatchHost.Content = new Controls.BatchBar(List, ViewModels.LinuxSkinBatchActions.All,
                        item => item is AcManager.Tools.Objects.CarSkinObject skin ? vm.Car?.SkinsManager.GetWrapperById(skin.Id) : null);
                Controls.BatchBar.AddItemMenu(List);
            };
        }

        private void OnLiveryClick(object sender, global::Avalonia.Interactivity.RoutedEventArgs e) => ShowLiveryEditor();

        private void OnPaintShopClick(object sender, global::Avalonia.Interactivity.RoutedEventArgs e) => ShowPaintShop();

        internal Controls.PaintShopEditor ShowPaintShop() {
            if (!(DataContext is ViewModels.SkinsLibraryViewModel vm) || vm.Selected == null || vm.Cars.Selected == null) return null;
            var editor = new Controls.PaintShopEditor(vm.Cars.Selected, vm.Selected, () => MainWindow.Instance?.ShowEditor(null));
            MainWindow.Instance?.ShowEditor(editor);
            return editor;
        }

        internal Controls.LiveryIconEditor ShowLiveryEditor() {
            if (!(DataContext is ViewModels.SkinsLibraryViewModel vm) || vm.Selected == null) return null;
            var editor = new Controls.LiveryIconEditor(vm.Selected, () => MainWindow.Instance?.ShowEditor(null));
            MainWindow.Instance?.ShowEditor(editor);
            return editor;
        }
    }
}