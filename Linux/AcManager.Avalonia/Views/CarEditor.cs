using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AcManager.Tools.Data;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Editing a car’s ui_car.json the way CM’s car page does: names, brand, class, country, year, tags, description,
    /// specs, author, parent (variants), plus its brand badge (from CM’s badge library or a file) and upgrade icon
    /// (drawn from a label, as CM’s upgrade icon editor does, or a file). Fields change the car object directly, as in CM;
    /// Save writes ui_car.json, Cancel reads it back.
    /// </summary>
    public static class CarEditor {
        public static void Show(CarObject car) {
            MainWindow.Instance?.ShowEditor(Create(car));
        }

        internal static Control Create(CarObject car) {
            var cars = CarsManager.Instance.Loaded.ToList();
            var form = new EditorForm(car);

            form.Header("Names")
                .Text("Name", nameof(CarObject.NameEditable))
                .Suggest("Brand", nameof(CarObject.Brand), EditorForm.Distinct(cars.Select(x => x.Brand)))
                .Suggest("Class", nameof(CarObject.CarClass), EditorForm.Distinct(cars.Select(x => x.CarClass).Concat(new[] { "street", "race" })))
                .Suggest("Country", nameof(CarObject.Country), EditorForm.Distinct(cars.Select(x => x.Country).Concat(DataProvider.Instance.Countries.Values)))
                .Year(car)
                .Tags(car, "comma-separated, like street, rwd, turbo")
                .Text("Description", nameof(CarObject.Description), true)

                .Header("Specs")
                .Text("Power", nameof(CarObject.SpecsBhp), placeholder: "like 240bhp")
                .Text("Torque", nameof(CarObject.SpecsTorque), placeholder: "like 340Nm")
                .Text("Weight", nameof(CarObject.SpecsWeight), placeholder: "like 1390kg")
                .Text("Top speed", nameof(CarObject.SpecsTopSpeed), placeholder: "like 241km/h")
                .Text("Acceleration", nameof(CarObject.SpecsAcceleration), placeholder: "like 6.0s 0-100")
                .Text("Power/weight", nameof(CarObject.SpecsPwRatio), placeholder: "like 5.79kg/hp")

                .Header("Credits")
                .Text("Author", nameof(CarObject.Author))
                .Text("Version", nameof(CarObject.Version))
                .Text("Website", nameof(CarObject.Url));

            form.Header("Variants");
            // CM only lets cars without a parent be parents.
            var parents = cars.Where(x => x != car && x.ParentId == null).OrderBy(x => x.DisplayName).ToList();
            var parent = new AutoCompleteBox {
                ItemsSource = parents.Select(x => x.Id).ToArray(), FilterMode = AutoCompleteFilterMode.ContainsOrdinal, MinimumPrefixLength = 0,
                Text = car.ParentId, PlaceholderText = "none: this car stands on its own"
            };
            var parentName = new TextBlock { Classes = { "dim" }, FontSize = 12 };
            void ShowParent() => parentName.Text = car.ParentId == null ? "" : (CarsManager.Instance.GetById(car.ParentId)?.DisplayName ?? "not installed");
            parent.LostFocus += (s, e) => {
                var id = parent.Text?.Trim();
                id = string.IsNullOrEmpty(id) ? null : id;
                if (id != car.ParentId) car.ParentId = id;
                parent.Text = car.ParentId;
                ShowParent();
            };
            ShowParent();
            form.Row("Parent (car ID)", new StackPanel { Spacing = 2, Children = { parent, parentName } });
            var children = cars.Where(x => x.ParentId == car.Id).Select(x => x.DisplayName).OrderBy(x => x).ToList();
            if (children.Count > 0) form.Row("Variants", new TextBlock { Text = string.Join("\n", children), TextWrapping = TextWrapping.Wrap });

            form.Header("Icons")
                .Row("Brand badge", BrandBadge(car))
                .Row("Upgrade icon", UpgradeIcon(car));

            return form.Build("Edit " + car.DisplayName, () => car.SaveAsync(), () => {
                if (car.Changed) car.ReloadCommand.Execute(null);
            });
        }

        private static Control Preview(string filename, int size) {
            var image = new Image { Width = size, Height = size, Stretch = Stretch.Uniform };
            try {
                if (File.Exists(filename)) {
                    using (var stream = File.OpenRead(filename)) image.Source = new Bitmap(stream);
                }
            } catch (Exception e) {
                Logging.Warning(e);
            }
            return new Border { Background = Platform.Appearance.Brush("CmChipBrush"), Padding = new Thickness(4), Child = image };
        }

        private static async System.Threading.Tasks.Task<string> PickImage(Control owner, string title) {
            var top = TopLevel.GetTopLevel(owner);
            if (top == null) return null;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                Title = title, AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("PNG images") { Patterns = new[] { "*.png" } } }
            });
            return files.FirstOrDefault()?.TryGetLocalPath();
        }

        /// <summary>CM’s badge library (Data/Brand Badges, user files first) or any PNG; copied to ui/badge.png.</summary>
        private static Control BrandBadge(CarObject car) {
            var host = new ContentControl { Content = Preview(car.BrandBadge, 48) };
            void Set(string source) {
                try {
                    if (source == null || !File.Exists(source)) return;
                    FileUtils.EnsureFileDirectoryExists(car.BrandBadge);
                    File.Copy(source, car.BrandBadge, true);
                    host.Content = Preview(car.BrandBadge, 48);
                } catch (Exception e) {
                    NonfatalError.Notify("Can’t change the brand badge", e);
                }
            }

            var library = new Button { Content = "From library" };
            library.Click += (s, e) => {
                var menu = new MenuFlyout();
                var entries = FilesStorage.Instance.GetContentFiles(ContentCategory.BrandBadges).Where(x => x.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(x => string.Equals(Path.GetFileNameWithoutExtension(x.Name), car.Brand, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                        .ThenBy(x => x.Name).ToList();
                foreach (var entry in entries.Take(400)) {
                    var item = new MenuItem { Header = Path.GetFileNameWithoutExtension(entry.Name) };
                    var filename = entry.Filename;
                    item.Click += (a, b) => Set(filename);
                    menu.Items.Add(item);
                }
                if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No badges in CM’s data", IsEnabled = false });
                menu.ShowAt(library);
            };
            var file = new Button { Content = "Choose file…" };
            file.Click += async (s, e) => Set(await PickImage(file, "Brand badge"));
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { host, library, file } };
        }

        public static readonly string[] UpgradeLabels = { "S1", "S2", "S3", "Step 1", "Step 2", "Drift", "Race", "Tuned", "TA", "GT3", "GT2", "Cup" };

        /// <summary>CM’s upgrade icons are a short label in a white rounded frame; ui/upgrade.png, 64×64 with transparency.</summary>
        private static Control UpgradeIcon(CarObject car) {
            var host = new ContentControl { Content = Preview(car.UpgradeIcon, 48) };
            void Done() => host.Content = Preview(car.UpgradeIcon, 48);

            var label = new ComboBox { ItemsSource = UpgradeLabels, PlaceholderText = "Draw a label", MinWidth = 130 };
            label.SelectionChanged += (s, e) => {
                if (label.SelectedItem is string text) {
                    try {
                        RenderUpgradeIcon(text, car.UpgradeIcon);
                        Done();
                    } catch (Exception ex) {
                        NonfatalError.Notify("Can’t draw the upgrade icon", ex);
                    }
                }
            };
            var file = new Button { Content = "Choose file…" };
            file.Click += async (s, e) => {
                var source = await PickImage(file, "Upgrade icon");
                if (source == null) return;
                try {
                    FileUtils.EnsureFileDirectoryExists(car.UpgradeIcon);
                    File.Copy(source, car.UpgradeIcon, true);
                    Done();
                } catch (Exception ex) {
                    NonfatalError.Notify("Can’t change the upgrade icon", ex);
                }
            };
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { host, label, file } };
            return new StackPanel { Spacing = 2, Children = { panel, new TextBlock { Text = "Shown on variants (cars with a parent).", Classes = { "dim" }, FontSize = 12 } } };
        }

        public static void RenderUpgradeIcon(string text, string destination) {
            const int size = 64;
            var content = new Border {
                Width = size, Height = size, Background = Brushes.Transparent,
                Child = new Border {
                    Margin = new Thickness(4), BorderBrush = Brushes.White, BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(6),
                    Child = new Viewbox {
                        Margin = new Thickness(4, 2), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = text.Length <= 2 ? 30 : 20,
                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            RenderOptions.SetTextRenderingMode(content, TextRenderingMode.Antialias); // no subpixel colour fringes in a PNG
            content.Measure(new Size(size, size));
            content.Arrange(new Rect(0, 0, size, size));
            using (var bitmap = new RenderTargetBitmap(new PixelSize(size, size))) {
                bitmap.Render(content);
                FileUtils.EnsureFileDirectoryExists(destination);
                bitmap.Save(destination);
            }
        }
    }
}
