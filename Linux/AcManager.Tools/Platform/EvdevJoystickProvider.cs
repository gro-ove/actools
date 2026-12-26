// Game controllers for CM’s shared joystick code (DirectInputScanner, DirectInputDevice, ControlsSettings), read through
// evdev (/dev/input/event*). On desktop systems systemd’s “uaccess” rule lets the logged-in user read joystick devices,
// so no extra permissions are needed.
//
// Everything is reported the way AC sees the device under Proton, so bindings saved here work in the game:
// • product GUID in DirectInput’s “PIDVID” form ({pid}{vid}-0000-0000-0000-504944564944), as Wine reports it;
// • axes take DirectInput slots in order (X, Y, Z, Rx, Ry, Rz, slider 0, slider 1) by evdev axis code, as Wine’s SDL
//   backend does: a G29’s wheel, clutch, throttle and brake (ABS_X, ABS_Y, ABS_Z, ABS_RZ) become X, Y, Z and Rx, which
//   is what AC writes into controls.ini under Proton (brake on AXLE=3);
// • buttons are numbered in key-code order, hats become POVs (hundredths of a degree, −1 when centred).

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using AcTools;
using SlimDX.DirectInput;

namespace AcManager.Tools.Platform {
    public sealed class EvdevJoystickProvider : IJoystickProvider {
        private readonly ConcurrentDictionary<Guid, Evdev.Controller> _known = new ConcurrentDictionary<Guid, Evdev.Controller>();

        public IReadOnlyList<DeviceInstance> GetDevices() {
            var list = Evdev.ListControllers();
            foreach (var controller in list) {
                _known[controller.Instance.InstanceGuid] = controller;
            }
            return list.Select(x => x.Instance).ToList();
        }

        public IJoystickSource Open(Guid instanceGuid) {
            if (!_known.TryGetValue(instanceGuid, out var controller)) {
                controller = Evdev.ListControllers().FirstOrDefault(x => x.Instance.InstanceGuid == instanceGuid);
                if (controller == null) return null;
            }
            try {
                return new Source(controller);
            } catch (IOException e) {
                AcToolsLogging.Write(e.Message);
                return null;
            }
        }

        /// <summary>Product GUIDs and names of connected controllers, for diagnostics.</summary>
        public static IEnumerable<string> Describe() {
            return Evdev.ListControllers().Select(x => $"{x.Instance.ProductName} ({x.Path}): product {x.Instance.ProductGuid}, "
                    + $"{x.AxisMap.Count} axes, {x.Buttons.Count} buttons, {x.HatCount} POVs");
        }

        private sealed class Source : IJoystickSource {
            private readonly Evdev.Controller _controller;
            private readonly Evdev.Reader _reader;
            private bool _initialized;

            public Source(Evdev.Controller controller) {
                _controller = controller;
                _reader = new Evdev.Reader(controller.Path);
            }

            public int ButtonCount => Math.Min(_controller.Buttons.Count, 128);
            public int PovCount => _controller.HatCount;
            public int AxisCount => _controller.AxisMap.Count;

            public bool Poll(JoystickState state) {
                try {
                    if (!_initialized) {
                        _controller.InitState(_reader, state);
                        _initialized = true;
                    }
                    _reader.Drain(e => _controller.Apply(e.Type, e.Code, e.Value, state));
                    return true;
                } catch (IOException) {
                    return false;
                }
            }

            public void Dispose() => _reader.Dispose();
        }
    }

    /// <summary>evdev access: device discovery, capability queries and event reading.</summary>
    internal static class Evdev {
        private const ushort EV_KEY = 0x01, EV_ABS = 0x03;
        private const int ABS_CNT = 0x40, KEY_CNT = 0x300;
        private const int BTN_MISC = 0x100, BTN_JOYSTICK = 0x120, BTN_GAMEPAD = 0x130, BTN_DIGI = 0x140, BTN_WHEEL = 0x150,
                BTN_TRIGGER_HAPPY = 0x2c0;
        private const int ABS_X = 0x00, ABS_THROTTLE = 0x06, ABS_WHEEL = 0x08, ABS_GAS = 0x09, ABS_HAT0X = 0x10, ABS_HAT3Y = 0x17;
        private const int O_RDONLY = 0, O_NONBLOCK = 0x800, EAGAIN = 11, ENODEV = 19;

        [DllImport("libc", SetLastError = true)]
        private static extern int open(string path, int flags);

        [DllImport("libc", SetLastError = true)]
        private static extern int close(int fd);

        [DllImport("libc", SetLastError = true)]
        private static extern int ioctl(int fd, ulong request, byte[] data);

        [DllImport("libc", SetLastError = true)]
        private static extern nint read(int fd, byte[] buffer, nint count);

        private static ulong Ioc(uint dir, uint nr, uint size) => ((ulong)dir << 30) | ((ulong)size << 16) | ((ulong)'E' << 8) | nr;
        private static ulong EVIOCGID => Ioc(2, 0x02, 8);
        private static ulong EVIOCGNAME(uint len) => Ioc(2, 0x06, len);
        private static ulong EVIOCGPHYS(uint len) => Ioc(2, 0x07, len);
        private static ulong EVIOCGUNIQ(uint len) => Ioc(2, 0x08, len);
        private static ulong EVIOCGBIT(uint ev, uint len) => Ioc(2, 0x20 + ev, len);
        private static ulong EVIOCGKEY(uint len) => Ioc(2, 0x18, len);
        private static ulong EVIOCGABS(uint abs) => Ioc(2, 0x40 + abs, 24);

        internal enum Target { X, Y, Z, Rx, Ry, Rz, Slider0, Slider1 }

        internal sealed class Controller {
            public DeviceInstance Instance;
            public string Path;
            public readonly Dictionary<int, (Target Target, int Min, int Max)> AxisMap = new Dictionary<int, (Target, int, int)>();
            public readonly List<int> Buttons = new List<int>();
            public int HatCount;
            private readonly int[] _hat = new int[8];

            public void InitState(Reader reader, JoystickState state) {
                foreach (var axis in AxisMap.Keys.ToList()) {
                    var info = new byte[24];
                    if (ioctl(reader.Fd, EVIOCGABS((uint)axis), info) >= 0) {
                        Apply(EV_ABS, (ushort)axis, BitConverter.ToInt32(info, 0), state);
                    }
                }
                var keys = new byte[KEY_CNT / 8];
                if (ioctl(reader.Fd, EVIOCGKEY((uint)keys.Length), keys) >= 0) {
                    for (var i = 0; i < Buttons.Count && i < state.Buttons.Length; i++) {
                        state.Buttons[i] = Bit(keys, Buttons[i]);
                    }
                }
            }

            public void Apply(ushort type, ushort code, int value, JoystickState state) {
                if (type == EV_KEY) {
                    var index = Buttons.IndexOf(code);
                    if (index >= 0 && index < state.Buttons.Length) state.Buttons[index] = value != 0;
                } else if (type == EV_ABS) {
                    if (code >= ABS_HAT0X && code <= ABS_HAT3Y) {
                        _hat[code - ABS_HAT0X] = Math.Sign(value);
                        var pov = (code - ABS_HAT0X) / 2;
                        if (pov < state.PointOfViewControllers.Length) {
                            state.PointOfViewControllers[pov] = HatToPov(_hat[pov * 2], _hat[pov * 2 + 1]);
                        }
                    } else if (AxisMap.TryGetValue(code, out var map)) {
                        var scaled = map.Max == map.Min ? 32767 : (int)Math.Round((value - (double)map.Min) / (map.Max - map.Min) * 65535d);
                        scaled = Math.Clamp(scaled, 0, 65535);
                        switch (map.Target) {
                            case Target.X: state.X = scaled; break;
                            case Target.Y: state.Y = scaled; break;
                            case Target.Z: state.Z = scaled; break;
                            case Target.Rx: state.RotationX = scaled; break;
                            case Target.Ry: state.RotationY = scaled; break;
                            case Target.Rz: state.RotationZ = scaled; break;
                            case Target.Slider0: state.Sliders[0] = scaled; break;
                            case Target.Slider1: state.Sliders[1] = scaled; break;
                        }
                    }
                }
            }

            private static int HatToPov(int x, int y) {
                if (x == 0 && y == 0) return -1;
                // DirectInput: 0 is up, clockwise, in hundredths of a degree. evdev: y = −1 is up.
                var angle = Math.Atan2(x, -y) * 180d / Math.PI;
                if (angle < 0) angle += 360d;
                return (int)Math.Round(angle) * 100 % 36000;
            }
        }

        internal sealed class Reader : IDisposable {
            public readonly int Fd;
            private readonly byte[] _buffer = new byte[24 * 64];

            public Reader(string path) {
                Fd = open(path, O_RDONLY | O_NONBLOCK);
                if (Fd < 0) throw new IOException($"Can’t open {path} (errno {Marshal.GetLastWin32Error()})");
            }

            public void Drain(Action<(ushort Type, ushort Code, int Value)> callback) {
                while (true) {
                    var n = (int)read(Fd, _buffer, _buffer.Length);
                    if (n < 0) {
                        var errno = Marshal.GetLastWin32Error();
                        if (errno == EAGAIN) return;
                        throw new IOException(errno == ENODEV ? "Device unplugged" : $"evdev read failed (errno {errno})");
                    }
                    if (n == 0) return;
                    // struct input_event on 64-bit: timeval (16 bytes), type (2), code (2), value (4).
                    for (var offset = 0; offset + 24 <= n; offset += 24) {
                        callback((BitConverter.ToUInt16(_buffer, offset + 16), BitConverter.ToUInt16(_buffer, offset + 18),
                                BitConverter.ToInt32(_buffer, offset + 20)));
                    }
                    if (n < _buffer.Length) return;
                }
            }

            public void Dispose() => close(Fd);
        }

        private static bool Bit(byte[] bits, int index) => index / 8 < bits.Length && (bits[index / 8] & (1 << (index % 8))) != 0;

        private static string GetString(int fd, Func<uint, ulong> request) {
            var buffer = new byte[256];
            var n = ioctl(fd, request((uint)buffer.Length), buffer);
            if (n <= 0) return null;
            var end = Array.IndexOf(buffer, (byte)0);
            return Encoding.UTF8.GetString(buffer, 0, end < 0 ? n : end);
        }

        public static List<Controller> ListControllers() {
            var result = new List<Controller>();
            const string root = "/dev/input";
            if (!Directory.Exists(root)) return result;

            foreach (var path in Directory.GetFiles(root, "event*")
                                          .OrderBy(x => int.TryParse(System.IO.Path.GetFileName(x).Substring(5), out var n) ? n : 0)) {
                var fd = open(path, O_RDONLY | O_NONBLOCK);
                if (fd < 0) continue;
                try {
                    var controller = Probe(fd, path);
                    if (controller != null) result.Add(controller);
                } finally {
                    close(fd);
                }
            }
            return result;
        }

        private static Controller Probe(int fd, string path) {
            var absBits = new byte[ABS_CNT / 8];
            var keyBits = new byte[KEY_CNT / 8];
            if (ioctl(fd, EVIOCGBIT(EV_ABS, (uint)absBits.Length), absBits) < 0) return null;
            ioctl(fd, EVIOCGBIT(EV_KEY, (uint)keyBits.Length), keyBits);

            // Same idea as udev’s ID_INPUT_JOYSTICK: absolute axes plus joystick, gamepad or wheel buttons.
            var hasJoystickButtons = Enumerable.Range(BTN_JOYSTICK, BTN_DIGI - BTN_JOYSTICK).Any(x => Bit(keyBits, x))
                    || Enumerable.Range(BTN_WHEEL, 2).Any(x => Bit(keyBits, x))
                    || Enumerable.Range(BTN_TRIGGER_HAPPY, 40).Any(x => Bit(keyBits, x));
            var hasAxes = Bit(absBits, ABS_X) || Bit(absBits, ABS_WHEEL) || Bit(absBits, ABS_GAS) || Bit(absBits, ABS_THROTTLE);
            if (!hasAxes || !hasJoystickButtons && !Bit(absBits, ABS_WHEEL)) return null;

            var id = new byte[8];
            ioctl(fd, EVIOCGID, id);
            var vendor = BitConverter.ToUInt16(id, 2);
            var product = BitConverter.ToUInt16(id, 4);

            var name = GetString(fd, EVIOCGNAME) ?? $"Controller {vendor:x4}:{product:x4}";
            var phys = GetString(fd, EVIOCGPHYS) ?? path;
            var uniq = GetString(fd, EVIOCGUNIQ) ?? "";

            var controller = new Controller {
                Path = path,
                Instance = new DeviceInstance {
                    ProductGuid = new Guid($"{product:x4}{vendor:x4}-0000-0000-0000-504944564944"),
                    // Stable for the same device in the same port, like a DirectInput instance GUID.
                    InstanceGuid = new Guid(MD5.HashData(Encoding.UTF8.GetBytes($"{vendor:x4}:{product:x4}:{phys}:{uniq}"))),
                    InstanceName = name,
                    ProductName = name,
                    Type = DeviceClass.GameController
                }
            };

            // Axes take slots in order of their codes, hats excluded (see the note at the top).
            var slots = new Queue<Target>((Target[])Enum.GetValues(typeof(Target)));
            for (var axis = 0; axis < ABS_CNT && slots.Count > 0; axis++) {
                if (!Bit(absBits, axis) || axis >= ABS_HAT0X && axis <= ABS_HAT3Y) continue;
                var info = new byte[24];
                ioctl(fd, EVIOCGABS((uint)axis), info);
                controller.AxisMap[axis] = (slots.Dequeue(), BitConverter.ToInt32(info, 4), BitConverter.ToInt32(info, 8));
            }

            for (var hat = 0; hat < 4; hat++) {
                if (Bit(absBits, ABS_HAT0X + hat * 2) || Bit(absBits, ABS_HAT0X + hat * 2 + 1)) controller.HatCount = hat + 1;
            }

            for (var key = BTN_MISC; key < KEY_CNT; key++) {
                if (Bit(keyBits, key)) controller.Buttons.Add(key);
            }

            return controller;
        }
    }
}
