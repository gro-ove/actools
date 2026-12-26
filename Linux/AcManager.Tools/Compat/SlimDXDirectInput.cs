using System;
using System.Collections.Generic;
using System.Linq;

namespace SlimDX {
    /// <summary>Same shape as SlimDX.Result, for the shared joystick code.</summary>
    public struct Result {
        public Result(int code, string description = null) {
            Code = code;
            Description = description ?? (code >= 0 ? "OK" : $"Error 0x{code:X8}");
        }

        public int Code { get; }
        public string Description { get; }
        public bool IsSuccess => Code >= 0;
        public bool IsFailure => Code < 0;

        public static Result Ok => new Result(0);

        [ThreadStatic]
        private static Result _last;

        /// <summary>Result of the last call on this thread (like SlimDX’s Result.Last).</summary>
        public static Result Last {
            get => _last;
            internal set => _last = value;
        }
    }
}

namespace SlimDX.DirectInput {
    /// <summary>
    /// Linux stand-in for SlimDX.DirectInput: the shared joystick code (DirectInputScanner, DirectInputDevice,
    /// ControlsSettings) runs unchanged on top of it. Devices come from <see cref="DirectInput.Provider"/>; the default
    /// provider reports none, a Linux input backend (evdev/SDL) plugs in there.
    ///
    /// AC reads controls.ini through Wine’s dinput, so a provider must report the instance and product GUIDs Wine would,
    /// or saved bindings won’t match.
    /// </summary>
    public interface IJoystickProvider {
        IReadOnlyList<DeviceInstance> GetDevices();

        /// <summary>Opens a device found by <see cref="GetDevices"/>; returns null if it’s gone.</summary>
        IJoystickSource Open(Guid instanceGuid);
    }

    public interface IJoystickSource : IDisposable {
        int ButtonCount { get; }
        int PovCount { get; }

        /// <summary>Axes in use, filled from slot 0 (X) up.</summary>
        int AxisCount => 8;

        /// <summary>Reads the current state; false if the device was unplugged.</summary>
        bool Poll(JoystickState state);
    }

    public enum DeviceClass {
        All = 0,
        Device = 1,
        Pointer = 2,
        Keyboard = 3,
        GameController = 4
    }

    [Flags]
    public enum DeviceEnumerationFlags {
        AllDevices = 0,
        AttachedOnly = 1,
        ForceFeedback = 256
    }

    [Flags]
    public enum CooperativeLevel {
        Exclusive = 1,
        Nonexclusive = 2,
        Foreground = 4,
        Background = 8,
        NoWinKey = 16
    }

    public enum DeviceAxisMode {
        Absolute,
        Relative
    }

    public class DirectInputException : Exception {
        public DirectInputException(string message) : base(message) { }
    }

    public class DirectInputNotFoundException : DirectInputException {
        public DirectInputNotFoundException(string message) : base(message) { }
    }

    public class DeviceInstance {
        public Guid InstanceGuid { get; set; }
        public Guid ProductGuid { get; set; }
        public string InstanceName { get; set; }
        public string ProductName { get; set; }
        public DeviceClass Type { get; set; } = DeviceClass.GameController;
    }

    public class Capabilities {
        public int ButtonCount { get; set; }
        public int PovCount { get; set; }
        public int AxesCount { get; set; }
    }

    public class DeviceProperties {
        public DeviceAxisMode AxisMode { get; set; }
    }

    public sealed class DirectInput : IDisposable {
        private sealed class NoDevices : IJoystickProvider {
            public IReadOnlyList<DeviceInstance> GetDevices() => Array.Empty<DeviceInstance>();
            public IJoystickSource Open(Guid instanceGuid) => null;
        }

        public static IJoystickProvider Provider { get; set; } = new NoDevices();

        public IList<DeviceInstance> GetDevices(DeviceClass deviceClass, DeviceEnumerationFlags flags) {
            return Provider.GetDevices().Where(x => deviceClass == DeviceClass.All || x.Type == deviceClass).ToList();
        }

        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    public abstract class Device : IDisposable {
        protected Device(DeviceInstance information) {
            Information = information;
        }

        public DeviceInstance Information { get; }
        public DeviceProperties Properties { get; } = new DeviceProperties();
        public abstract Capabilities Capabilities { get; }
        public bool Disposed { get; private set; }

        public Result SetCooperativeLevel(IntPtr handle, CooperativeLevel level) => Result.Last = Result.Ok;
        public virtual Result Acquire() => Result.Last = Disposed ? new Result(-1, "DIERR_NOTACQUIRED") : Result.Ok;
        public abstract Result Poll();

        /// <summary>No DirectInput control panel on Linux.</summary>
        public void RunControlPanel() { }

        public virtual void Dispose() => Disposed = true;
    }

    public class Joystick : Device {
        private readonly IJoystickSource _source;
        private readonly JoystickState _state = new JoystickState();

        public Joystick(DirectInput directInput, Guid instanceGuid)
                : base(DirectInput.Provider.GetDevices().FirstOrDefault(x => x.InstanceGuid == instanceGuid)
                        ?? throw new DirectInputNotFoundException($"Device {instanceGuid} not found")) {
            _source = DirectInput.Provider.Open(instanceGuid) ?? throw new DirectInputNotFoundException($"Can’t open {instanceGuid}");
            Capabilities = new Capabilities { ButtonCount = _source.ButtonCount, PovCount = _source.PovCount, AxesCount = _source.AxisCount };
        }

        public override Capabilities Capabilities { get; }

        public override Result Poll() {
            if (Disposed) return Result.Last = new Result(-1, "DIERR_NOTACQUIRED");
            return Result.Last = _source.Poll(_state) ? Result.Ok : new Result(-2147024866, "DIERR_UNPLUGGED");
        }

        public JoystickState GetCurrentState() {
            if (Result.Last.Code == -2147024866) throw new DirectInputException("DIERR_UNPLUGGED");
            return _state;
        }

        public override void Dispose() {
            if (Disposed) return;
            base.Dispose();
            _source.Dispose();
        }
    }

    /// <summary>Axes are 0…65535 like DirectInput’s default range; POVs are hundredths of a degree, −1 when centered.</summary>
    public class JoystickState {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public int RotationX { get; set; }
        public int RotationY { get; set; }
        public int RotationZ { get; set; }

        public int[] Sliders { get; set; } = new int[2];
        public bool[] Buttons { get; set; } = new bool[128];
        public int[] PointOfViewControllers { get; set; } = { -1, -1, -1, -1 };

        public int[] GetSliders() => Sliders;
        public bool[] GetButtons() => Buttons;
        public int[] GetPointOfViewControllers() => PointOfViewControllers;
    }
}
