using System;
using System.Globalization;
using AcManager.Tools.Helpers;

namespace AcManager.Avalonia.Platform {
    /// <summary>
    /// CM’s unit settings (SettingsHolder.Common, shared with CM on Windows): temperature in °C, °F or both, and
    /// 12-hour time. Imperial units only change the wind speed in CM, which the Linux Quick Drive doesn’t show yet.
    /// </summary>
    public static class Units {
        public static string Temperature(double celsius) {
            var f = celsius * 9d / 5d + 32d;
            switch (SettingsHolder.Common.TemperatureUnitMode) {
                case TemperatureUnitMode.Fahrenheit:
                    return $"{f:F0} °F";
                case TemperatureUnitMode.Both:
                    return $"{celsius:F0} °C ({f:F0} °F)";
                default:
                    return $"{celsius:F0} °C";
            }
        }

        /// <summary>Time of day from seconds since midnight.</summary>
        public static string TimeOfDay(double seconds) {
            var time = TimeSpan.FromSeconds(seconds);
            return SettingsHolder.Common.Use12HrTimeFormat
                    ? DateTime.Today.Add(time).ToString("h:mm tt", CultureInfo.InvariantCulture)
                    : time.ToString(@"hh\:mm");
        }
    }
}
