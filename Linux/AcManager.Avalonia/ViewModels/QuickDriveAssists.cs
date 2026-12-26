using System.Collections.Generic;
using AcManager.Controls.ViewModels;
using AcTools.Processes;

namespace AcManager.Avalonia.ViewModels {
    /// <summary>
    /// Quick Drive’s assists: CM’s AssistsViewModelBase with the same storage key as on Windows (“qdassists”), so the
    /// values are remembered the same way, plus a few one-click presets.
    /// </summary>
    public sealed class QuickDriveAssists : AssistsViewModelBase {
        public QuickDriveAssists() : base("qdassists", false) {
            Saveable.Initialize();
        }

        /// <summary>For Quick Drive presets.</summary>
        public string Export() => Saveable.ToSerializedString();

        public void Import(string data) {
            if (!string.IsNullOrEmpty(data)) Saveable.FromSerializedString(data);
        }

        public sealed class Preset {
            public string Name { get; set; }
            public bool IdealLine, AutoBlip, AutoBrake, AutoShifter, AutoClutch, TyreBlankets;
            public int StabilityControl;
            public AssistState Abs, TractionControl;
            public double Damage, FuelConsumption = 1, TyreWear = 1;
            public override string ToString() => Name;
        }

        public IReadOnlyList<Preset> Presets { get; } = new[] {
            new Preset { Name = "Pro", Abs = AssistState.Factory, TractionControl = AssistState.Factory, Damage = 100, FuelConsumption = 1, TyreWear = 1 },
            new Preset { Name = "Intermediate", Abs = AssistState.Factory, TractionControl = AssistState.Factory, AutoClutch = true, AutoBlip = true,
                Damage = 50, TyreBlankets = true },
            new Preset { Name = "Gamer", Abs = AssistState.On, TractionControl = AssistState.On, AutoClutch = true, AutoBlip = true, AutoShifter = true,
                StabilityControl = 30, Damage = 0, TyreBlankets = true },
            new Preset { Name = "Beginner", Abs = AssistState.On, TractionControl = AssistState.On, AutoClutch = true, AutoBlip = true,
                AutoShifter = true, AutoBrake = true, IdealLine = true, StabilityControl = 100, Damage = 0, FuelConsumption = 0, TyreWear = 0,
                TyreBlankets = true },
        };

        public void ApplyPreset(Preset p) {
            if (p == null) return;
            IdealLine = p.IdealLine;
            AutoBlip = p.AutoBlip;
            StabilityControl = p.StabilityControl;
            AutoBrake = p.AutoBrake;
            AutoShifter = p.AutoShifter;
            Abs = p.Abs;
            TractionControl = p.TractionControl;
            AutoClutch = p.AutoClutch;
            Damage = p.Damage;
            FuelConsumption = p.FuelConsumption;
            TyreWearMultiplier = p.TyreWear;
            TyreBlankets = p.TyreBlankets;
        }
    }
}
