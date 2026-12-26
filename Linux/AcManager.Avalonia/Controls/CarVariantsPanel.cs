using System;
using System.IO;
using System.Linq;
using AcManager.Avalonia.ViewModels;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// A car’s family, as CM shows it: the car it’s a variant of, and its own variants (cars with it as their parent),
    /// each with its upgrade icon. Clicking one selects it in the cars list. Uses the car as its DataContext.
    /// </summary>
    public sealed class CarVariantsPanel : StackPanel {
        public CarVariantsPanel() {
            Spacing = 4;
            DataContextChanged += (s, e) => Fill();
        }

        private void Fill() {
            Children.Clear();
            if (!(DataContext is CarObject car)) {
                IsVisible = false;
                return;
            }
            var parent = car.Parent;
            var family = parent == null ? car.Children.ToList() : parent.Children.Prepend(parent).ToList();
            IsVisible = family.Count > 0;
            if (!IsVisible) return;

            Children.Add(new TextBlock { Text = parent == null ? "Variants" : "Variant of " + parent.DisplayName, Classes = { "dim" }, FontSize = 12 });
            var wrap = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
            foreach (var other in family.OrderBy(x => x == parent ? 0 : 1).ThenBy(x => x.DisplayName)) {
                var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                var icon = Icon(other == parent ? other.BrandBadge : other.UpgradeIcon);
                if (icon != null) content.Children.Add(icon);
                content.Children.Add(new TextBlock { Text = other.DisplayName, VerticalAlignment = VerticalAlignment.Center });
                var button = new Button { Content = content, Padding = new Thickness(8, 3), IsEnabled = other != car };
                var target = other;
                button.Click += (s, e) => Select(target);
                wrap.Children.Add(button);
            }
            Children.Add(wrap);
        }

        private static Control Icon(string filename) {
            try {
                if (!File.Exists(filename)) return null;
                using (var stream = File.OpenRead(filename)) {
                    return new Image { Source = new Bitmap(stream), Width = 20, Height = 20 };
                }
            } catch (Exception) {
                return null;
            }
        }

        private void Select(CarObject car) {
            var vm = this.FindAncestorOfType<UserControl>()?.DataContext as CarsLibraryViewModel;
            if (vm == null) return;
            if (!vm.Items.Contains(car)) vm.Filter = "";
            vm.Selected = car;
        }
    }
}
