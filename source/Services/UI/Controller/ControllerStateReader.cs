using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Playnite.SDK;
using PlayniteAchievements.Models.Settings;

namespace PlayniteAchievements.Services.UI.Controller
{
    /// <summary>
    /// One connected controller's held buttons at a single poll.
    /// </summary>
    internal struct ControllerDeviceState
    {
        public ControllerDeviceState(string deviceKey, ControllerHotkeySource source, ulong buttons)
        {
            DeviceKey = deviceKey;
            Source = source;
            Buttons = buttons;
        }

        public string DeviceKey { get; }

        public ControllerHotkeySource Source { get; }

        public ulong Buttons { get; }
    }

    /// <summary>
    /// Reads every connected controller's buttons. XInput pads come from xinput1_4's
    /// XInputGetStateEx (ordinal 100, which also reports Guide), falling back to the public
    /// XInputGetState. Other pads come from winmm's joystick API, which covers generic HID pads
    /// such as DualShock and DualSense; winmm devices that are also XInput pads are skipped.
    ///
    /// Probing an empty slot is slow in both APIs, so disconnected slots are re-probed every
    /// <see cref="DisconnectedProbeInterval"/> while connected slots are read every poll.
    /// A winmm probe of an empty slot rebuilds DirectInput's HID device list in dinput.dll, and
    /// repeating that rebuild has crashed Playnite with heap corruption inside it. Empty winmm
    /// slots are therefore probed only for <see cref="WinmmProbeWindow"/> after the reader starts
    /// or the set of HID interfaces changes, which is when a pad can appear.
    /// Not thread-safe: owned by the poller thread.
    /// </summary>
    internal sealed class ControllerStateReader
    {
        private const int XInputSlotCount = 4;
        private const byte XInputTriggerThreshold = 30;
        private const uint ErrorSuccess = 0;
        private const uint JoyErrNoError = 0;
        private const uint JoyReturnPov = 0x00000040;
        private const uint JoyReturnButtons = 0x00000080;
        private const uint JoyReturnPovCts = 0x00000200;
        private const uint JoyPovCentered = 0xFFFF;
        private const int MaxWinmmDevices = 16;

        private static readonly TimeSpan DisconnectedProbeInterval = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan WinmmProbeWindow = TimeSpan.FromSeconds(10);

        private readonly ILogger _logger;
        private readonly DateTime[] _xinputNextProbeUtc = new DateTime[XInputSlotCount];
        private readonly bool[] _xinputConnected = new bool[XInputSlotCount];
        private readonly DateTime[] _winmmNextProbeUtc = new DateTime[MaxWinmmDevices];
        private readonly bool[] _winmmConnected = new bool[MaxWinmmDevices];
        private readonly bool[] _winmmIsXInput = new bool[MaxWinmmDevices];

        private XInputGetStateFn _xinputGetState;
        private bool _xinputResolved;
        private bool _winmmUnavailable;
        private int _winmmDeviceCount = -1;
        private bool _hidSignatureRead;
        private string _hidSignature;
        private DateTime _nextHidCheckUtc;
        private DateTime _winmmProbeUntilUtc;

        public ControllerStateReader(ILogger logger)
        {
            _logger = logger;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint XInputGetStateFn(uint userIndex, out XInputState state);

        public void Read(List<ControllerDeviceState> output)
        {
            var now = DateTime.UtcNow;
            ReadXInput(output, now);
            ReadWinmm(output, now);
        }

        private void ReadXInput(List<ControllerDeviceState> output, DateTime now)
        {
            var getState = ResolveXInput();
            if (getState == null)
            {
                return;
            }

            for (var slot = 0; slot < XInputSlotCount; slot++)
            {
                if (!_xinputConnected[slot] && now < _xinputNextProbeUtc[slot])
                {
                    continue;
                }

                XInputState state;
                uint result;
                try
                {
                    result = getState((uint)slot, out state);
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "XInput state read failed; controller shortcuts ignore XInput this session.");
                    _xinputGetState = null;
                    return;
                }

                if (result != ErrorSuccess)
                {
                    _xinputConnected[slot] = false;
                    _xinputNextProbeUtc[slot] = now + DisconnectedProbeInterval;
                    continue;
                }

                _xinputConnected[slot] = true;
                ulong buttons = state.Buttons;
                if (state.LeftTrigger > XInputTriggerThreshold)
                {
                    buttons |= ControllerHotkeyGesture.XInputLeftTrigger;
                }

                if (state.RightTrigger > XInputTriggerThreshold)
                {
                    buttons |= ControllerHotkeyGesture.XInputRightTrigger;
                }

                output.Add(new ControllerDeviceState(
                    "XInput:" + slot,
                    ControllerHotkeySource.XInput,
                    buttons & ControllerHotkeyGesture.XInputValidMask));
            }
        }

        private XInputGetStateFn ResolveXInput()
        {
            if (_xinputResolved)
            {
                return _xinputGetState;
            }

            _xinputResolved = true;
            _xinputGetState =
                TryLoadXInput("xinput1_4.dll", ordinal: 100) ??
                TryLoadXInput("xinput1_4.dll", name: "XInputGetState") ??
                TryLoadXInput("xinput9_1_0.dll", name: "XInputGetState");
            if (_xinputGetState == null)
            {
                _logger?.Debug("XInput is unavailable; controller shortcuts read DirectInput pads only.");
            }

            return _xinputGetState;
        }

        private static XInputGetStateFn TryLoadXInput(string library, int ordinal = 0, string name = null)
        {
            var module = LoadLibraryW(library);
            if (module == IntPtr.Zero)
            {
                return null;
            }

            var proc = name != null
                ? GetProcAddress(module, name)
                : GetProcAddressOrdinal(module, new IntPtr(ordinal));
            return proc == IntPtr.Zero
                ? null
                : (XInputGetStateFn)Marshal.GetDelegateForFunctionPointer(proc, typeof(XInputGetStateFn));
        }

        private void ReadWinmm(List<ControllerDeviceState> output, DateTime now)
        {
            if (_winmmUnavailable)
            {
                return;
            }

            try
            {
                if (_winmmDeviceCount < 0)
                {
                    _winmmDeviceCount = (int)Math.Min(joyGetNumDevs(), (uint)MaxWinmmDevices);
                }

                UpdateWinmmProbeWindow(now);
                var probeEmptySlots = now < _winmmProbeUntilUtc;
                for (var id = 0; id < _winmmDeviceCount; id++)
                {
                    if (!_winmmConnected[id] && (!probeEmptySlots || now < _winmmNextProbeUtc[id]))
                    {
                        continue;
                    }

                    var info = new JoyInfoEx
                    {
                        Size = (uint)Marshal.SizeOf(typeof(JoyInfoEx)),
                        Flags = JoyReturnButtons | JoyReturnPov | JoyReturnPovCts
                    };

                    if (joyGetPosEx((uint)id, ref info) != JoyErrNoError)
                    {
                        _winmmConnected[id] = false;
                        _winmmNextProbeUtc[id] = now + DisconnectedProbeInterval;
                        continue;
                    }

                    if (!_winmmConnected[id])
                    {
                        _winmmConnected[id] = true;
                        _winmmIsXInput[id] = IsXInputDevice(id);
                    }

                    if (_winmmIsXInput[id])
                    {
                        continue;
                    }

                    output.Add(new ControllerDeviceState(
                        "DInput:" + id,
                        ControllerHotkeySource.DInput,
                        info.Buttons | PovToButtons(info.Pov)));
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                _winmmUnavailable = true;
                _logger?.Debug(ex, "winmm joystick API is unavailable; controller shortcuts read XInput pads only.");
            }
        }

        /// <summary>
        /// Opens the window for probing empty winmm slots on the first read and whenever the HID
        /// interface list differs from the one last seen, checked every
        /// <see cref="DisconnectedProbeInterval"/>.
        /// </summary>
        private void UpdateWinmmProbeWindow(DateTime now)
        {
            if (now < _nextHidCheckUtc)
            {
                return;
            }

            _nextHidCheckUtc = now + DisconnectedProbeInterval;
            var signature = HidInterfacePaths.ReadSignature();
            if (_hidSignatureRead && string.Equals(signature, _hidSignature, StringComparison.Ordinal))
            {
                return;
            }

            _hidSignatureRead = true;
            _hidSignature = signature;
            _winmmProbeUntilUtc = now + WinmmProbeWindow;
        }

        /// <summary>
        /// Matches a winmm device's vendor and product id against the HID interfaces that also
        /// expose XInput, so an Xbox-style pad is read once, through XInput.
        /// </summary>
        private bool IsXInputDevice(int id)
        {
            try
            {
                var caps = new JoyCaps();
                if (joyGetDevCapsW(new UIntPtr((uint)id), ref caps, (uint)Marshal.SizeOf(typeof(JoyCaps))) != JoyErrNoError)
                {
                    return false;
                }

                var isXInput = HidInterfacePaths.Enumerate()
                    .Where(HidInterfacePaths.IsXInputInterface)
                    .Any(path => HidInterfacePaths.TryParseVidPid(path, out var vid, out var pid) &&
                                 vid == caps.ManufacturerId &&
                                 pid == caps.ProductId);
                _logger?.Debug(
                    $"Controller shortcuts: winmm device {id} vid={caps.ManufacturerId:X4} pid={caps.ProductId:X4} '{caps.Name}' xinput={isXInput}.");
                return isXInput;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, $"Could not classify winmm device {id}; reading it as DirectInput.");
                return false;
            }
        }

        /// <summary>
        /// Maps a continuous POV angle (hundredths of a degree, clockwise from up) to the four hat
        /// directions. Each direction covers 135 degrees, so diagonals report two directions.
        /// </summary>
        internal static ulong PovToButtons(uint pov)
        {
            if (pov == JoyPovCentered || pov >= 36000)
            {
                return 0;
            }

            ulong buttons = 0;
            if (pov <= 6750 || pov >= 29250)
            {
                buttons |= ControllerHotkeyGesture.DInputPovUp;
            }

            if (pov >= 2250 && pov <= 15750)
            {
                buttons |= ControllerHotkeyGesture.DInputPovRight;
            }

            if (pov >= 11250 && pov <= 24750)
            {
                buttons |= ControllerHotkeyGesture.DInputPovDown;
            }

            if (pov >= 20250 && pov <= 33750)
            {
                buttons |= ControllerHotkeyGesture.DInputPovLeft;
            }

            return buttons;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputState
        {
            public uint PacketNumber;
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short ThumbLX;
            public short ThumbLY;
            public short ThumbRX;
            public short ThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JoyInfoEx
        {
            public uint Size;
            public uint Flags;
            public uint X;
            public uint Y;
            public uint Z;
            public uint R;
            public uint U;
            public uint V;
            public uint Buttons;
            public uint ButtonNumber;
            public uint Pov;
            public uint Reserved1;
            public uint Reserved2;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct JoyCaps
        {
            public ushort ManufacturerId;
            public ushort ProductId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            public uint XMin;
            public uint XMax;
            public uint YMin;
            public uint YMax;
            public uint ZMin;
            public uint ZMax;
            public uint NumButtons;
            public uint PeriodMin;
            public uint PeriodMax;
            public uint RMin;
            public uint RMax;
            public uint UMin;
            public uint UMax;
            public uint VMin;
            public uint VMax;
            public uint Caps;
            public uint MaxAxes;
            public uint NumAxes;
            public uint MaxButtons;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string RegKey;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string OemVxD;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procName);

        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", ExactSpelling = true)]
        private static extern IntPtr GetProcAddressOrdinal(IntPtr module, IntPtr ordinal);

        [DllImport("winmm.dll")]
        private static extern uint joyGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern uint joyGetPosEx(uint joyId, ref JoyInfoEx info);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern uint joyGetDevCapsW(UIntPtr joyId, ref JoyCaps caps, uint size);
    }
}
