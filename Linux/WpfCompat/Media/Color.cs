using System.Globalization;

namespace System.Windows.Media {
    /// <summary>Linux stand-in for WPF’s sRGB Color struct (8 bits per channel). Like WPF’s, it has a type converter, so
    /// JSON (CM’s cm_skin.json, for example) stores it as “#AARRGGBB”.</summary>
    [ComponentModel.TypeConverter(typeof(ColorTypeConverter))]
    public struct Color : IEquatable<Color>, IFormattable {
        public byte A { get; set; }
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }

        public float ScA {
            get => A / 255f;
            set => A = (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255f);
        }

        public static Color FromArgb(byte a, byte r, byte g, byte b) => new Color { A = a, R = r, G = g, B = b };

        public static Color FromRgb(byte r, byte g, byte b) => FromArgb(255, r, g, b);

        public static Color FromScRgb(float a, float r, float g, float b) {
            byte C(float v) => (byte)Math.Round(Math.Clamp(v, 0f, 1f) * 255f);
            return FromArgb(C(a), C(r), C(g), C(b));
        }

        public bool Equals(Color other) => A == other.A && R == other.R && G == other.G && B == other.B;

        public override bool Equals(object obj) => obj is Color c && Equals(c);

        public override int GetHashCode() => (A << 24) | (R << 16) | (G << 8) | B;

        public static bool operator ==(Color a, Color b) => a.Equals(b);

        public static bool operator !=(Color a, Color b) => !a.Equals(b);

        public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

        public string ToString(IFormatProvider provider) => ToString();

        public string ToString(string format, IFormatProvider formatProvider) => ToString();
    }

    public static class Colors {
        public static Color Transparent => Color.FromArgb(0, 255, 255, 255);
        public static Color Black => Color.FromRgb(0, 0, 0);
        public static Color White => Color.FromRgb(255, 255, 255);
        public static Color Red => Color.FromRgb(255, 0, 0);
        public static Color Green => Color.FromRgb(0, 128, 0);
        public static Color Lime => Color.FromRgb(0, 255, 0);
        public static Color Blue => Color.FromRgb(0, 0, 255);
        public static Color Yellow => Color.FromRgb(255, 255, 0);
        public static Color Orange => Color.FromRgb(255, 165, 0);
        public static Color Gray => Color.FromRgb(128, 128, 128);
        public static Color Silver => Color.FromRgb(192, 192, 192);
        public static Color Cyan => Color.FromRgb(0, 255, 255);
        public static Color Magenta => Color.FromRgb(255, 0, 255);
        public static Color DarkRed => Color.FromRgb(139, 0, 0);
    }

    /// <summary>Parses the colour strings WPF accepts in data: “#RGB”, “#ARGB”, “#RRGGBB”, “#AARRGGBB”.</summary>
    public static class ColorConverter {
        public static object ConvertFromString(string value) {
            if (string.IsNullOrWhiteSpace(value)) throw new FormatException("Empty colour");
            var s = value.Trim();
            if (s[0] != '#') {
                var property = typeof(Colors).GetProperty(s, Reflection.BindingFlags.Public | Reflection.BindingFlags.Static
                        | Reflection.BindingFlags.IgnoreCase);
                if (property != null) return property.GetValue(null);
                throw new FormatException($"Unknown colour: {value}");
            }

            s = s.Substring(1);
            if (s.Length == 3 || s.Length == 4) {
                var expanded = "";
                foreach (var c in s) expanded += new string(c, 2);
                s = expanded;
            }
            if (s.Length == 6) s = "FF" + s;
            if (s.Length != 8) throw new FormatException($"Invalid colour: {value}");

            var v = uint.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }
    }

    /// <summary>WPF’s ColorConverter as a type converter: “#AARRGGBB” both ways.</summary>
    public sealed class ColorTypeConverter : ComponentModel.TypeConverter {
        public override bool CanConvertFrom(ComponentModel.ITypeDescriptorContext context, Type sourceType)
            => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override bool CanConvertTo(ComponentModel.ITypeDescriptorContext context, Type destinationType)
            => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

        public override object ConvertFrom(ComponentModel.ITypeDescriptorContext context, CultureInfo culture, object value)
            => value is string s ? ColorConverter.ConvertFromString(s) : base.ConvertFrom(context, culture, value);

        public override object ConvertTo(ComponentModel.ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
            => destinationType == typeof(string) && value is Color c ? c.ToString() : base.ConvertTo(context, culture, value, destinationType);
    }
}
