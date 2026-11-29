using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Services.UI.Controller;

namespace PlayniteAchievements.Services.Tests
{
    [TestClass]
    public class ControllerChordTests
    {
        private const ulong Back = ControllerHotkeyGesture.XInputBack;
        private const ulong Y = ControllerHotkeyGesture.XInputY;
        private const ulong A = ControllerHotkeyGesture.XInputA;

        [TestMethod]
        public void Press_CompletesTheFullHeldSet()
        {
            Assert.IsTrue(ControllerChord.TryGetPressedChord(Change(Back, Back | Y), out var chord));
            Assert.AreEqual("XInput: View+Y", chord.ToString());
        }

        [TestMethod]
        public void Release_NeverCompletesAChord()
        {
            Assert.IsFalse(ControllerChord.TryGetPressedChord(Change(Back | Y, Back), out _));
            Assert.IsFalse(ControllerChord.TryGetPressedChord(Change(Y, 0), out _));
        }

        [TestMethod]
        public void ExtraHeldButton_ProducesADifferentChord()
        {
            Assert.IsTrue(ControllerChord.TryGetPressedChord(Change(A | Back, A | Back | Y), out var chord));
            Assert.AreNotEqual(Gesture(Back | Y), chord);
        }

        [TestMethod]
        public void RepressAfterRelease_FiresAgain()
        {
            Assert.IsTrue(ControllerChord.TryGetPressedChord(Change(Back, Back | Y), out var first));
            Assert.IsFalse(ControllerChord.TryGetPressedChord(Change(Back | Y, Back), out _));
            Assert.IsTrue(ControllerChord.TryGetPressedChord(Change(Back, Back | Y), out var second));
            Assert.AreEqual(first, second);
        }

        [TestMethod]
        public void Capture_CommitsUnionOnFullRelease()
        {
            var capture = new ControllerChordCapture();
            Assert.IsNull(capture.Observe(Change(0, Back)));
            Assert.IsNull(capture.Observe(Change(Back, Back | Y)));
            Assert.AreEqual(Gesture(Back | Y), capture.Pending);
            Assert.IsNull(capture.Observe(Change(Back | Y, Y)));

            var captured = capture.Observe(Change(Y, 0));
            Assert.AreEqual("XInput: View+Y", captured?.ToString());
            Assert.IsTrue(capture.Pending.IsEmpty);
        }

        [TestMethod]
        public void Capture_TracksControllersSeparately()
        {
            var capture = new ControllerChordCapture();
            Assert.IsNull(capture.Observe(Change(0, Back, "XInput:0")));
            Assert.IsNull(capture.Observe(Change(0, Y, "XInput:1")));

            var captured = capture.Observe(Change(Y, 0, "XInput:1"));
            Assert.AreEqual("XInput: Y", captured?.ToString());
        }

        private static ControllerStateChange Change(ulong previous, ulong current, string device = "XInput:0")
        {
            return new ControllerStateChange(device, ControllerHotkeySource.XInput, previous, current);
        }

        private static ControllerHotkeyGesture Gesture(ulong buttons)
        {
            return ControllerHotkeyGesture.FromButtons(ControllerHotkeySource.XInput, buttons);
        }
    }
}
