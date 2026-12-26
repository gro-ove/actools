using System;
using System.Globalization;
using JetBrains.Annotations;

namespace AcTools.Utils.Helpers {
    public static class ObjectExtension {
        /*public static T If<T>(this T input, bool condition, Func<T, T> c) {
            return condition ? c(input) : input;
        }

        public static T DoIf<T>(this T input, bool condition, Action<T> c) {
            if (condition) c(input);
            return input;
        }

        public static T If<T>(this T input, Func<bool> condition, Func<T, T> c) {
            return condition() ? c(input) : input;
        }

        public static T If<T>(this T input, Func<bool> condition, Action<T> c) {
            if (condition()) c(input);
            return input;
        }

        public static T If<T>(this T input, Func<T, bool> condition, Func<T, T> c) {
            return condition(input) ? c(input) : input;
        }

        public static T If<T>(this T input, Func<T, bool> condition, Action<T> c) {
            if (condition(input)) c(input);
            return input;
        }

        public static TOutput With<TInput, TOutput>(this TInput input, Func<TInput, TOutput> fn) {
            return fn(input);
        }*/

        public static void Swap<T>(ref T a, ref T b) {
            var c = a;
            a = b;
            b = c;
        }

        [Pure]
        public static string ToInvariantString(this float o) {
#if LINUX
            // .NET Framework’s default for float is G7; .NET (Core) gives the shortest round-trip text instead.
            return o.ToString("G7", CultureInfo.InvariantCulture);
#else
            return o.ToString(CultureInfo.InvariantCulture);
#endif
        }

        [Pure]
        public static string ToInvariantString(this double o) {
#if LINUX
            // .NET Framework’s default for double is G15 (4.6, not 4.6000000000000005 as .NET (Core) writes it).
            return o.ToString("G15", CultureInfo.InvariantCulture);
#else
            return o.ToString(CultureInfo.InvariantCulture);
#endif
        }
        [Pure]
        public static string ToInvariantString(this int o) {
            return o.ToString(CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString(this uint o) {
            return o.ToString(CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString(this short o) {
            return o.ToString(CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString(this char o) {
            return o.ToString(CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString(this ushort o) {
            return o.ToString(CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString(this TimeSpan o) {
            return o.ToString(null, CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString(this DateTime o) {
            return o.ToString(null, CultureInfo.InvariantCulture);
        }

        [Pure]
        public static string ToInvariantString([NotNull] this object o) {
            if (o == null) throw new ArgumentNullException(nameof(o));
            switch (o) {
                case string r:
                    return r;
                case double d:
                    return d.ToInvariantString();
                case float f:
                    return f.ToInvariantString();
                case int i:
                    return i.ToInvariantString();
                case uint u:
                    return u.ToInvariantString();
                case short h:
                    return h.ToInvariantString();
                case ushort u:
                    return u.ToInvariantString();
                case TimeSpan u:
                    return u.ToInvariantString();
                case DateTime u:
                    return u.ToInvariantString();
                default:
                    return o.ToString();
            }
        }
    }
}