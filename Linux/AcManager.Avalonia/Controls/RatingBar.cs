using System;
using AcManager.Tools.AcObjectsNew;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// CM’s favourite mark and 1–5 star rating for an item (kept in CM’s Ratings.data, as on Windows; the lists can
    /// be filtered with “fav+” and “rating>3”). Clicking the current rating again clears it. Each mark is a button:
    /// Tab reaches it, Enter or Space sets it, and screen readers hear its state.
    /// </summary>
    public sealed class RatingBar : StackPanel {
        private static IBrush On => Platform.Appearance.AccentBrush;
        private static IBrush Off => Platform.Appearance.Brush("CmDimTextBrush");

        private readonly Button _heart = Glyph("♥", "Favourite");
        private readonly Button[] _stars = new Button[5];
        private AcObjectNew _target;

        public RatingBar() {
            Orientation = Orientation.Horizontal;
            Spacing = 2;
            _heart.Margin = new global::Avalonia.Thickness(0, 0, 10, 0);
            _heart.Click += (s, e) => {
                if (_target != null) _target.IsFavourite = !_target.IsFavourite;
                e.Handled = true;
            };
            Children.Add(_heart);
            for (var i = 0; i < 5; i++) {
                var value = i + 1;
                var star = _stars[i] = Glyph("★", $"Rate {value} of 5");
                star.Click += (s, e) => {
                    if (_target != null) _target.Rating = Math.Abs((_target.Rating ?? 0) - value) < 0.1 ? (double?)null : value;
                    e.Handled = true;
                };
                Children.Add(star);
            }
            DataContextChanged += (s, e) => SetTarget(DataContext as AcObjectNew);
        }

        private static Button Glyph(string text, string tip) {
            var button = new Button {
                Content = new TextBlock { Text = text, FontSize = 17 },
                VerticalAlignment = VerticalAlignment.Center
            };
            button.Classes.Add("glyph");
            ToolTip.SetTip(button, tip);
            return button;
        }

        private void SetTarget(AcObjectNew target) {
            if (_target != null) _target.PropertyChanged -= OnTargetChanged;
            _target = target;
            if (_target != null) _target.PropertyChanged += OnTargetChanged;
            UpdateView();
        }

        private void OnTargetChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
            if (e.PropertyName == nameof(AcObjectNew.Rating) || e.PropertyName == nameof(AcObjectNew.IsFavourite)) UpdateView();
        }

        private void UpdateView() {
            var favourite = _target?.IsFavourite == true;
            ((TextBlock)_heart.Content).Foreground = favourite ? On : Off;
            AutomationProperties.SetName(_heart, favourite ? "Favourite (on)" : "Favourite (off)");
            var rating = _target?.Rating ?? 0;
            for (var i = 0; i < 5; i++) {
                ((TextBlock)_stars[i].Content).Foreground = rating >= i + 0.5 ? On : Off;
                AutomationProperties.SetName(_stars[i], Math.Abs(rating - (i + 1)) < 0.1
                        ? $"Rated {i + 1} of 5 (press to clear)" : $"Rate {i + 1} of 5");
            }
        }
    }
}
