using System.Collections.Generic;
using System.Linq;
using AcTools.Platform;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Presentation;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>Linux-only launch settings: which Proton build runs AC, extra environment variables, Proton’s log.</summary>
    public sealed class ProtonSettings : NotifyPropertyChanged {
        private const string KeyBuild = "Linux.Proton.Build";
        private const string KeyEnvironment = "Linux.Proton.Environment";
        private const string KeyLog = "Linux.Proton.Log";
        public const string Automatic = "Automatic (Steam’s choice for AC, else Proton-GE)";

        public static ProtonSettings Instance { get; } = new ProtonSettings();

        private ProtonSettings() {
            Builds = new[] { Automatic }.Concat(ProtonEnvironment.Instance.FindProtonBuilds().Keys.OrderBy(x => x)).ToList();
            _build = ValuesStorage.Get<string>(KeyBuild);
            _environment = ValuesStorage.Get<string>(KeyEnvironment) ?? "";
            _log = ValuesStorage.Get(KeyLog, false);
        }

        /// <summary>Applies the stored values; called once after start-up.</summary>
        public void Apply() {
            ProtonEnvironment.PreferredProton = _build;
            ProtonEnvironment.Reset();
            ProtonStarter.DefaultExtraEnvironment = ProtonStarter.ParseEnvironment(_environment);
            ProtonStarter.DefaultProtonLog = _log;
            OnPropertyChanged(nameof(ActiveProton));
        }

        public IReadOnlyList<string> Builds { get; }

        private string _build;

        public string SelectedBuild {
            get => _build ?? Automatic;
            set {
                var stored = value == Automatic ? null : value;
                if (stored == _build) return;
                _build = stored;
                ValuesStorage.Set(KeyBuild, stored);
                Apply();
                OnPropertyChanged();
            }
        }

        public string ActiveProton => ProtonEnvironment.Instance.ProtonScript ?? "none found";

        private string _environment;

        /// <summary>Like Steam’s launch options, e.g. “DXVK_HUD=fps PROTON_ENABLE_NVAPI=1”.</summary>
        public string Environment {
            get => _environment;
            set {
                if (!Apply(value ?? "", ref _environment)) return;
                ValuesStorage.Set(KeyEnvironment, _environment);
                ProtonStarter.DefaultExtraEnvironment = ProtonStarter.ParseEnvironment(_environment);
            }
        }

        private bool _log;

        public bool Log {
            get => _log;
            set {
                if (!Apply(value, ref _log)) return;
                ValuesStorage.Set(KeyLog, value);
                ProtonStarter.DefaultProtonLog = value;
            }
        }
    }
}
