using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AcTools.Processes;
using JetBrains.Annotations;

namespace AcTools.Platform {
    /// <summary>
    /// Runs acs.exe through Proton directly, the way the “Naive” starter runs it on Windows: race.ini is already
    /// written by then, so the original AC launcher isn’t involved. Steam has to be running (AC checks for it), but
    /// the game isn’t started through Steam, so Content Manager knows exactly which process is the game.
    /// </summary>
    public class ProtonStarter : IAcsStarter {
        private readonly ProtonEnvironment _env;
        private Process _protonProcess, _gameProcess;

        public ProtonStarter([CanBeNull] ProtonEnvironment env = null) {
            _env = env ?? ProtonEnvironment.Instance;
        }

        public bool Use32BitVersion { get; set; }

        public bool RunSteamIfNeeded { get; set; } = true;

        /// <summary>Set PROTON_LOG=1, which writes ~/steam-244210.log. Useful when the game doesn’t start.</summary>
        public bool ProtonLog { get; set; } = DefaultProtonLog;

        /// <summary>App-wide defaults for new starters (set from the app’s Proton settings).</summary>
        public static bool DefaultProtonLog { get; set; }

        public static (string Key, string Value)[] DefaultExtraEnvironment { get; set; } = Array.Empty<(string, string)>();

        /// <summary>Parses “KEY=value KEY2=value2” (one per line or space-separated) into pairs; ignores the rest.</summary>
        public static (string Key, string Value)[] ParseEnvironment([CanBeNull] string text) {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<(string, string)>();
            return text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Split(new[] { '=' }, 2))
                    .Where(x => x.Length == 2 && x[0].Length > 0)
                    .Select(x => (x[0], x[1])).ToArray();
        }

        /// <summary>Extra variables for the game, like DXVK_HUD or PROTON_ENABLE_NVAPI.</summary>
        public (string Key, string Value)[] ExtraEnvironment { get; set; } = DefaultExtraEnvironment;

        public event EventHandler<AcsRunEventArgs> PreviewRun;

        private string AcsName {
            get {
                var root = _env.AcRoot;
                if (root != null && File.Exists(Path.Combine(root, "acs_pro.exe"))) return "acs_pro.exe";
                return Use32BitVersion ? "acs_x86.exe" : "acs.exe";
            }
        }

        [NotNull]
        public ProcessStartInfo CreateStartInfo() => CreateStartInfo(AcsName);

        /// <summary>Start info for any of AC’s Windows programs (acs.exe, acShowroom.exe…) in AC’s Proton prefix.</summary>
        [NotNull]
        public ProcessStartInfo CreateStartInfo([NotNull] string executableName) {
            var acRoot = _env.AcRoot ?? throw new InvalidOperationException("Assetto Corsa folder not found (set ACTOOLS_AC_ROOT)");
            var proton = _env.ProtonScript ?? throw new InvalidOperationException("No Proton build found (set ACTOOLS_PROTON)");
            var compatData = _env.CompatDataPath
                    ?? throw new InvalidOperationException("AC’s Proton prefix not found. Start AC from Steam once so Steam creates it.");
            var steamRoot = _env.SteamRoot ?? throw new InvalidOperationException("Steam not found (set ACTOOLS_STEAM_ROOT)");

            var info = new ProcessStartInfo(proton) {
                WorkingDirectory = acRoot,
                UseShellExecute = false,
            };
            info.ArgumentList.Add("waitforexitandrun");
            info.ArgumentList.Add(Path.Combine(acRoot, executableName));

            var e = info.Environment;
            e["STEAM_COMPAT_DATA_PATH"] = compatData;
            e["STEAM_COMPAT_CLIENT_INSTALL_PATH"] = steamRoot;
            e["STEAM_COMPAT_INSTALL_PATH"] = acRoot;
            e["SteamAppId"] = ProtonEnvironment.AppId;
            e["SteamGameId"] = ProtonEnvironment.AppId;
            e["SteamOverlayGameId"] = ProtonEnvironment.AppId;

            // Same as StarterBase.PrepareEnvironment() on Windows: a stray Python install breaks AC’s apps.
            e.Remove("PYTHONHOME");
            e.Remove("PYTHONOPTIMIZE");
            e.Remove("PYTHONPATH");

            // Custom Shaders Patch hooks in as dwrite.dll next to acs.exe; Wine has to prefer that one over its own.
            if (File.Exists(Path.Combine(acRoot, "dwrite.dll"))) {
                var current = e.TryGetValue("WINEDLLOVERRIDES", out var v) ? v : null;
                if (current == null || current.IndexOf("dwrite", StringComparison.OrdinalIgnoreCase) < 0) {
                    e["WINEDLLOVERRIDES"] = string.IsNullOrEmpty(current) ? "dwrite=n,b" : current + ";dwrite=n,b";
                }
            }

            if (ProtonLog) e["PROTON_LOG"] = "1";
            foreach (var (key, value) in ExtraEnvironment) e[key] = value;

            return info;
        }

        public void Run() {
            if (RunSteamIfNeeded) {
                AcTools.Utils.SteamRunningHelper.EnsureSteamIsRunning(true, false);
            }

            var info = CreateStartInfo();
            PreviewRun?.Invoke(this, new AcsRunEventArgs(info.ArgumentList.Last(), Use32BitVersion));
            AcToolsLogging.Write($"Proton: {info.FileName} {string.Join(" ", info.ArgumentList)}");
            _protonProcess = Process.Start(info);
        }

        public Task RunAsync(CancellationToken cancellation) {
            return Task.Run(Run, cancellation);
        }

        public void WaitUntilGame() {
            WaitUntilGameAsync(CancellationToken.None).Wait();
        }

        public async Task<Process> WaitUntilGameAsync(CancellationToken cancellation) {
            if (_gameProcess != null) return _gameProcess;

            // Proton has to set up the prefix before acs.exe appears, which can take a while on the first run.
            for (var i = 0; i < 1200 && !cancellation.IsCancellationRequested; i++) {
                _gameProcess = WineProcesses.FirstByName(AcsName);
                if (_gameProcess != null) return _gameProcess;
                if (_protonProcess?.HasExited == true) {
                    AcToolsLogging.Write($"Proton exited with code {_protonProcess.ExitCode} before the game appeared");
                    return null;
                }
                await Task.Delay(100, cancellation).ConfigureAwait(false);
            }
            return null;
        }

        public void WaitGame() {
            WaitGameAsync(CancellationToken.None).Wait();
        }

        public async Task WaitGameAsync(CancellationToken cancellation) {
            // The proton script with “waitforexitandrun” returns once the game and its wineserver are gone.
            if (_protonProcess != null) {
                await _protonProcess.WaitForExitAsync(cancellation).ConfigureAwait(false);
            } else if (_gameProcess != null) {
                await _gameProcess.WaitForExitAsync(cancellation).ConfigureAwait(false);
            }
        }

        public void CleanUp() {
            try {
                var game = _gameProcess ?? WineProcesses.FirstByName(AcsName);
                if (game != null && !game.HasExited) game.Kill();
            } catch (Exception e) {
                AcToolsLogging.Write("Can’t stop the game: " + e);
            }

            _gameProcess?.Dispose();
            _gameProcess = null;
            _protonProcess?.Dispose();
            _protonProcess = null;
        }

        public Task CleanUpAsync(CancellationToken cancellation) {
            return Task.Run(CleanUp, cancellation);
        }

        public override string ToString() => $"ProtonStarter ({_env.ProtonScript ?? "no Proton found"})";
    }
}
