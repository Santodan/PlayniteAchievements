using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PlayniteAchievements.Models.Settings
{
    /// <summary>
    /// The controller API a gesture was captured from. XInput and DirectInput number their buttons
    /// differently, so a gesture only ever matches input from its own source.
    /// </summary>
    public enum ControllerHotkeySource
    {
        XInput,
        DInput
    }

    /// <summary>
    /// An order-free set of controller buttons bound to an achievement action. It matches when the
    /// held set on one controller becomes exactly this set, so "Y" and "View+Y" can coexist.
    /// Stored as text such as "XInput: View+Y" or "DInput: 4+10+PovUp".
    /// </summary>
    public sealed class ControllerHotkeyGesture : IEquatable<ControllerHotkeyGesture>
    {
        // XINPUT_GAMEPAD wButtons bits; Guide (0x0400) is only reported by XInputGetStateEx.
        public const ulong XInputUp = 0x0001;
        public const ulong XInputDown = 0x0002;
        public const ulong XInputLeft = 0x0004;
        public const ulong XInputRight = 0x0008;
        public const ulong XInputStart = 0x0010;
        public const ulong XInputBack = 0x0020;
        public const ulong XInputLeftStick = 0x0040;
        public const ulong XInputRightStick = 0x0080;
        public const ulong XInputLeftShoulder = 0x0100;
        public const ulong XInputRightShoulder = 0x0200;
        public const ulong XInputGuide = 0x0400;
        public const ulong XInputA = 0x1000;
        public const ulong XInputB = 0x2000;
        public const ulong XInputX = 0x4000;
        public const ulong XInputY = 0x8000;

        // Analog triggers are folded into the mask above the 16 wButtons bits.
        public const ulong XInputLeftTrigger = 0x10000;
        public const ulong XInputRightTrigger = 0x20000;

        // DirectInput buttons 1..32 occupy bits 0..31; the POV hat directions sit above them.
        public const int DInputButtonCount = 32;
        public const ulong DInputPovUp = 1UL << 32;
        public const ulong DInputPovDown = 1UL << 33;
        public const ulong DInputPovLeft = 1UL << 34;
        public const ulong DInputPovRight = 1UL << 35;

        private const string XInputPrefix = "XInput";
        private const string DInputPrefix = "DInput";

        // Canonical token order: system buttons, shoulders, sticks, d-pad, face buttons.
        // System buttons use the names printed on current Xbox controllers.
        private static readonly KeyValuePair<string, ulong>[] XInputTokens =
        {
            new KeyValuePair<string, ulong>("Xbox", XInputGuide),
            new KeyValuePair<string, ulong>("View", XInputBack),
            new KeyValuePair<string, ulong>("Menu", XInputStart),
            new KeyValuePair<string, ulong>("LB", XInputLeftShoulder),
            new KeyValuePair<string, ulong>("RB", XInputRightShoulder),
            new KeyValuePair<string, ulong>("LT", XInputLeftTrigger),
            new KeyValuePair<string, ulong>("RT", XInputRightTrigger),
            new KeyValuePair<string, ulong>("LS", XInputLeftStick),
            new KeyValuePair<string, ulong>("RS", XInputRightStick),
            new KeyValuePair<string, ulong>("Up", XInputUp),
            new KeyValuePair<string, ulong>("Down", XInputDown),
            new KeyValuePair<string, ulong>("Left", XInputLeft),
            new KeyValuePair<string, ulong>("Right", XInputRight),
            new KeyValuePair<string, ulong>("A", XInputA),
            new KeyValuePair<string, ulong>("B", XInputB),
            new KeyValuePair<string, ulong>("X", XInputX),
            new KeyValuePair<string, ulong>("Y", XInputY)
        };

        // Xbox 360 names for the same buttons, still accepted when parsing.
        private static readonly KeyValuePair<string, ulong>[] XInputTokenAliases =
        {
            new KeyValuePair<string, ulong>("Guide", XInputGuide),
            new KeyValuePair<string, ulong>("Back", XInputBack),
            new KeyValuePair<string, ulong>("Start", XInputStart)
        };

        private static readonly KeyValuePair<string, ulong>[] DInputPovTokens =
        {
            new KeyValuePair<string, ulong>("PovUp", DInputPovUp),
            new KeyValuePair<string, ulong>("PovDown", DInputPovDown),
            new KeyValuePair<string, ulong>("PovLeft", DInputPovLeft),
            new KeyValuePair<string, ulong>("PovRight", DInputPovRight)
        };

        public static readonly ulong XInputValidMask =
            XInputTokens.Aggregate(0UL, (mask, token) => mask | token.Value);

        public static readonly ulong DInputValidMask =
            0xFFFFFFFFUL | DInputPovUp | DInputPovDown | DInputPovLeft | DInputPovRight;

        public static readonly ControllerHotkeyGesture Empty =
            new ControllerHotkeyGesture(ControllerHotkeySource.XInput, 0);

        private ControllerHotkeyGesture(ControllerHotkeySource source, ulong buttons)
        {
            Source = source;
            Buttons = buttons;
        }

        public ControllerHotkeySource Source { get; }

        public ulong Buttons { get; }

        public bool IsEmpty => Buttons == 0;

        public int ButtonCount
        {
            get
            {
                var count = 0;
                for (var value = Buttons; value != 0; value &= value - 1)
                {
                    count++;
                }

                return count;
            }
        }

        /// <summary>
        /// Builds a gesture from a held-button mask, dropping bits the source does not define.
        /// Returns <see cref="Empty"/> when nothing valid is held.
        /// </summary>
        public static ControllerHotkeyGesture FromButtons(ControllerHotkeySource source, ulong buttons)
        {
            var masked = buttons & ValidMask(source);
            return masked == 0 ? Empty : new ControllerHotkeyGesture(source, masked);
        }

        public static ulong ValidMask(ControllerHotkeySource source)
        {
            return source == ControllerHotkeySource.DInput ? DInputValidMask : XInputValidMask;
        }

        /// <summary>
        /// Parses stored text. Blank text parses to <see cref="Empty"/>; malformed text fails.
        /// </summary>
        public static bool TryParse(string text, out ControllerHotkeyGesture gesture)
        {
            gesture = Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }

            gesture = null;
            var separator = text.IndexOf(':');
            if (separator <= 0)
            {
                return false;
            }

            var prefix = text.Substring(0, separator).Trim();
            ControllerHotkeySource source;
            if (string.Equals(prefix, XInputPrefix, StringComparison.OrdinalIgnoreCase))
            {
                source = ControllerHotkeySource.XInput;
            }
            else if (string.Equals(prefix, DInputPrefix, StringComparison.OrdinalIgnoreCase))
            {
                source = ControllerHotkeySource.DInput;
            }
            else
            {
                return false;
            }

            var parts = text.Substring(separator + 1)
                .Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Trim())
                .Where(part => part.Length > 0)
                .ToList();
            if (parts.Count == 0)
            {
                return false;
            }

            ulong buttons = 0;
            foreach (var part in parts)
            {
                if (!TryParseToken(source, part, out var bit))
                {
                    return false;
                }

                buttons |= bit;
            }

            gesture = new ControllerHotkeyGesture(source, buttons);
            return true;
        }

        public static string NormalizeText(string text)
        {
            return TryParse(text, out var gesture) && gesture != null
                ? gesture.ToString()
                : string.Empty;
        }

        /// <summary>
        /// Stored form, e.g. "XInput: View+Y". Empty for <see cref="Empty"/>.
        /// </summary>
        public override string ToString()
        {
            if (IsEmpty)
            {
                return string.Empty;
            }

            var prefix = Source == ControllerHotkeySource.DInput ? DInputPrefix : XInputPrefix;
            return prefix + ": " + string.Join("+", GetTokens());
        }

        /// <summary>
        /// Human-facing form. XInput uses the button names; DirectInput formats each numbered
        /// button through <paramref name="dinputButtonFormat"/> (e.g. "Button {0}").
        /// </summary>
        public string ToDisplayString(string dinputButtonFormat)
        {
            if (IsEmpty)
            {
                return string.Empty;
            }

            if (Source == ControllerHotkeySource.XInput)
            {
                return string.Join(" + ", GetTokens());
            }

            var format = string.IsNullOrWhiteSpace(dinputButtonFormat) ? "{0}" : dinputButtonFormat;
            var parts = new List<string>();
            for (var index = 0; index < DInputButtonCount; index++)
            {
                if ((Buttons & (1UL << index)) != 0)
                {
                    parts.Add(string.Format(CultureInfo.CurrentCulture, format, index + 1));
                }
            }

            parts.AddRange(DInputPovTokens
                .Where(token => (Buttons & token.Value) != 0)
                .Select(token => token.Key.Substring("Pov".Length)));
            return string.Join(" + ", parts);
        }

        public bool Equals(ControllerHotkeyGesture other)
        {
            if (ReferenceEquals(other, null))
            {
                return false;
            }

            if (IsEmpty || other.IsEmpty)
            {
                return IsEmpty && other.IsEmpty;
            }

            return Source == other.Source && Buttons == other.Buttons;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as ControllerHotkeyGesture);
        }

        public override int GetHashCode()
        {
            if (IsEmpty)
            {
                return 0;
            }

            unchecked
            {
                return (Buttons.GetHashCode() * 397) ^ (int)Source;
            }
        }

        private IEnumerable<string> GetTokens()
        {
            if (Source == ControllerHotkeySource.XInput)
            {
                return XInputTokens
                    .Where(token => (Buttons & token.Value) != 0)
                    .Select(token => token.Key);
            }

            var tokens = new List<string>();
            for (var index = 0; index < DInputButtonCount; index++)
            {
                if ((Buttons & (1UL << index)) != 0)
                {
                    tokens.Add((index + 1).ToString(CultureInfo.InvariantCulture));
                }
            }

            tokens.AddRange(DInputPovTokens
                .Where(token => (Buttons & token.Value) != 0)
                .Select(token => token.Key));
            return tokens;
        }

        private static bool TryParseToken(ControllerHotkeySource source, string token, out ulong bit)
        {
            bit = 0;
            if (source == ControllerHotkeySource.XInput)
            {
                foreach (var entry in XInputTokens.Concat(XInputTokenAliases))
                {
                    if (string.Equals(entry.Key, token, StringComparison.OrdinalIgnoreCase))
                    {
                        bit = entry.Value;
                        return true;
                    }
                }

                return false;
            }

            foreach (var entry in DInputPovTokens)
            {
                if (string.Equals(entry.Key, token, StringComparison.OrdinalIgnoreCase))
                {
                    bit = entry.Value;
                    return true;
                }
            }

            if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
                number >= 1 &&
                number <= DInputButtonCount)
            {
                bit = 1UL << (number - 1);
                return true;
            }

            return false;
        }
    }
}
