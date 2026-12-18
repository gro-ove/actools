using System;
using System.Runtime.InteropServices;

namespace FirstFloor.ModernUI.Win32 {
    internal static class NativeMethods {
        [StructLayout(LayoutKind.Sequential)]
        public struct Win32Point {
            public readonly int X;
            public readonly int Y;
        };

        [DllImport(@"user32.dll")]
        public static extern bool GetCursorPos(ref Win32Point pt);

        public const int SOk = 0;
        public const int MonitorDefaultToNearest = 0x00000002;

        [DllImport("Shcore.dll")]
        public static extern int GetProcessDpiAwareness(IntPtr hprocess, out ProcessDpiAwareness value);

        [DllImport("Shcore.dll")]
        public static extern int SetProcessDpiAwareness(ProcessDpiAwareness value);

        [DllImport("user32.dll")]
        public static extern bool IsProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern int SetProcessDPIAware();

        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint xDpi, out uint yDpi);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flag);

        [DllImport(@"user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out Win32Rect lpWindowRect);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, WindowFlagsSet flagsSet);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hwnd, WindowFlagsSet flagsSet, int newStyle);

        public static WindowStyle GetWindowStyle(IntPtr hwnd) {
            return (WindowStyle)GetWindowLong(hwnd, WindowFlagsSet.Style);
        }

        public static void SetWindowStyle(IntPtr hwnd, WindowStyle style) {
            SetWindowLong(hwnd, WindowFlagsSet.Style, (int)style);
        }

        public static WindowExStyle GetWindowExStyle(IntPtr hwnd) {
            return (WindowExStyle)GetWindowLong(hwnd, WindowFlagsSet.ExStyle);
        }

        public static void SetWindowExStyle(IntPtr hwnd, WindowExStyle style) {
            SetWindowLong(hwnd, WindowFlagsSet.ExStyle, (int)style);
        }

        [Flags]
        public enum DwmFlags {
            BlurBackground = 1
        }

        [DllImport("dwmapi.dll", PreserveSig = false)]
        public static extern bool DwmIsCompositionEnabled();

        [DllImport("dwmapi.dll", PreserveSig = false)]
        public static extern void DwmEnableBlurBehindWindow(IntPtr hwnd, ref DwmBlurBehind blurBehind);

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref Margins pMargins);

        #region Window corners (Windows 11+)
        /// <summary>
        /// DWMWA_WINDOW_CORNER_PREFERENCE, supported on Windows 11 (build 22000+) only.
        /// </summary>
        public const int DwmwaWindowCornerPreference = 33;

        public enum DwmWindowCornerPreference {
            /// <summary>Let the system decide based on window state (maximized windows are square).</summary>
            Default = 0,

            /// <summary>Force square corners.</summary>
            DoNotRound = 1,

            /// <summary>Rounded corners (standard 8px).</summary>
            Round = 2,

            /// <summary>Small rounded corners (4px).</summary>
            RoundSmall = 3
        }

        /// <summary>
        /// PreserveSig = true on purpose: the attribute does not exist on Windows 10 and returns
        /// E_INVALIDARG there; checking the return value is cleaner than catching an exception.
        /// </summary>
        [DllImport("dwmapi.dll", PreserveSig = true)]
        public static extern int DwmSetWindowAttribute(IntPtr hWnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
        #endregion

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int MoveWindow(IntPtr hwnd, int x, int y, int width, int height, [MarshalAs(UnmanagedType.Bool)] bool repaint);

        [StructLayout(LayoutKind.Sequential)]
        public struct DwmBlurBehind {
            public DwmFlags Flags;
            public bool Enable;
            public IntPtr RgnBlur;
            public bool TransitionOnMaximized;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Margins {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }
    }
}
