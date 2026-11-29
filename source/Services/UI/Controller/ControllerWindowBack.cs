using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using PlayniteAchievements.Models.Settings;

namespace PlayniteAchievements.Services.UI.Controller
{
    /// <summary>
    /// Lets the controller's B button back out of a window in desktop mode by sending the Esc key,
    /// so it closes menus, dialogs and plugin windows exactly as the keyboard does.
    /// Playnite's main window is left alone, and fullscreen mode has its own B handling.
    /// </summary>
    internal static class ControllerWindowBack
    {
        private const uint InputKeyboard = 1;
        private const uint KeyEventKeyUp = 0x0002;
        private const ushort VirtualKeyEscape = 0x1B;

        public static bool IsBackChord(ControllerHotkeyGesture chord)
        {
            return chord != null &&
                   chord.Source == ControllerHotkeySource.XInput &&
                   chord.Buttons == ControllerHotkeyGesture.XInputB;
        }

        /// <summary>
        /// Sends Esc when a Playnite window other than the main window is active. Runs on the UI thread.
        /// </summary>
        public static bool TrySendBack()
        {
            var app = Application.Current;
            var active = app?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
            if (active == null || ReferenceEquals(active, app.MainWindow))
            {
                return false;
            }

            var inputs = new[]
            {
                KeyInput(0),
                KeyInput(KeyEventKeyUp)
            };
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input))) == inputs.Length;
        }

        private static Input KeyInput(uint flags)
        {
            return new Input
            {
                Type = InputKeyboard,
                Keyboard = new KeyboardInput { VirtualKey = VirtualKeyEscape, Flags = flags }
            };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public KeyboardInput Keyboard;

            // The native INPUT union is sized by MOUSEINPUT, which is larger than KEYBDINPUT.
            private readonly long _padding;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);
    }
}
