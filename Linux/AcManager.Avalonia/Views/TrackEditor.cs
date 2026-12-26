using System.Linq;
using AcManager.Tools.Helpers;
using AcManager.Tools.Data;
using AcManager.Tools.Managers;
using AcManager.Tools.Objects;
using AcTools.Utils.Helpers;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AcManager.Avalonia.Views {
    /// <summary>
    /// Editing a track’s ui_track.json the way CM’s track page does: name, country, city, year, tags, geotags,
    /// description, specs and credits. Each layout of a multi-layout track has its own file; a layout picker switches
    /// between them, and Save writes all of them (CM’s TrackObject.SaveAsync).
    /// </summary>
    public static class TrackEditor {
        public static void Show(TrackObject track, TrackObjectBase layout = null) {
            MainWindow.Instance?.ShowEditor(Create(track, layout ?? track.SelectedLayout ?? track));
        }

        internal static Control Create(TrackObject track, TrackObjectBase layout) {
            var tracks = TracksManager.Instance.Loaded.ToList();
            var form = new EditorForm(layout);

            Control top = null;
            if (track.MultiLayouts?.Count > 1) {
                var picker = new ComboBox {
                    ItemsSource = track.MultiLayouts.ToList(), SelectedItem = layout, MinWidth = 260,
                    ItemTemplate = new global::Avalonia.Controls.Templates.FuncDataTemplate<TrackObjectBase>((x, _) =>
                            new TextBlock { Text = x == null ? null : x.LayoutName + (x.LayoutId == null ? "" : "  (" + x.LayoutId + ")") })
                };
                // Switching keeps unsaved changes in the objects; Save writes every layout.
                picker.SelectionChanged += (s, e) => {
                    if (picker.SelectedItem is TrackObjectBase other && other != layout) MainWindow.Instance?.ShowEditor(Create(track, other));
                };
                top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = {
                    new TextBlock { Text = "Layout", VerticalAlignment = VerticalAlignment.Center, Classes = { "dim" } }, picker,
                    new TextBlock { Text = $"{track.MultiLayouts.Count} layouts, each with its own data", VerticalAlignment = VerticalAlignment.Center,
                        Classes = { "dim" }, FontSize = 12 }
                } };
            }

            form.Header("Names")
                .Text(track.MultiLayouts?.Count > 1 ? "Layout name" : "Name", nameof(TrackObjectBase.LayoutName))
                .Suggest("Country", nameof(TrackObjectBase.Country), EditorForm.Distinct(tracks.Select(x => x.Country).Concat(DataProvider.Instance.Countries.Values)))
                .Suggest("City", nameof(TrackObjectBase.City), EditorForm.Distinct(tracks.Select(x => x.City)))
                .Year(layout)
                .Tags(layout, "comma-separated, like circuit, original, f1")
                .Row("Geotags", GeoTags(layout))
                .Text("Description", nameof(TrackObjectBase.Description), true)

                .Header("Specs")
                .Text("Length", nameof(TrackObjectBase.SpecsLength), placeholder: "like 5793m")
                .Text("Width", nameof(TrackObjectBase.SpecsWidth), placeholder: "like 12-15m")
                .Text("Pit boxes", nameof(TrackObjectBase.SpecsPitboxes), placeholder: "like 24")

                .Header("Credits")
                .Text("Author", nameof(TrackObjectBase.Author))
                .Text("Version", nameof(TrackObjectBase.Version))
                .Text("Website", nameof(TrackObjectBase.Url));

            return form.Build("Edit " + track.DisplayNameWithoutCount, () => track.SaveAsync(), () => {
                if (track.Changed || track.MultiLayouts?.Any(x => x.Changed) == true) track.ReloadCommand.Execute(null);
            }, top);
        }

        /// <summary>Latitude and longitude, as typed (“43.7347 N” or “43.7347”); saved in CM’s geotags format.</summary>
        private static Control GeoTags(TrackObjectBase layout) {
            var lat = new TextBox { Width = 150, PlaceholderText = "latitude", Text = layout.GeoTags?.IsEmptyOrInvalid == false ? layout.GeoTags.Latitude : null };
            var lng = new TextBox { Width = 150, PlaceholderText = "longitude", Text = layout.GeoTags?.IsEmptyOrInvalid == false ? layout.GeoTags.Longitude : null };
            var shown = new TextBlock { Classes = { "dim" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            // Decimal degrees: CM’s own degrees-minutes display rounds minutes up (shared code, left as it is).
            void Show() => shown.Text = layout.GeoTags?.IsEmptyOrInvalid == false
                    ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.#####}, {1:0.#####}", layout.GeoTags.LatitudeValue, layout.GeoTags.LongitudeValue)
                    : layout.GeoTags == null ? "not set" : "can’t read these";
            void Apply() {
                if (string.IsNullOrWhiteSpace(lat.Text) && string.IsNullOrWhiteSpace(lng.Text)) {
                    if (layout.GeoTags != null) layout.GeoTags = null;
                } else {
                    // Kept as typed: CM and AC read both decimal degrees and “43° 44′ 5″ N”.
                    var entry = new GeoTagsEntry(lat.Text?.Trim(), lng.Text?.Trim());
                    if (!entry.IsEmptyOrInvalid && entry != layout.GeoTags) layout.GeoTags = entry;
                }
                Show();
            }
            lat.LostFocus += (s, e) => Apply();
            lng.LostFocus += (s, e) => Apply();
            Show();
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { lat, lng, shown } };
        }
    }
}
