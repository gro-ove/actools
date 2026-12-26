using System.Collections.Generic;
using System.Globalization;
using System.Resources;
using AcManager.Tools;
using AcManager.Tools.Helpers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s shared code looks some strings up by category (ContentUtils.GetString / Translate). CM on Windows registers
    /// its assemblies’ resources; the Linux build has ToolsStrings, and the few AppStrings and ControlsStrings shared
    /// code asks for are given here in English (otherwise the bare key shows, like “Common_PsiPostfix”).
    /// </summary>
    public static class SharedStrings {
        private sealed class FixedStrings : ResourceManager {
            private readonly Dictionary<string, string> _values;

            public FixedStrings(Dictionary<string, string> values) {
                _values = values;
            }

            public override string GetString(string name) => GetString(name, null);

            public override string GetString(string name, CultureInfo culture) => _values.TryGetValue(name, out var value) ? value : null;
        }

        public static void Register() {
            ContentUtils.Register("ToolsStrings", ToolsStrings.ResourceManager);
            ContentUtils.Register("ControlsStrings", new FixedStrings(new Dictionary<string, string> {
                ["Common_PsiPostfix"] = " psi"
            }));
            ContentUtils.Register("AppStrings", new FixedStrings(new Dictionary<string, string> {
                ["Car_CannotPackData"] = "Can’t pack data",
                ["Car_PackExistingDataMessage"] = "Packed data already exists. Replace it?[br][br]Original “data.acd” will be moved to the Recycle Bin.",
                ["Car_PackKunosDataMessage"] = "You’re going to repack original Kunos data. Result most likely will differ, so you won’t be able to play "
                        + "online. Are you sure you want to continue?[br][br]Original “data.acd” will be moved to the Recycle Bin."
            }));
        }
    }
}
