using System;
using System.Linq;
using System.Threading;
using AcManager.Avalonia.Controls;
using AcManager.Tools.Data;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using FirstFloor.ModernUI.Dialogs;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Custom Shaders Patch: what’s installed (CM’s PatchHelper), versions from CM’s CSP manifest with install and
    /// roll back (PatchUpdater, the same code as Windows CM), auto-update options and the data CM downloads before
    /// a race. Nothing is installed without pressing Install and confirming.
    /// </summary>
    public static class CspPage {
        /// <summary>For the screenshot checks: open on the settings tab.</summary>
        public static bool OpenSettings;

        /// <summary>For the screenshot checks: open on the data tab, with this list.</summary>
        public static int? OpenData;

        public static Control Create() {
            var tabs = new TabControl { Margin = new Thickness(0, -8, 0, 0) };
            tabs.Classes.Add("subnav");
            var settingsTab = new TabItem { Header = "settings" };
            tabs.Items.Add(new TabItem { Header = "versions", Content = new ScrollViewer { Content = Versions() } });
            tabs.Items.Add(settingsTab);
            var dataTab = new TabItem { Header = "data" };
            tabs.Items.Add(dataTab);
            // CSP’s settings are read only when first shown (dozens of config files).
            tabs.SelectionChanged += (s, e) => {
                if (tabs.SelectedItem == settingsTab && settingsTab.Content == null) settingsTab.Content = CspSettingsPage.Create();
                if (tabs.SelectedItem == dataTab && dataTab.Content == null) dataTab.Content = CspDataPage.Create(OpenData ?? 0);
            };
            tabs.SelectedIndex = OpenData.HasValue ? 2 : OpenSettings ? 1 : 0;
            return tabs;
        }

        private static Control Versions() {
            var updater = PatchUpdater.Instance;
            var form = new SettingsForm()
                    .Section("Custom Shaders Patch")
                    .Custom("Installed", InstalledStatus());

            if (updater == null) {
                return form.Note("CSP support is turned off.");
            }

            form.Custom("Versions", VersionsList(updater))
                    .Section("Updates")
                    .Combo("Auto-update", updater, nameof(updater.AutoUpdateModes), nameof(updater.AutoUpdateMode),
                            "Only once a version is installed through Content Manager and unlocked; a version picked by hand stays")
                    .Combo("Check every", updater, nameof(updater.Periods), nameof(updater.AutoUpdatePeriod))
                    .Toggle("Download missing data before a race", updater.DownloadMissingData, nameof(updater.DownloadMissingData.Value),
                            "Car and track configs, VAO patches and textures from CM’s server, as on Windows");
            return form;
        }

        private static Control InstalledStatus() {
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
            void Refresh() {
                var version = PatchHelper.GetInstalledVersion();
                var build = PatchHelper.GetInstalledBuild();
                text.Text = version == null
                        ? "not installed (no extension folder in the AC folder)"
                        : $"v{version}{(build != null ? $" (build {build})" : "")} · {(PatchHelper.IsActive() ? "enabled" : "disabled in extension/config/general.ini")}"
                                + (PatchHelper.IsWeatherFxActive() ? " · WeatherFX" : "") + (PatchHelper.IsRainFxActive() ? " · RainFX" : "");
            }
            PatchHelper.Reloaded += (s, e) => Dispatcher.UIThread.Post(Refresh);
            Refresh();
            return text;
        }

        private static Control VersionsList(PatchUpdater updater) {
            var panel = new StackPanel { Spacing = 4 };
            var status = new TextBlock { FontSize = 12 };
            status.Classes.Add("dim");
            var progress = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false };
            var check = new Button { Content = "Check for versions" };
            var showAll = new CheckBox { Content = "Show all versions" };

            void Refresh() {
                panel.Children.Clear();
                var versions = updater.Versions.ToList();
                if (versions.Count == 0) {
                    var empty = new TextBlock { Text = updater.LatestError ?? "No version list yet: press “Check for versions”." };
                    empty.Classes.Add("dim");
                    panel.Children.Add(empty);
                }

                // Recommended and tested versions, the installed one and the latest preview, unless all are asked for.
                var latest = versions.FirstOrDefault();
                foreach (var version in versions.Where(x => showAll.IsChecked == true || x.IsInstalled || x.IsRecommended || x.IsTested || x == latest)
                        .Take(showAll.IsChecked == true ? 200 : 12)) {
                    panel.Children.Add(VersionRow(updater, version));
                }

                status.Text = updater.IsInstalling ? "Installing…" : updater.LatestMessage ?? updater.LatestError ?? "";
                var p = updater.InstallationProgress;
                progress.IsVisible = updater.IsInstalling;
                progress.IsIndeterminate = p.IsIndeterminate;
                progress.Value = p.Progress ?? 0d;
            }

            updater.Versions.CollectionChanged += (s, e) => Dispatcher.UIThread.Post(Refresh);
            updater.PropertyChanged += (s, e) => Dispatcher.UIThread.Post(Refresh);
            showAll.IsCheckedChanged += (s, e) => Refresh();
            check.Click += async (s, e) => {
                check.IsEnabled = false;
                try {
                    await updater.CheckAndUpdateIfNeeded();
                } finally {
                    check.IsEnabled = true;
                    Refresh();
                }
            };
            Refresh();

            return new StackPanel {
                Spacing = 8,
                Children = {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { check, showAll } },
                    status, progress, panel
                }
            };
        }

        private static Control VersionRow(PatchUpdater updater, PatchVersionInfo version) {
            var tags = version.IsRecommended ? "recommended" : version.IsTested ? "tested" : version.CustomBuild ? "custom" : "preview";
            var name = new TextBlock { Text = $"v{version.Version}", FontWeight = global::Avalonia.Media.FontWeight.SemiBold, Width = 140, VerticalAlignment = VerticalAlignment.Center };
            var info = new TextBlock {
                Text = $"build {version.Build} · {tags}{(version.Size > 0 ? " · " + version.DisplayTotalSize : "")}{(version.IsDownloaded ? " · downloaded" : "")}",
                VerticalAlignment = VerticalAlignment.Center, Width = 300
            };
            info.Classes.Add("dim");

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { name, info } };
            if (version.IsInstalled) {
                var installed = new TextBlock { Text = "installed", Foreground = global::Avalonia.Media.Brushes.Orange, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(installed);
            } else if (version.AvailableToDownload) {
                var install = new Button { Content = "Install", IsEnabled = !updater.IsInstalling };
                install.Click += async (s, e) => {
                    var current = updater.InstalledVersionInfo?.Version;
                    if (FirstFloor.ModernUI.Windows.Controls.ModernDialog.ShowMessage(
                            $"Install Custom Shaders Patch v{version.Version}{(current != null ? $" in place of v{current}" : "")}? "
                                    + "CM replaces the extension folder and dwrite.dll in the AC folder (your CSP settings are kept).",
                            "Custom Shaders Patch", System.Windows.MessageBoxButton.YesNo) != System.Windows.MessageBoxResult.Yes) return;
                    try {
                        await updater.InstallAsync(version, CancellationToken.None);
                    } catch (Exception ex) when (!ex.IsCancelled()) {
                        NonfatalError.Notify("Can’t install Custom Shaders Patch", ex);
                    }
                };
                row.Children.Add(install);
            }

            if (!string.IsNullOrWhiteSpace(version.Changelog)) {
                ToolTip.SetTip(row, version.Changelog.Length > 1500 ? version.Changelog.Substring(0, 1500) + "…" : version.Changelog);
            }
            return row;
        }
    }
}
