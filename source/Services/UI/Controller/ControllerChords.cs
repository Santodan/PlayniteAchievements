using System.Collections.Generic;
using PlayniteAchievements.Models.Settings;

namespace PlayniteAchievements.Services.UI.Controller
{
    /// <summary>
    /// One controller's held-button mask changing between two polls.
    /// </summary>
    internal sealed class ControllerStateChange
    {
        public ControllerStateChange(string deviceKey, ControllerHotkeySource source, ulong previous, ulong current)
        {
            DeviceKey = deviceKey;
            Source = source;
            Previous = previous;
            Current = current;
        }

        /// <summary>Stable per-slot identity, e.g. "XInput:0" or "DInput:3".</summary>
        public string DeviceKey { get; }

        public ControllerHotkeySource Source { get; }

        public ulong Previous { get; }

        public ulong Current { get; }
    }

    internal static class ControllerChord
    {
        /// <summary>
        /// A chord completes when a button goes down: the full held set at that moment is the chord.
        /// Releases never complete a chord, so lifting one button of a held pair does not fire the
        /// remaining single button, and pressing it again fires the pair again.
        /// </summary>
        public static bool TryGetPressedChord(ControllerStateChange change, out ControllerHotkeyGesture chord)
        {
            chord = ControllerHotkeyGesture.Empty;
            if (change == null || (change.Current & ~change.Previous) == 0)
            {
                return false;
            }

            chord = ControllerHotkeyGesture.FromButtons(change.Source, change.Current);
            return !chord.IsEmpty;
        }
    }

    /// <summary>
    /// Records a binding during settings capture: the union of everything held on one controller,
    /// committed once all of that controller's buttons are released.
    /// </summary>
    internal sealed class ControllerChordCapture
    {
        private readonly Dictionary<string, ulong> _accumulated = new Dictionary<string, ulong>();

        /// <summary>The largest chord held so far on the most recently active controller.</summary>
        public ControllerHotkeyGesture Pending { get; private set; } = ControllerHotkeyGesture.Empty;

        /// <summary>
        /// Feeds one state change. Returns the captured gesture when this change released the last
        /// held button of a controller that held a valid chord; otherwise null.
        /// </summary>
        public ControllerHotkeyGesture Observe(ControllerStateChange change)
        {
            if (change == null)
            {
                return null;
            }

            var current = change.Current & ControllerHotkeyGesture.ValidMask(change.Source);
            _accumulated.TryGetValue(change.DeviceKey, out var accumulated);

            if (current != 0)
            {
                accumulated |= current;
                _accumulated[change.DeviceKey] = accumulated;
                Pending = ControllerHotkeyGesture.FromButtons(change.Source, accumulated);
                return null;
            }

            _accumulated.Remove(change.DeviceKey);
            if (accumulated == 0)
            {
                return null;
            }

            Pending = ControllerHotkeyGesture.Empty;
            return ControllerHotkeyGesture.FromButtons(change.Source, accumulated);
        }
    }
}
