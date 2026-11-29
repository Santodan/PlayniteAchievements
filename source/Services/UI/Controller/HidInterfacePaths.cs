using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace PlayniteAchievements.Services.UI.Controller
{
    /// <summary>
    /// Enumerates the present HID device interface paths through cfgmgr32.
    /// </summary>
    internal static class HidInterfacePaths
    {
        private const int CR_SUCCESS = 0;
        private const int CR_BUFFER_SMALL = 0x1A;
        private const uint CM_GET_DEVICE_INTERFACE_LIST_PRESENT = 0x00000001;

        private static readonly Guid GuidDevInterfaceHid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");

        public static IEnumerable<string> Enumerate()
        {
            var buffer = ReadHidInterfaceList();
            if (buffer == null)
            {
                yield break;
            }

            // The buffer is a multi-sz block: null-separated paths ending in an empty string.
            var current = new StringBuilder();
            foreach (var c in buffer)
            {
                if (c != '\0')
                {
                    current.Append(c);
                    continue;
                }

                if (current.Length == 0)
                {
                    yield break;
                }

                yield return current.ToString();
                current.Clear();
            }
        }

        /// <summary>
        /// The present HID interface paths as one string, which changes when a HID device
        /// arrives or is removed; null when the list cannot be read.
        /// </summary>
        public static string ReadSignature()
        {
            var buffer = ReadHidInterfaceList();
            return buffer == null ? null : new string(buffer);
        }

        /// <summary>
        /// Reads the vendor and product id from a path such as
        /// <c>\\?\hid#vid_045e&amp;pid_02ff&amp;ig_00#...</c>.
        /// </summary>
        public static bool TryParseVidPid(string path, out ushort vendorId, out ushort productId)
        {
            vendorId = 0;
            productId = 0;
            return path != null &&
                   TryParseHexField(path, "vid_", out vendorId) &&
                   TryParseHexField(path, "pid_", out productId);
        }

        /// <summary>
        /// XInput-capable HID interfaces carry an "IG_" segment in their path; the same pad's
        /// DirectInput view must be skipped so it is not read twice.
        /// </summary>
        public static bool IsXInputInterface(string path)
        {
            return path != null && path.IndexOf("&ig_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryParseHexField(string path, string field, out ushort value)
        {
            value = 0;
            var index = path.IndexOf(field, StringComparison.OrdinalIgnoreCase);
            if (index < 0 || index + field.Length + 4 > path.Length)
            {
                return false;
            }

            return ushort.TryParse(
                path.Substring(index + field.Length, 4),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out value);
        }

        /// <summary>
        /// Fetches the present HID interface paths as a multi-sz block, retrying when a device
        /// arrives between sizing the buffer and filling it (CR_BUFFER_SMALL).
        /// </summary>
        private static char[] ReadHidInterfaceList()
        {
            var hidGuid = GuidDevInterfaceHid;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (CM_Get_Device_Interface_List_SizeW(
                        out var length,
                        ref hidGuid,
                        null,
                        CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != CR_SUCCESS || length < 2)
                {
                    return null;
                }

                var buffer = new char[length];
                var result = CM_Get_Device_Interface_ListW(
                    ref hidGuid,
                    null,
                    buffer,
                    length,
                    CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
                if (result == CR_SUCCESS)
                {
                    return buffer;
                }

                if (result != CR_BUFFER_SMALL)
                {
                    return null;
                }
            }

            return null;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_Interface_List_SizeW(
            out uint pulLen,
            ref Guid interfaceClassGuid,
            string deviceID,
            uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_Interface_ListW(
            ref Guid interfaceClassGuid,
            string deviceID,
            char[] buffer,
            uint bufferLen,
            uint ulFlags);
    }
}
