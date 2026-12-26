using System.Linq;
using Avalonia.Data.Converters;

namespace AcManager.Avalonia.ViewModels {
    public static class Converters {
        /// <summary>Disabled content is drawn faded.</summary>
        /// <summary>A server’s track: the installed layout’s name, or its ID when it isn’t installed.</summary>
        public static readonly IValueConverter ServerTrack = new FuncValueConverter<AcManager.Tools.Managers.Online.ServerEntry, string>(
                x => x == null ? null : x.Track?.LayoutName ?? x.Track?.DisplayName ?? x.TrackId);

        /// <summary>[server, TrackId, Country(, “ip”)] → “track · country(· ip:port)”; the extra bindings only make it refresh.</summary>
        public static readonly IMultiValueConverter ServerSubtitle = new FuncMultiValueConverter<object, string>(values => {
            var list = values.ToList();
            if (list.Count == 0 || !(list[0] is AcManager.Tools.Managers.Online.ServerEntry x)) return null;
            var track = x.Track?.LayoutName ?? x.Track?.DisplayName ?? x.TrackId;
            return ContentText.Join(track, x.Country, list.Count > 3 && x.Ip != null ? $"{x.Ip}:{x.PortHttp}" : null);
        });

        public static readonly IValueConverter EnabledOpacity = new FuncValueConverter<bool, double>(x => x ? 1d : 0.4);

        public static readonly IValueConverter OpponentsSourceName = new FuncValueConverter<OpponentsSource, string>(
                x => x == OpponentsSource.SameCar ? "Same car" : x == OpponentsSource.Grid ? "Custom grid"
                        : x == OpponentsSource.SameGroup ? "Same group" : x == OpponentsSource.GridType ? "Grid mode…"
                        : x == OpponentsSource.Candidates ? "Handpicked" : "Cars from a filter");

        public static readonly IValueConverter JumpStartName = new FuncValueConverter<AcTools.Processes.Game.JumpStartPenaltyType, string>(x => x switch {
            AcTools.Processes.Game.JumpStartPenaltyType.None => "No penalty",
            AcTools.Processes.Game.JumpStartPenaltyType.Pits => "Back to pits",
            _ => "Drive-through"
        });

        public static readonly IValueConverter ModeName = new FuncValueConverter<QuickDriveMode, string>(x => x switch {
            QuickDriveMode.TrackDay => "Track day",
            QuickDriveMode.TimeAttack => "Time attack",
            QuickDriveMode.Drag => "Drag race",
            QuickDriveMode.Csp => "CSP mode",
            _ => x.ToString()
        });

        public static readonly IMultiValueConverter GroupHeader = GroupHeaderConverter.Instance;

        public static readonly IValueConverter FileExists = new FuncValueConverter<string, bool>(x => !string.IsNullOrEmpty(x) && System.IO.File.Exists(x));
    
    /// <summary>For list item templates: [item, the list’s GroupHeaders] → the header above this item, or null.</summary>
    public sealed class GroupHeaderConverter : global::Avalonia.Data.Converters.IMultiValueConverter {
        public static readonly GroupHeaderConverter Instance = new GroupHeaderConverter();

        public object Convert(System.Collections.Generic.IList<object> values, System.Type targetType, object parameter, System.Globalization.CultureInfo culture) {
            return values.Count == 2 && values[0] is AcManager.Tools.AcObjectsNew.AcObjectNew item
                    && values[1] is System.Collections.Generic.IReadOnlyDictionary<string, string> headers
                    && headers.TryGetValue(item.Id, out var header) ? header : null;
        }
    }
}
}
