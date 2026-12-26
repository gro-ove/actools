using System;
using System.IO;
using System.Linq;
using AcManager.Avalonia.Controls;
using AcManager.Tools.Helpers;
using AcTools.Utils;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AcManager.Avalonia.Views {
    /// <summary>AC’s screenshots (Documents/Assetto Corsa/screens in the Proton prefix), newest first.</summary>
    public static class ScreenshotsPage {
        private static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp", ".dds" };

        public static Control Create() {
            var directory = AcPaths.GetDocumentsScreensDirectory();
            var grid = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
            var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            summary.Classes.Add("dim");
            var open = new Button { Content = "Open folder" };
            open.Click += (s, e) => WindowsHelper.ViewDirectory(directory);
            var refresh = new Button { Content = "Reload" };

            void Fill() {
                grid.Children.Clear();
                var files = Directory.Exists(directory)
                        ? new DirectoryInfo(directory).GetFiles().Where(x => Extensions.Contains(x.Extension.ToLowerInvariant()))
                                .OrderByDescending(x => x.LastWriteTime).ToList()
                        : new System.Collections.Generic.List<FileInfo>();
                foreach (var file in files.Take(300)) grid.Children.Add(Tile(file, Fill));
                summary.Text = files.Count == 0 ? $"No screenshots in {directory}" : $"{files.Count} screenshot{(files.Count == 1 ? "" : "s")} · {directory}";
            }

            refresh.Click += (s, e) => Fill();
            Fill();

            // New screenshots (F8 in AC) show up without reloading.
            if (Directory.Exists(directory)) {
                var watcher = new FileSystemWatcher(directory) { EnableRaisingEvents = true };
                watcher.Created += (s, e) => Dispatcher.UIThread.Post(Fill, DispatcherPriority.Background);
                watcher.Deleted += (s, e) => Dispatcher.UIThread.Post(Fill, DispatcherPriority.Background);
                grid.Tag = watcher;
            }

            var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 10), Children = { open, refresh, summary } };
            var dock = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);
            dock.Children.Add(new ScrollViewer { Content = grid });
            return dock;
        }

        private static Control Tile(FileInfo file, Action refresh) {
            var image = new CachedImage { Filename = file.FullName, DecodeWidth = 480, Width = 300, Height = 169, Stretch = Stretch.UniformToFill };
            var view = new Button { Content = "View", Padding = new Thickness(10, 3) };
            view.Click += (s, e) => WindowsHelper.ViewFile(file.FullName);
            var delete = new Button { Content = "Delete", Padding = new Thickness(10, 3) };
            delete.Click += (s, e) => {
                if (FileUtils.Recycle(file.FullName)) refresh();
            };
            var name = new TextBlock { Text = file.LastWriteTime.ToString("d MMM yyyy, HH:mm"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            name.Classes.Add("dim");
            var bar = new DockPanel { Margin = new Thickness(8, 6) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { view, delete } };
            DockPanel.SetDock(buttons, Dock.Right);
            bar.Children.Add(buttons);
            bar.Children.Add(name);
            var border = new Border {
                Width = 300, ClipToBounds = true, CornerRadius = new CornerRadius(6),
                Child = new StackPanel { Children = { image, bar } }
            };
            border.Classes.Add("panel");
            return border;
        }
    }
}
