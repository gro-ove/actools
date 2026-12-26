using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace AcManager.Avalonia.Controls {
    /// <summary>
    /// A slider with two handles for a range, like CM’s DoubleSlider (AI strength from–to). Each handle can be focused:
    /// arrows move it by SmallChange, Page Up/Down by LargeChange, Home/End to the ends. Clicking the track moves the
    /// nearer handle. The handles can’t cross: moving one past the other pushes it along.
    /// </summary>
    public sealed class RangeSlider : Panel {
        public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<RangeSlider, double>(nameof(Minimum));
        public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<RangeSlider, double>(nameof(Maximum), 100);
        public static readonly StyledProperty<double> LowerValueProperty =
                AvaloniaProperty.Register<RangeSlider, double>(nameof(LowerValue), defaultBindingMode: BindingMode.TwoWay);
        public static readonly StyledProperty<double> UpperValueProperty =
                AvaloniaProperty.Register<RangeSlider, double>(nameof(UpperValue), 100, defaultBindingMode: BindingMode.TwoWay);
        public static readonly StyledProperty<double> SmallChangeProperty = AvaloniaProperty.Register<RangeSlider, double>(nameof(SmallChange), 1);
        public static readonly StyledProperty<double> LargeChangeProperty = AvaloniaProperty.Register<RangeSlider, double>(nameof(LargeChange), 5);
        public static readonly StyledProperty<string> LowerNameProperty = AvaloniaProperty.Register<RangeSlider, string>(nameof(LowerName), "Lowest");
        public static readonly StyledProperty<string> UpperNameProperty = AvaloniaProperty.Register<RangeSlider, string>(nameof(UpperName), "Highest");
        public static readonly StyledProperty<string> UnitProperty = AvaloniaProperty.Register<RangeSlider, string>(nameof(Unit), "");

        public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
        public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
        public double LowerValue { get => GetValue(LowerValueProperty); set => SetValue(LowerValueProperty, value); }
        public double UpperValue { get => GetValue(UpperValueProperty); set => SetValue(UpperValueProperty, value); }
        public double SmallChange { get => GetValue(SmallChangeProperty); set => SetValue(SmallChangeProperty, value); }
        public double LargeChange { get => GetValue(LargeChangeProperty); set => SetValue(LargeChangeProperty, value); }
        /// <summary>Screen-reader names of the handles, e.g. “Weakest AI”; the value is added.</summary>
        public string LowerName { get => GetValue(LowerNameProperty); set => SetValue(LowerNameProperty, value); }
        public string UpperName { get => GetValue(UpperNameProperty); set => SetValue(UpperNameProperty, value); }
        public string Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

        private const double HandleSize = 20, TrackHeight = 4;

        private readonly Border _track = new Border { Height = TrackHeight, CornerRadius = new CornerRadius(2) };
        private readonly Border _range = new Border { Height = TrackHeight, CornerRadius = new CornerRadius(2) };
        private readonly Border _lower = Handle(), _upper = Handle();
        private Border _dragging;

        public RangeSlider() {
            Background = Brushes.Transparent; // the whole strip takes clicks
            Children.Add(_track);
            Children.Add(_range);
            Children.Add(_lower);
            Children.Add(_upper);
            foreach (var handle in new[] { _lower, _upper }) {
                var h = handle;
                h.KeyDown += (s, e) => OnHandleKey(h, e);
                h.GotFocus += (s, e) => UpdateLook();
                h.LostFocus += (s, e) => UpdateLook();
            }
            UpdateLook();
            UpdateNames();
        }

        private static Border Handle() => new Border {
            Width = HandleSize, Height = HandleSize, CornerRadius = new CornerRadius(HandleSize / 2),
            Focusable = true, IsTabStop = true, Cursor = new Cursor(StandardCursorType.Hand)
        };

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
            base.OnPropertyChanged(change);
            if (change.Property == LowerValueProperty || change.Property == UpperValueProperty
                    || change.Property == MinimumProperty || change.Property == MaximumProperty) {
                InvalidateArrange();
                UpdateNames();
            } else if (change.Property == LowerNameProperty || change.Property == UpperNameProperty || change.Property == UnitProperty) {
                UpdateNames();
            } else if (change.Property == IsEnabledProperty) {
                UpdateLook();
            }
        }

        private void UpdateNames() {
            AutomationProperties.SetName(_lower, $"{LowerName} {LowerValue:0.#}{Unit}");
            AutomationProperties.SetName(_upper, $"{UpperName} {UpperValue:0.#}{Unit}");
            ToolTip.SetTip(_lower, $"{LowerName}: {LowerValue:0.#}{Unit}");
            ToolTip.SetTip(_upper, $"{UpperName}: {UpperValue:0.#}{Unit}");
        }

        private void UpdateLook() {
            var accent = Platform.Appearance.AccentBrush;
            _track.Background = Platform.Appearance.Brush("CmDimTextBrush");
            _track.Opacity = 0.5;
            _range.Background = accent;
            foreach (var h in new[] { _lower, _upper }) {
                h.Background = accent;
                h.BorderBrush = Brushes.White;
                h.BorderThickness = new Thickness(h.IsFocused ? 2 : 0);
            }
            Opacity = IsEffectivelyEnabled ? 1 : 0.5;
        }

        protected override Size MeasureOverride(Size availableSize) {
            foreach (var child in Children) child.Measure(availableSize);
            return new Size(double.IsInfinity(availableSize.Width) ? 160 : availableSize.Width, HandleSize + 4);
        }

        private double Span(Size size) => Math.Max(1, size.Width - HandleSize);

        private double ToX(double value, Size size) {
            var range = Maximum - Minimum;
            var t = range <= 0 ? 0 : (Math.Max(Minimum, Math.Min(Maximum, value)) - Minimum) / range;
            return HandleSize / 2 + t * Span(size);
        }

        private double FromX(double x, Size size) {
            var t = Math.Max(0, Math.Min(1, (x - HandleSize / 2) / Span(size)));
            var value = Minimum + t * (Maximum - Minimum);
            var step = SmallChange > 0 ? SmallChange : 1;
            return Math.Round(value / step) * step;
        }

        protected override Size ArrangeOverride(Size finalSize) {
            var cy = finalSize.Height / 2;
            var x0 = ToX(LowerValue, finalSize);
            var x1 = ToX(UpperValue, finalSize);
            _track.Arrange(new Rect(HandleSize / 2, cy - TrackHeight / 2, Span(finalSize), TrackHeight));
            _range.Arrange(new Rect(x0, cy - TrackHeight / 2, Math.Max(0, x1 - x0), TrackHeight));
            _lower.Arrange(new Rect(x0 - HandleSize / 2, cy - HandleSize / 2, HandleSize, HandleSize));
            _upper.Arrange(new Rect(x1 - HandleSize / 2, cy - HandleSize / 2, HandleSize, HandleSize));
            return finalSize;
        }

        private void Set(Border handle, double value) {
            value = Math.Max(Minimum, Math.Min(Maximum, value));
            if (handle == _lower) {
                if (value > UpperValue) UpperValue = value;
                LowerValue = value;
            } else {
                if (value < LowerValue) LowerValue = value;
                UpperValue = value;
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e) {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var x = e.GetPosition(this).X;
            var d0 = Math.Abs(x - ToX(LowerValue, Bounds.Size));
            var d1 = Math.Abs(x - ToX(UpperValue, Bounds.Size));
            // When both handles sit together, the side clicked decides which one moves.
            _dragging = Math.Abs(d0 - d1) < 0.5 ? (x > ToX(UpperValue, Bounds.Size) ? _upper : _lower) : d0 < d1 ? _lower : _upper;
            _dragging.Focus();
            Set(_dragging, FromX(x, Bounds.Size));
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e) {
            base.OnPointerMoved(e);
            if (_dragging == null) return;
            Set(_dragging, FromX(e.GetPosition(this).X, Bounds.Size));
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e) {
            base.OnPointerReleased(e);
            if (_dragging == null) return;
            _dragging = null;
            e.Pointer.Capture(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) {
            base.OnPointerCaptureLost(e);
            _dragging = null;
        }

        private void OnHandleKey(Border handle, KeyEventArgs e) {
            var value = handle == _lower ? LowerValue : UpperValue;
            switch (e.Key) {
                case Key.Left:
                case Key.Down:
                    value -= SmallChange;
                    break;
                case Key.Right:
                case Key.Up:
                    value += SmallChange;
                    break;
                case Key.PageDown:
                    value -= LargeChange;
                    break;
                case Key.PageUp:
                    value += LargeChange;
                    break;
                case Key.Home:
                    value = Minimum;
                    break;
                case Key.End:
                    value = Maximum;
                    break;
                default:
                    return;
            }
            Set(handle, value);
            e.Handled = true;
        }
    }
}
