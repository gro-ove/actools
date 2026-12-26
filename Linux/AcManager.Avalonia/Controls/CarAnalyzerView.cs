using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using AcManager.Avalonia.ContentTools;
using AcManager.ContentRepair;
using AcManager.Tools.Helpers;
using AcManager.Tools.Objects;
using AcManager.Tools.SemiGui;
using AcTools.Utils.Helpers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Platform;
using FirstFloor.ModernUI.Windows.Converters;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s car analyzer (Content tools → Analyze cars, or the cars list’s “Analyze” batch action): every selected car is run
    /// through CM’s content repairs (AcManager.ContentRepair and the UI-side repairs, compiled as they are); cars with issues
    /// are listed with CM’s descriptions and fixes. In rating mode (CM’s “rate cars” setting), CM’s grades too: LODs,
    /// triangles, COCKPIT_HR/LR, skins’ size and data similar to other cars.
    /// </summary>
    public sealed class CarAnalyzerView : DockPanel {
        private readonly IReadOnlyList<CarObject> _cars;
        private readonly bool _models, _rating, _allowEmpty;
        private readonly ListBox _list = new ListBox { Width = 260 };
        private readonly DockPanel _details = new DockPanel();
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private CarAnalyzerModel.BrokenDetails _shown;
        private bool _warned;

        internal List<CarAnalyzerModel.BrokenDetails> Found { get; private set; }
        internal bool Loaded { get; private set; }

        /// <param name="cars">Cars to check.</param>
        /// <param name="models">Check models too (CM’s BatchAction_AnalyzeCar.CheckModels).</param>
        /// <param name="allowEmpty">List cars without issues (CM does for a single car).</param>
        public CarAnalyzerView(IReadOnlyList<CarObject> cars, bool models, bool allowEmpty, Action close) {
            _cars = cars;
            _models = models;
            _allowEmpty = allowEmpty;
            _rating = SettingsHolder.Content.RateCars;

            var top = new StackPanel {
                Children = {
                    new TextBlock { Text = "Analyze cars", FontSize = 20, FontWeight = FontWeight.SemiBold },
                    new TextBlock {
                        Text = "CM’s checks for common issues" + (models ? ", models included" : "") + (_rating ? ", with ratings" : "")
                                + ". Fixes change the car’s files (data fixes pack data.acd again, keeping a backup in the Recycle Bin).",
                        Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8)
                    }
                }
            };
            SetDock(top, Dock.Top);
            Children.Add(top);

            var closeButton = new Button { Content = "Close" };
            closeButton.Click += (s, e) => close();
            var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            SetDock(closeButton, Dock.Right);
            bottom.Children.Add(closeButton);
            bottom.Children.Add(_status);
            SetDock(bottom, Dock.Bottom);
            Children.Add(bottom);

            SetDock(_list, Dock.Left);
            Children.Add(_list);
            _list.SelectionChanged += (s, e) => Show((_list.SelectedItem as ListBoxItem)?.Tag as CarAnalyzerModel.BrokenDetails);
            Children.Add(new ScrollViewer { Content = _details, Margin = new Thickness(16, 0, 0, 0) });

            AttachedToVisualTree += async (s, e) => {
                if (Found == null) await LoadAsync();
            };
        }

        private async Task LoadAsync() {
            Found = new List<CarAnalyzerModel.BrokenDetails>();
            for (var i = 0; i < _cars.Count; i++) {
                var car = _cars[i];
                _status.Text = $"Checking {car.DisplayName} ({i + 1}/{_cars.Count})…";
                try {
                    var details = await CarAnalyzerModel.GetDetailsAsync(car, _models, _allowEmpty, _rating);
                    if (details != null) Found.Add(details);
                } catch (Exception e) {
                    NonfatalError.Notify($"Can’t check {car.DisplayName}", e);
                }
            }

            foreach (var details in Found) {
                details.PropertyChanged += OnDetailsChanged;
                details.Aspects.CollectionChanged += OnAspectsChanged;
            }

            RefreshList();
            _status.Text = Found.Count == 0
                    ? $"Nothing found: {PluralizingConverter.PluralizeExt(_cars.Count, "{0} car")} checked."
                    : $"{PluralizingConverter.PluralizeExt(_cars.Count, "{0} car")} checked, {PluralizingConverter.PluralizeExt(Found.Count, "{0} car")} with something to look at.";
            if (Found.Count == 0) {
                _details.Children.Clear();
                _details.Children.Add(new TextBlock {
                    Text = "No issues found." + (_models ? "" : " Models weren’t checked."), FontSize = 16, Margin = new Thickness(0, 8)
                });
            }
            Loaded = true;
        }

        private void OnDetailsChanged(object sender, PropertyChangedEventArgs e) {
            Dispatcher.UIThread.Post(() => {
                if (e.PropertyName == nameof(CarAnalyzerModel.BrokenDetails.LeftUnsolved)) RefreshListCounts();
                if (sender == _shown) Show(_shown);
            });
        }

        private void OnAspectsChanged(object sender, NotifyCollectionChangedEventArgs e) {
            Dispatcher.UIThread.Post(() => {
                if (_shown != null && sender == _shown.Aspects) Show(_shown);
            });
        }

        private void RefreshList() {
            var selected = _shown;
            _list.ItemsSource = Found.Select(x => new ListBoxItem { Tag = x, Content = ListRow(x) }).ToList();
            var index = selected == null ? 0 : Found.IndexOf(selected);
            if (Found.Count > 0) _list.SelectedIndex = Math.Max(index, 0);
        }

        private void RefreshListCounts() {
            foreach (var item in _list.Items.OfType<ListBoxItem>()) {
                item.Content = ListRow((CarAnalyzerModel.BrokenDetails)item.Tag);
            }
        }

        private static Control ListRow(CarAnalyzerModel.BrokenDetails details) {
            var row = new DockPanel();
            var count = new TextBlock { Text = details.LeftUnsolved.ToString(), Opacity = 0.7, Margin = new Thickness(8, 0, 0, 0) };
            SetDock(count, Dock.Right);
            row.Children.Add(count);
            row.Children.Add(new TextBlock { Text = details.Car.DisplayName, TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        }

        // CM’s RatingToColorConverter and RatingToTextConverter.
        private static Color RatingColor(double? level) {
            if (!level.HasValue) return Colors.DarkCyan;
            if (level >= 4.8d) return Colors.LimeGreen;
            if (level >= 3.8d) return Colors.Yellow;
            if (level >= 2.8d) return Colors.Orange;
            if (level >= 1.8d) return Colors.OrangeRed;
            if (level >= 0.8d) return Colors.Red;
            return Colors.SaddleBrown;
        }

        internal static string RatingText(double? level) {
            if (!level.HasValue) return "i";
            if (level >= 5.5d) return "A+";
            if (level >= 5d) return "A";
            if (level >= 4.8d) return "A−";
            if (level >= 4.5d) return "B+";
            if (level >= 4d) return "B";
            if (level >= 3.8d) return "B−";
            if (level >= 3.5d) return "C+";
            if (level >= 3d) return "C";
            if (level >= 2.8d) return "C−";
            if (level >= 2.5d) return "D+";
            if (level >= 2d) return "D";
            if (level >= 1.8d) return "D−";
            if (level >= 1.5d) return "E+";
            if (level >= 1d) return "E";
            if (level >= 0.8d) return "E−";
            if (level >= 0.2d) return "F";
            return "F−";
        }

        private static Button ToolButton(string label, Action click, string tip = null) {
            var button = new Button { Content = label };
            if (tip != null) ToolTip.SetTip(button, tip);
            button.Click += (s, e) => click();
            return button;
        }

        private void Show(CarAnalyzerModel.BrokenDetails details) {
            _shown = details;
            _details.Children.Clear();
            if (details == null) return;

            var car = details.Car;
            var tools = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            tools.Children.Add(ToolButton("Reload", () => details.ReloadCommand.ExecuteAsync().Ignore(), "Check this car again (models included)"));
            tools.Children.Add(ToolButton("Folder", () => car.ViewInExplorer()));
            tools.Children.Add(ToolButton("Replace sound…", () => AcManager.Tools.CarSoundReplacer.Replace(car).Ignore(),
                    "Take the sound from another car (CM’s “Replace sound”)"));
            foreach (var b in tools.Children.OfType<Button>()) b.Margin = new Thickness(0, 0, 8, 0);
            SetDock(tools, Dock.Bottom);
            _details.Children.Add(tools);

            var stack = new StackPanel { Spacing = 6 };
            stack.Children.Add(new TextBlock { Text = car.DisplayName, FontSize = 18, FontWeight = FontWeight.SemiBold });

            if (details.RatingMode) {
                var ratings = details.Ratings;
                if (details.RatingLoading || ratings == null) {
                    stack.Children.Add(new TextBlock { Text = "Collecting ratings…", Opacity = 0.7 });
                } else {
                    foreach (var rating in ratings) {
                        stack.Children.Add(RatingRow(rating));
                    }
                }
            }

            stack.Children.Add(new TextBlock {
                Text = PluralizingConverter.PluralizeExt(details.LeftUnsolved, "{0} unsolved {issue}:"), Opacity = 0.7, Margin = new Thickness(0, 8, 0, 0)
            });

            foreach (var aspect in details.Aspects.Where(x => !x.IsHidden)) {
                stack.Children.Add(AspectRow(details, aspect));
            }

            _details.Children.Add(stack);
        }

        private static Control RatingRow(CarAnalyzerModel.RatingEntry rating) {
            var row = new DockPanel { Margin = new Thickness(0, 2) };
            var badge = new Border {
                Width = 32, Height = 24, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(RatingColor(rating.Rate)),
                Child = new TextBlock {
                    Text = RatingText(rating.Rate), Foreground = Brushes.Black, FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            if (rating.Rate.HasValue) ToolTip.SetTip(badge, $"{rating.Rate:F1}/5.0");
            SetDock(badge, Dock.Left);
            row.Children.Add(badge);
            if (rating.InformationMsg != null) {
                var more = ToolButton("More", () => rating.ShowInformationCommand.Execute());
                more.VerticalAlignment = VerticalAlignment.Top;
                SetDock(more, Dock.Right);
                row.Children.Add(more);
            }
            row.Children.Add(new StackPanel {
                Children = {
                    new TextBlock { Text = rating.Message, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = rating.Details ?? "", Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap }
                }
            });
            return row;
        }

        private Control AspectRow(CarAnalyzerModel.BrokenDetails details, ContentRepairSuggestion aspect) {
            var fixes = new StackPanel { Spacing = 4, Margin = new Thickness(12, 0, 0, 0), IsEnabled = !aspect.IsSolved };
            foreach (var fix in aspect.Fixes) {
                fixes.Children.Add(ToolButton(fix.FixCaption ?? "Fix it", () => Fix(details, fix)));
            }
            fixes.Children.Add(ToolButton("Hide", () => aspect.HideCommand.Execute()));

            var header = new DockPanel();
            var category = new TextBlock { Text = BbCodeText.Strip(aspect.Category ?? ""), Opacity = 0.6, FontSize = 12, Margin = new Thickness(8, 0, 0, 0) };
            SetDock(category, Dock.Right);
            header.Children.Add(category);
            var name = new TextBlock {
                Text = BbCodeText.Strip(aspect.DisplayName ?? "") + (aspect.IsSolved ? " (solved)" : ""), FontWeight = FontWeight.Bold,
                TextWrapping = TextWrapping.Wrap
            };
            if (aspect.IsCritical && !aspect.IsSolved) name.Foreground = Brushes.OrangeRed;
            header.Children.Add(name);

            var row = new DockPanel { Margin = new Thickness(0, 6), Opacity = aspect.IsSolved ? 0.5 : 1d };
            SetDock(fixes, Dock.Right);
            row.Children.Add(fixes);
            row.Children.Add(new StackPanel {
                Children = {
                    header,
                    new TextBlock { Text = BbCodeText.Strip(aspect.Description ?? ""), Opacity = 0.75, FontSize = 12, TextWrapping = TextWrapping.Wrap }
                }
            });
            return new Border {
                Child = row, Padding = new Thickness(8), BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80))
            };
        }

        // CM’s OnFixButtonClick: one warning about data changes (the car’s data might be packed again) per session of the tool.
        private void Fix(CarAnalyzerModel.BrokenDetails details, ContentRepairSuggestionFix fix) {
            if (fix.AffectsData && !_warned) {
                if (!DataUpdateWarning.Warn(details.Car)) return;
                _warned = true;
            }
            fix.FixCommand.ExecuteAsync().Ignore();
        }

        /// <summary>For tests: apply the first fix of the first aspect with this name (or whose name contains it).</summary>
        internal async Task<bool> FixByNameAsync(string name) {
            foreach (var details in Found) {
                var aspect = details.Aspects.FirstOrDefault(x => string.Equals(x.DisplayName, name, StringComparison.OrdinalIgnoreCase))
                        ?? details.Aspects.FirstOrDefault(x => x.DisplayName?.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);
                if (aspect != null) {
                    _warned = true;
                    await aspect.Fixes[0].FixCommand.ExecuteAsync();
                    return aspect.IsSolved;
                }
            }
            return false;
        }
    }
}
