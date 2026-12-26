using System;
using System.Linq;
using System.Runtime.InteropServices;
using AcManager.Tools.Helpers;
using AcManager.Tools.Managers;
using AcManager.Tools.Platform;
using AcTools;
using AcTools.Platform;
using AcTools.Utils;
using Avalonia.Controls;
using Avalonia.Layout;
using AcManager.Avalonia.Controls;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>Version, the folders and tools the port uses, and links: what to include when reporting a problem.</summary>
    public static class AboutPage {
        public static Control Create() {
            var env = ProtonEnvironment.Instance;
            var form = new SettingsForm()
                    .Section("Content Manager for Linux",
                            "A port of Content Manager by x4fab: the original code for content, settings and races, with a native "
                                    + "Linux interface. AC itself runs through Proton.")
                    .Value("Version", $"{BuildInformation.AppVersion} (Linux port)")
                    .Value(".NET", $"{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}")
                    .Section("Folders")
                    .Custom("Data and settings", PathRow(FilesStorage.Instance.RootDirectory))
                    .Custom("Log of this session", PathRow(LinuxBootstrap.LogFilename))
                    .Custom("Assetto Corsa", PathRow(AcRootDirectory.Instance.Value))
                    .Custom("Steam", PathRow(env.SteamRoot))
                    .Custom("AC’s Proton prefix", PathRow(env.PrefixPath))
                    .Custom("AC’s documents", PathRow(AcPaths.GetDocumentsDirectory()))
                    .Value("Proton", env.ProtonScript)
                    .Section("Release notes", "Content Manager’s own release notes (its Windows releases, whose logic this port shares).")
                    .Custom("", ReleaseNotes())
                    .Section("Links")
                    .Custom("Original Content Manager", Link("acstuff.club", "https://acstuff.club/app/"))
                    .Custom("Source code", Link("github.com/gro-ove/actools", "https://github.com/gro-ove/actools"));
            return form;
        }

        /// <summary>CM’s changelog (AcManager.Internal.InternalUtils.LoadChangelog, as CM’s release notes page), loaded when asked.</summary>
        private static Control ReleaseNotes() {
            var panel = new StackPanel { Spacing = 6, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
            var load = new Button { Content = "Show release notes" };
            panel.Children.Add(load);

            async void Load() {
                load.IsEnabled = false;
                load.Content = "Loading…";
                try {
                    var changelog = await System.Threading.Tasks.Task.Run(AcManager.Tools.Platform.ReleaseNotes.Load);
                    panel.Children.Remove(load);
                    if (changelog == null || changelog.Count == 0) {
                        panel.Children.Add(new TextBlock { Text = "No release notes available.", Classes = { "dim" } });
                        return;
                    }
                    var first = true;
                    foreach (var entry in changelog.Take(40)) {
                        panel.Children.Add(new Expander {
                            Header = $"{entry.Version} · {entry.Date.ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture)}",
                            IsExpanded = first,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            Content = new SelectableTextBlock {
                                Text = System.Text.RegularExpressions.Regex.Replace(entry.Changes ?? "", @"\[/?[a-z]+(=[^\]]*)?\]", ""),
                                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
                            }
                        });
                        first = false;
                    }
                } catch (Exception e) {
                    load.Content = "Show release notes";
                    load.IsEnabled = true;
                    NonfatalError.Notify("Can’t load release notes", e);
                }
            }

            load.Click += (s, e) => Load();
            if (Environment.GetEnvironmentVariable("ACTOOLS_SCREENSHOT_SUBPAGE") == "releasenotes") Load(); // screenshots
            return panel;
        }

        private static Control PathRow(string path) {
            var text = new SelectableTextBlock { Text = path ?? "not found", VerticalAlignment = VerticalAlignment.Center, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { text } };
            if (path != null) {
                var open = new Button { Content = "Show", Padding = new global::Avalonia.Thickness(8, 2) };
                open.Click += (s, e) => {
                    try {
                        WindowsHelper.ViewFile(path);
                    } catch (Exception ex) {
                        NonfatalError.Notify("Can’t open the folder", ex);
                    }
                };
                row.Children.Add(open);
            }
            return row;
        }

        private static Control Link(string text, string url) {
            var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
            button.Classes.Add("link");
            button.Click += (s, e) => WindowsHelper.ViewInBrowser(url);
            return button;
        }
    }
}
