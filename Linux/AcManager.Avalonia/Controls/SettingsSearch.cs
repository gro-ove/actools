using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// Search across settings pages: matches row labels, section titles, toggle texts and hints on every settings tab
    /// (pages not opened yet are built first, as opening their tab would), lists the matches, and jumps to one,
    /// highlighting its row.
    /// </summary>
    public sealed class SettingsSearch : UserControl {
        public sealed class Page {
            public TabItem Tab;
            public ContentControl Host;
            public Func<Control> Create;
        }

        private sealed class Match {
            public Page Page;
            public Control Target;
            public string Text, Location;
            public int Rank;
        }

        private readonly Func<IEnumerable<Page>> _pages;
        private readonly Action<TabItem> _open;
        private readonly TextBox _box = new TextBox { Width = 220, PlaceholderText = "Search settings", Classes = { "clearButton" } };
        private readonly ListBox _results = new ListBox { MaxHeight = 420, Width = 380 };
        private readonly Popup _popup;
        private readonly DispatcherTimer _delay;

        /// <param name="pages">Settings pages (tab, host, factory).</param>
        /// <param name="open">Shows a settings tab.</param>
        public SettingsSearch(Func<IEnumerable<Page>> pages, Action<TabItem> open) {
            _pages = pages;
            _open = open;
            _popup = new Popup {
                PlacementTarget = _box, Placement = PlacementMode.BottomEdgeAlignedRight, IsLightDismissEnabled = true,
                Child = new Border { Classes = { "panel" }, Background = Platform.Appearance.Brush("CmDialogBrush"), Padding = new Thickness(4), Child = _results }
            };
            _delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _delay.Tick += (s, e) => {
                _delay.Stop();
                Search();
            };
            _box.TextChanged += (s, e) => {
                _delay.Stop();
                if (_box.Text?.Trim() != _lastQuery) _delay.Start();
            };
            _box.KeyDown += (s, e) => {
                if (e.Key == global::Avalonia.Input.Key.Enter && _results.ItemCount > 0) {
                    Go((Match)((ListBoxItem)_results.Items[0]).Tag);
                    e.Handled = true;
                } else if (e.Key == global::Avalonia.Input.Key.Escape) {
                    _box.Text = "";
                    _popup.IsOpen = false;
                } else if (e.Key == global::Avalonia.Input.Key.Down && _results.ItemCount > 0) {
                    _results.SelectedIndex = 0;
                    (_results.ContainerFromIndex(0) as Control)?.Focus();
                    e.Handled = true;
                }
            };
            _results.AddHandler(PointerReleasedEvent, (s, e) => {
                if (_results.SelectedItem is ListBoxItem item) Go((Match)item.Tag);
            }, global::Avalonia.Interactivity.RoutingStrategies.Bubble, true);
            _results.KeyDown += (s, e) => {
                if (e.Key == global::Avalonia.Input.Key.Enter && _results.SelectedItem is ListBoxItem item) {
                    Go((Match)item.Tag);
                    e.Handled = true;
                }
            };
            Content = new Panel { Children = { _box, _popup } };
        }

        public string Query {
            get => _box.Text;
            set => _box.Text = value;
        }

        private static bool IsShown(Control control, Control root) {
            for (var c = control; c != null && c != root; c = c.Parent as Control) {
                if (!c.IsVisible) return false;
            }
            return true;
        }

        /// <summary>The section heading above a row: SettingsForm puts headings (bigger text) before each section’s grid.</summary>
        private static string SectionOf(Control control) {
            for (var c = control; c?.Parent is Control parent; c = parent) {
                if (parent is StackPanel stack) {
                    var index = stack.Children.IndexOf(c);
                    for (var i = index - 1; i >= 0; i--) {
                        if (stack.Children[i] is TextBlock t && t.FontSize >= 16 && !string.IsNullOrWhiteSpace(t.Text)) return t.Text;
                    }
                }
            }
            return null;
        }

        /// <summary>Abbreviations people search for, and the words the pages use.</summary>
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            ["fov"] = "field of view", ["ffb"] = "force feedback", ["fps"] = "frame rate", ["aa"] = "anti-aliasing",
            ["vsync"] = "vertical sync", ["csp"] = "shaders patch", ["hdr"] = "exposure", ["res"] = "resolution",
            ["wheel"] = "steering", ["volume"] = "level", ["sound"] = "audio"
        };

        private IEnumerable<Match> Find(string query) {
            var matches = FindExact(query).ToList();
            if (Aliases.TryGetValue(query, out var alias)) {
                matches.AddRange(FindExact(alias).Where(x => matches.All(y => y.Target != x.Target)));
            }
            return matches;
        }

        private IEnumerable<Match> FindExact(string query) {
            foreach (var page in _pages()) {
                if (page.Host.Content == null) {
                    try {
                        page.Host.Content = page.Create();
                    } catch (Exception e) {
                        FirstFloor.ModernUI.Helpers.Logging.Warning(e);
                        continue;
                    }
                }
                if (!(page.Host.Content is Control root)) continue;
                var tabName = page.Tab.Header?.ToString();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var control in root.GetLogicalDescendants().OfType<Control>()) {
                    string text;
                    switch (control) {
                        case TextBlock block when block.Opacity > 0.9: // notes are dimmed: skipped
                            text = block.Text;
                            break;
                        case ContentControl cc when cc.Content is string s && (cc is CheckBox || cc is ToggleSwitch || cc is Button):
                            text = s;
                            break;
                        default:
                            continue;
                    }
                    if (string.IsNullOrWhiteSpace(text) || text.Length > 120) continue;
                    var hint = ToolTip.GetTip(control) as string;
                    var index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                    var inHint = index < 0 && hint?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (index < 0 && !inHint) continue;
                    if (!IsShown(control, root) || !seen.Add(text)) continue;
                    var section = control is TextBlock tb && tb.FontSize >= 16 ? null : SectionOf(control);
                    yield return new Match {
                        Page = page, Target = control, Text = text,
                        Location = string.IsNullOrEmpty(section) ? tabName : tabName + " › " + section,
                        Rank = index == 0 ? 0 : index > 0 ? 1 : 2
                    };
                }
            }
        }

        private string _lastQuery;

        private void Search() {
            var query = _box.Text?.Trim();
            _lastQuery = query;
            _results.Items.Clear();
            if (string.IsNullOrEmpty(query) || query.Length < 2) {
                _popup.IsOpen = false;
                return;
            }
            var matches = Find(query).OrderBy(x => x.Rank).Take(40).ToList();
            foreach (var match in matches) {
                _results.Items.Add(new ListBoxItem {
                    Tag = match, Padding = new Thickness(8, 4),
                    Content = new StackPanel { Children = {
                        new TextBlock { Text = match.Text, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = match.Location, Classes = { "dim" }, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis }
                    } }
                });
            }
            if (matches.Count == 0) {
                _results.Items.Add(new ListBoxItem { IsEnabled = false, Content = new TextBlock { Text = "Nothing found", Classes = { "dim" } } });
            }
            _popup.IsOpen = true;
        }

        private void Go(Match match) {
            if (match == null) return;
            _popup.IsOpen = false;
            _open(match.Page.Tab);
            // The row: for a label, the grid cells next to it are part of the same row.
            Dispatcher.UIThread.Post(() => {
                // With some room above and below, so the row lands near the middle rather than at an edge.
                var bounds = match.Target.Bounds;
                match.Target.BringIntoView(new Rect(0, -220, Math.Max(bounds.Width, 1), bounds.Height + 440));
                Highlight(match.Target);
            }, DispatcherPriority.Background);
        }

        private static void Highlight(Control target) {
            var brush = new SolidColorBrush(Platform.Appearance.TryParse(Platform.Appearance.Instance.Accent, out var c) ? c : Colors.Orange, 0.35);
            switch (target) {
                case TextBlock block: {
                    var old = block.Background;
                    block.Background = brush;
                    DispatcherTimer.RunOnce(() => block.Background = old, TimeSpan.FromSeconds(4));
                    break;
                }
                case TemplatedControl templated: {
                    var old = templated.Background;
                    templated.Background = brush;
                    DispatcherTimer.RunOnce(() => templated.Background = old, TimeSpan.FromSeconds(4));
                    break;
                }
            }
        }

        /// <summary>For screenshots: search and jump to the first match.</summary>
        public void SearchNow(string query, bool go) {
            _box.Text = query;
            _delay.Stop();
            Search();
            if (go && _results.ItemCount > 0 && ((ListBoxItem)_results.Items[0]).Tag is Match first) Go(first);
        }
    }
}
