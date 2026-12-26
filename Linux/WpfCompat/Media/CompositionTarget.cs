using System.Diagnostics;
using System.Windows.Threading;

namespace System.Windows.Media {
    public class RenderingEventArgs : EventArgs {
        public RenderingEventArgs(TimeSpan renderingTime) {
            RenderingTime = renderingTime;
        }

        public TimeSpan RenderingTime { get; }
    }

    /// <summary>
    /// Linux stand-in for WPF’s per-frame event. By default it ticks at about 60 Hz on the main dispatcher while anyone
    /// listens; the Linux UI can call <see cref="RaiseRendering"/> from its own frame loop and set <see cref="UseOwnTimer"/>
    /// to false.
    /// </summary>
    public static class CompositionTarget {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static EventHandler _rendering;
        private static DispatcherTimer _timer;

        public static bool UseOwnTimer { get; set; } = true;

        public static event EventHandler Rendering {
            add {
                _rendering += value;
                if (UseOwnTimer && _timer == null) {
                    _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000d / 60) };
                    _timer.Tick += (s, e) => RaiseRendering(Clock.Elapsed);
                    _timer.Start();
                }
            }
            remove {
                _rendering -= value;
                if (_rendering == null && _timer != null) {
                    _timer.Stop();
                    _timer = null;
                }
            }
        }

        public static void RaiseRendering(TimeSpan renderingTime) {
            _rendering?.Invoke(null, new RenderingEventArgs(renderingTime));
        }
    }

    public sealed class SolidColorBrush : Freezable {
        public SolidColorBrush() { }

        public SolidColorBrush(Color color) {
            Color = color;
        }

        public Color Color { get; set; }
    }
}
