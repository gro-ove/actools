using System.Linq;
using AcManager.Avalonia.ViewModels;
using System;
using System.Threading.Tasks;
using AcManager.Avalonia.Platform;
using AcManager.Avalonia.Views;
using AcManager.Tools.Managers;
using AcManager.Tools.Platform;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;

namespace AcManager.Avalonia {
    public class App : global::Avalonia.Application {
        public override void Initialize() {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted() {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
                // CM’s code reaches the UI thread through the WPF-style dispatcher stand-in; point it at Avalonia’s.
                System.Windows.Threading.Dispatcher.SetBackend(new AvaloniaDispatcherBackend());
                Controls.AccessibleNames.Register();
                Platform.SharedStrings.Register();

                var wpfApplication = new System.Windows.Application();
                var window = new MainWindow();
                desktop.MainWindow = window;
                UiHost.Current = new AvaloniaUiHost(window);
                // WinForms’ FolderBrowserDialog in shared code (CM’s folder settings, app settings with a folder value).
                System.Windows.Forms.FolderBrowserDialog.Picker = (title, selected) => UiHost.Current.PickFiles(new FilePickerRequest {
                    Mode = FilePickerMode.Folder, Title = title, InitialDirectory = System.IO.Directory.Exists(selected) ? selected : null
                })?.FirstOrDefault();
                wpfApplication.MainWindow = new System.Windows.Window { Title = "Content Manager", IsVisible = true, IsActive = true };
                desktop.ShutdownRequested += (s, e) => wpfApplication.OnExit(0);
                wpfApplication.ShutdownRequested += (s, code) => desktop.Shutdown(code);

                window.Opened += async (s, e) => await LoadAsync(window);
            }

            base.OnFrameworkInitializationCompleted();
        }

        private static async Task LoadAsync(MainWindow window) {
            try {
                window.SetLoading("Starting…");
                await Task.Yield();
                LinuxBootstrap.Initialize(LinuxBootstrap.DefaultDataDirectory, true);
                ProtonSettings.Instance.Apply(); // Proton build and launch variables picked in settings.
                Platform.Appearance.Instance.ApplyAll(); // Theme, accent colour (settings → appearance).
                window.ApplyAppearance(); // Interface scale, background image.
                var commandTest = System.Environment.GetEnvironmentVariable("ACTOOLS_COMMAND_TEST"); // checks the race command runner
                if (!string.IsNullOrEmpty(commandTest)) AcManager.Tools.GameProperties.GameCommandExecutorBase.Execute(commandTest, AcTools.Utils.AcPaths.GetDocumentsDirectory());
                AcManager.Tools.SemiGui.GameWrapper.RegisterFactory(new AvaloniaGameUi.Factory()); // Race progress and results.
                // Custom Shaders Patch: installed version, version list and CSP data before races, as in CM on Windows.
                // A version installed by hand stays put (CM only auto-updates versions it installed and was told to).
                if (AcManager.Tools.Data.PatchHelper.OptionPatchSupport) AcManager.Tools.Data.PatchUpdater.Initialize();
                // Best laps from each race result go into CM’s own storage and AC’s personalbest.ini, as on Windows.
                AcManager.Tools.Profile.LapTimesManager.Instance.SetListener();
                AcManager.Tools.Profile.RaceResultsStorage.Instance.SetListener(); // Race results history (Progress/Sessions), as on Windows.
                AcManager.Tools.AcErrors.AcError.RegisterSolutionsFactory(new AcManager.Tools.AcErrors.SolutionsFactory());

                if (AcRootDirectory.Instance.Value == null) {
                    window.SetLoading("Assetto Corsa wasn’t found. Install it through Steam, or set ACTOOLS_AC_ROOT.");
                    return;
                }

                window.SetLoading("Loading cars…");
                await CarsManager.Instance.EnsureLoadedAsync();
                window.SetLoading("Loading tracks…");
                await TracksManager.Instance.EnsureLoadedAsync();
                window.SetLoading("Loading weather…");
                await WeatherManager.Instance.EnsureLoadedAsync();

                window.ShowContent();
                Views.ServerPresetsPage.TestTab = Environment.GetEnvironmentVariable("ACTOOLS_SERVER_TAB");
                Platform.LinuxSharing.Initialize();
                Platform.LinuxSharing.DryRun = Environment.GetEnvironmentVariable("ACTOOLS_SHARE_TEST") != null; // stops before uploading
                Platform.LinuxDiscord.Initialize(); // rich presence, if Discord runs (settings → content manager → Discord)
                window.UpdateDiscordPage();
                // Content updates (CUP registries), checked in the background shortly after starting, as CM does: the
                // car and track lists then show which items have one.
                Task.Delay(1500).ContinueWith(t => AcManager.Tools.Miscellaneous.CupClient.Instance?.LoadRegistries());
                // ACTOOLS_LINK_TEST=1: links are followed as far as asking and looking things up, nothing installed or started.
                Platform.LinuxArgumentsHandler.DryRun = Environment.GetEnvironmentVariable("ACTOOLS_LINK_TEST") == "1";
                // ACTOOLS_SHARED_CHOICE=ApplyAndSave/Apply/Save/Extra/Cancel: the answer to CM’s shared-preset question, for tests.
                Platform.LinuxSharedEntries.TestChoice = Environment.GetEnvironmentVariable("ACTOOLS_SHARED_CHOICE");
                // ACTOOLS_KSANIM_TEST=<kn5>|<frames: a,b;c>[|<output>], ACTOOLS_TREE_TEST / ACTOOLS_UV2_TEST=<fbx>|<output or kn5>:
                // content tools run on given files (use copies).
                Views.ContentToolsPage.TestKsAnim = Environment.GetEnvironmentVariable("ACTOOLS_KSANIM_TEST");
                Views.ContentToolsPage.TestTree = Environment.GetEnvironmentVariable("ACTOOLS_TREE_TEST");
                Views.ContentToolsPage.TestUv2 = Environment.GetEnvironmentVariable("ACTOOLS_UV2_TEST");
                Views.ContentToolsPage.TestCspOptimizer = Environment.GetEnvironmentVariable("ACTOOLS_CSP_OPTIMIZER_TEST"); // scan / all
                if (Program.StartupArguments.Length > 0) await Platform.LinuxArgumentsHandler.ProcessAsync(Program.StartupArguments);
            } catch (Exception e) {
                Logging.Error(e);
                window.SetLoading($"Can’t start: {e.Message}");
            }
        }
    }
}
