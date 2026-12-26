using System.Diagnostics;
using System.Globalization;

namespace System.Windows {
    public struct Point : IFormattable {
        public Point(double x, double y) {
            X = x;
            Y = y;
        }

        public double X { get; set; }
        public double Y { get; set; }

        /// <summary>Same format as WPF: “x,y” (invariant culture).</summary>
        public static Point Parse(string source) {
            var parts = source.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) throw new FormatException($"Invalid point: {source}");
            return new Point(double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        public override string ToString() => ToString(null, null);

        public string ToString(IFormatProvider provider) => ToString(null, provider);

        public string ToString(string format, IFormatProvider provider) {
            // WPF uses ';' as the separator when the culture’s decimal separator is a comma.
            var separator = NumberFormatInfo.GetInstance(provider).NumberDecimalSeparator == "," ? ";" : ",";
            return X.ToString(format, provider) + separator + Y.ToString(format, provider);
        }

        public static bool operator ==(Point a, Point b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(Point a, Point b) => !(a == b);
        public override bool Equals(object obj) => obj is Point p && p == this;
        public override int GetHashCode() => HashCode.Combine(X, Y);
    }

    public struct Size {
        public Size(double width, double height) {
            Width = width;
            Height = height;
        }

        public double Width { get; set; }
        public double Height { get; set; }
        public static Size Empty => new Size(double.NegativeInfinity, double.NegativeInfinity);
        public bool IsEmpty => Width < 0;
    }

    public struct Rect {
        public Rect(double x, double y, double width, double height) {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Left => X;
        public double Top => Y;
        public double Right => X + Width;
        public double Bottom => Y + Height;

        public static Rect Empty => new Rect(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        public bool IsEmpty => Width < 0;

        /// <summary>“x,y,width,height” (WPF also accepts spaces or semicolons as separators, and “Empty”).</summary>
        public static Rect Parse(string source) {
            if (source.Trim() == "Empty") return Empty;
            var parts = source.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4) throw new FormatException($"Invalid rect: {source}");
            var c = Globalization.CultureInfo.InvariantCulture;
            return new Rect(double.Parse(parts[0], c), double.Parse(parts[1], c), double.Parse(parts[2], c), double.Parse(parts[3], c));
        }

        public string ToString(IFormatProvider provider) {
            if (IsEmpty) return "Empty";
            var separator = provider is Globalization.CultureInfo ci && ci.NumberFormat.NumberDecimalSeparator == "," ? ";" : ",";
            return string.Join(separator, X.ToString(provider), Y.ToString(provider), Width.ToString(provider), Height.ToString(provider));
        }

        public override string ToString() => ToString(Globalization.CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// Linux stand-in for WPF’s Clipboard (text only). The UI sets <see cref="Provider"/>; without one, wl-copy/wl-paste
    /// (Wayland) or xclip (X11) are used when installed.
    /// </summary>
    public static class Clipboard {
        public interface IClipboardProvider {
            void SetText(string text);
            string GetText();
        }

        public static IClipboardProvider Provider { get; set; }

        public static void SetText(string text) {
            if (Provider != null) {
                Provider.SetText(text);
                return;
            }

            var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null;
            Run(wayland ? "wl-copy" : "xclip", wayland ? "" : "-selection clipboard", text);
        }

        public static string GetText() {
            if (Provider != null) return Provider.GetText();
            var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null;
            return Run(wayland ? "wl-paste" : "xclip", wayland ? "--no-newline" : "-selection clipboard -o", null) ?? "";
        }

        public static bool ContainsText() => !string.IsNullOrEmpty(GetText());

        private static string Run(string command, string args, string input) {
            using var process = Process.Start(new ProcessStartInfo(command, args) {
                UseShellExecute = false,
                RedirectStandardInput = input != null,
                RedirectStandardOutput = input == null,
            }) ?? throw new InvalidOperationException($"Can’t run {command}");
            if (input != null) {
                process.StandardInput.Write(input);
                process.StandardInput.Close();
                process.WaitForExit(2000);
                return null;
            }
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(2000);
            return output;
        }
    }

    /// <summary>
    /// Linux stand-in for WPF’s MessageBox. The Linux UI layer sets <see cref="Handler"/> to show a real dialog;
    /// otherwise the message goes to stderr and the default answer is returned.
    /// </summary>
    public static class MessageBox {
        public static Func<string, string, MessageBoxButton, MessageBoxImage, MessageBoxResult> Handler { get; set; }

        public static MessageBoxResult Show(string text) => Show(text, "", MessageBoxButton.OK, MessageBoxImage.None);

        public static MessageBoxResult Show(string text, string caption) => Show(text, caption, MessageBoxButton.OK, MessageBoxImage.None);

        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button) => Show(text, caption, button, MessageBoxImage.None);

        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button, MessageBoxImage icon) {
            if (Handler != null) return Handler(text, caption, button, icon);
            Console.Error.WriteLine($"{caption}: {text}");
            return button == MessageBoxButton.OK || button == MessageBoxButton.OKCancel ? MessageBoxResult.OK : MessageBoxResult.No;
        }
    }
}

namespace System.Windows.Data {
    public interface IValueConverter {
        object Convert(object value, Type targetType, object parameter, CultureInfo culture);
        object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture);
    }

    public interface IMultiValueConverter {
        object Convert(object[] values, Type targetType, object parameter, CultureInfo culture);
        object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture);
    }

    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class ValueConversionAttribute : Attribute {
        public ValueConversionAttribute(Type sourceType, Type targetType) {
            SourceType = sourceType;
            TargetType = targetType;
        }

        public Type SourceType { get; }
        public Type TargetType { get; }
        public Type ParameterType { get; set; }
    }

    public static class Binding {
        public static readonly object DoNothing = new object();
    }
}

namespace System.Windows.Media {
    /// <summary>Linux stand-in; there is no WPF rendering to tune.</summary>
    public enum BitmapScalingMode {
        Unspecified = 0,
        LowQuality = 1,
        HighQuality = 2,
        Linear = 1,
        Fant = 2,
        NearestNeighbor = 3
    }
}
