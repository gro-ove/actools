using System;
using System.Collections.Specialized;
using System.Linq;
using AcManager.Tools.Objects;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s track skins (TrackSkinsManager): folders in the track’s “skins” folder. Ticking one makes CM link its files into
    /// “skins/default” (higher priority wins), as on Windows; the choice is kept in the track’s cm_skins_active.json.
    /// Uses the track as its DataContext.
    /// </summary>
    public sealed class TrackSkinsPanel : StackPanel {
        private readonly TextBlock _header = new TextBlock { Classes = { "heading" } };
        private readonly StackPanel _items = new StackPanel { Spacing = 4 };
        private readonly TextBlock _applying = new TextBlock { Text = "Applying…", Classes = { "dim" }, IsVisible = false };
        private TrackObject _track;
        private static bool _tested;

        public TrackSkinsPanel() {
            Spacing = 6;
            IsVisible = false;
            Children.Add(_header);
            Children.Add(_items);
            Children.Add(_applying);
            DataContextChanged += (s, e) => Attach(DataContext as TrackObject);
        }

        private void Attach(TrackObject track) {
            if (_track != null) {
                _track.SkinsManager.WrappersList.CollectionChanged -= OnCollectionChanged;
                _track.PropertyChanged -= OnTrackPropertyChanged;
            }
            _track = track;
            _items.Children.Clear();
            IsVisible = false;
            if (track == null) return;
            track.SkinsManager.WrappersList.CollectionChanged += OnCollectionChanged;
            track.PropertyChanged += OnTrackPropertyChanged;
            Dispatcher.UIThread.Post(async () => {
                try {
                    await track.SkinsManager.EnsureLoadedAsync();
                    if (_track == track) Fill();
                } catch (Exception e) {
                    Logging.Warning(e);
                }
            });
        }

        private void OnTrackPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(TrackObject.ApplyingSkins)) {
                Dispatcher.UIThread.Post(() => _applying.IsVisible = _track?.ApplyingSkins == true);
            }
        }

        private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) {
            Dispatcher.UIThread.Post(Fill);
        }

        private void Fill() {
            _items.Children.Clear();
            var skins = _track?.SkinsManager.Loaded.Where(x => x.Id != "default").OrderByDescending(x => x.Priority)
                    .ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            IsVisible = skins?.Count > 0;
            if (skins == null || skins.Count == 0) return;
            _header.Text = $"Track skins {skins.Count}";
            foreach (var skin in skins) {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
                var check = new CheckBox { Content = skin.DisplayName, IsEnabled = skin.Enabled };
                check.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(TrackSkinObject.IsActive)) { Source = skin, Mode = BindingMode.TwoWay });
                ToolTip.SetTip(check, "CM links the skin’s files into the track’s skins/default folder");
                row.Children.Add(check);
                var info = string.Join(" · ", new[] {
                    skin.Priority != 0 ? "priority " + skin.Priority : null,
                    skin.Enabled ? null : "disabled",
                    skin.Author
                }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (info.Length > 0) row.Children.Add(new TextBlock { Text = info, Classes = { "dim" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                _items.Children.Add(row);
            }

            // Debug switch for checks without clicking: toggle a skin by ID, only in a test AC folder.
            var test = Environment.GetEnvironmentVariable("ACTOOLS_TRACKSKIN_TEST");
            if (!string.IsNullOrEmpty(test) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ACTOOLS_AC_ROOT")) && !_tested) {
                var skin = skins.FirstOrDefault(x => x.Id == test);
                if (skin != null) {
                    _tested = true;
                    skin.IsActive = !skin.IsActive;
                }
            }
        }
    }
}
