using System;
using System.Windows;
using System.Windows.Interop;
using FirstFloor.ModernUI.Helpers;
using FirstFloor.ModernUI.Win32;

namespace FirstFloor.ModernUI.Windows.Controls {
    /// <summary>
    /// Window corners: on Windows 11 the corners are handled by DWM (DWMWA_WINDOW_CORNER_PREFERENCE);
    /// Windows 10 and earlier keep square corners. Maximized windows turn square automatically.
    /// </summary>
    public abstract partial class DpiAwareWindow {
        /// <summary>
        /// Global switch. Set to false to disable the corner logic completely (falls back to system default).
        /// </summary>
        public static bool OptionRoundedCorners = true;

        public static readonly DependencyProperty RoundCornersProperty = DependencyProperty.Register(nameof(RoundCorners),
                typeof(bool), typeof(DpiAwareWindow), new PropertyMetadata(true, OnRoundCornersChanged));

        /// <summary>
        /// Whether this window uses rounded corners. Defaults to true; whether it takes effect
        /// still depends on the OS support.
        /// </summary>
        public bool RoundCorners {
            get => (bool)GetValue(RoundCornersProperty);
            set => SetValue(RoundCornersProperty, value);
        }

        private static void OnRoundCornersChanged(DependencyObject o, DependencyPropertyChangedEventArgs e) {
            ((DpiAwareWindow)o).ApplyWindowCorners();
        }

        /// <summary>
        /// Called from DpiAwareWindow.Dpi.cs OnSourceInitialized(), after the HWND has been created.
        /// </summary>
        private void ApplyWindowCorners() {
            if (!OptionRoundedCorners) return;

            try {
                var handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero) return;

                // Do nothing on Windows 10: the attribute does not exist there and the call only
                // returns E_INVALIDARG; square corners are what Windows 10 looks like anyway.
                if (!WindowsVersionHelper.IsWindows11OrGreater) return;

                var preference = (int)(RoundCorners
                        ? NativeMethods.DwmWindowCornerPreference.Round
                        : NativeMethods.DwmWindowCornerPreference.DoNotRound);

                var result = NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DwmwaWindowCornerPreference,
                        ref preference, sizeof(int));
                if (result != NativeMethods.SOk) {
                    Helpers.Logging.Warning($"Cannot set window corner preference: 0x{result:X8}");
                }
            } catch (Exception e) {
                Helpers.Logging.Warning(e);
            }
        }
    }
}
