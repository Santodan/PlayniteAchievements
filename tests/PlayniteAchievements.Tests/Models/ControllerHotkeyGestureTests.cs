using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlayniteAchievements.Models.Settings;

namespace PlayniteAchievements.Models.Tests
{
    [TestClass]
    public class ControllerHotkeyGestureTests
    {
        [TestMethod]
        public void TryParse_NormalizesToCanonicalText()
        {
            AssertCanonical("XInput: View+Y", "XInput: View+Y");
            AssertCanonical("xinput:y+view", "XInput: View+Y");
            AssertCanonical("XInput: Back+Start+Guide", "XInput: Xbox+View+Menu");
            AssertCanonical("XInput: A + LT + Xbox", "XInput: Xbox+LT+A");
            AssertCanonical("DInput: 10+4", "DInput: 4+10");
            AssertCanonical("dinput: povup+1", "DInput: 1+PovUp");
            AssertCanonical("DInput: 32", "DInput: 32");
        }

        [TestMethod]
        public void TryParse_BlankIsEmpty()
        {
            Assert.IsTrue(ControllerHotkeyGesture.TryParse("", out var gesture));
            Assert.IsTrue(gesture.IsEmpty);
            Assert.IsTrue(ControllerHotkeyGesture.TryParse(null, out gesture));
            Assert.IsTrue(gesture.IsEmpty);
        }

        [TestMethod]
        public void TryParse_RejectsMalformedText()
        {
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("View+Y", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("XInput:", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("XInput: Z", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("XInput: 4", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("DInput: 0", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("DInput: 33", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("DInput: Y", out _));
            Assert.IsFalse(ControllerHotkeyGesture.TryParse("Keyboard: A", out _));
            Assert.AreEqual(string.Empty, ControllerHotkeyGesture.NormalizeText("XInput: Z"));
        }

        [TestMethod]
        public void Equality_ComparesSourceAndButtons()
        {
            Assert.AreEqual(Parse("XInput: View+Y"), Parse("XInput: Y+View"));
            Assert.AreNotEqual(Parse("XInput: View+Y"), Parse("XInput: Y"));
            Assert.AreNotEqual(Parse("XInput: A"), Parse("DInput: 13"));
            Assert.AreEqual(ControllerHotkeyGesture.Empty, Parse(""));
        }

        [TestMethod]
        public void FromButtons_DropsBitsOutsideTheSource()
        {
            var gesture = ControllerHotkeyGesture.FromButtons(
                ControllerHotkeySource.XInput,
                ControllerHotkeyGesture.XInputA | 0x0800);
            Assert.AreEqual("XInput: A", gesture.ToString());
            Assert.IsTrue(ControllerHotkeyGesture.FromButtons(ControllerHotkeySource.XInput, 0x0800).IsEmpty);
        }

        [TestMethod]
        public void ToDisplayString_FormatsNumberedButtons()
        {
            Assert.AreEqual("View + Y", Parse("XInput: View+Y").ToDisplayString("Button {0}"));
            Assert.AreEqual("Button 4 + Button 10 + Up", Parse("DInput: 10+4+PovUp").ToDisplayString("Button {0}"));
        }

        [TestMethod]
        public void ButtonCount_CountsHeldButtons()
        {
            Assert.AreEqual(1, Parse("XInput: Y").ButtonCount);
            Assert.AreEqual(3, Parse("DInput: 1+2+PovLeft").ButtonCount);
        }

        [TestMethod]
        public void Defaults_ParseAndDoNotCollide()
        {
            var defaults = new[]
            {
                PersistedSettings.DefaultViewAchievementsControllerHotkey,
                PersistedSettings.DefaultManageAchievementsControllerHotkey,
                PersistedSettings.DefaultOverviewControllerHotkey,
                PersistedSettings.DefaultTestUnlockControllerHotkey
            };

            for (var i = 0; i < defaults.Length; i++)
            {
                Assert.AreEqual(defaults[i], ControllerHotkeyGesture.NormalizeText(defaults[i]));
                for (var j = i + 1; j < defaults.Length; j++)
                {
                    Assert.AreNotEqual(Parse(defaults[i]), Parse(defaults[j]));
                }
            }
        }

        private static void AssertCanonical(string input, string expected)
        {
            Assert.AreEqual(expected, Parse(input).ToString(), input);
        }

        private static ControllerHotkeyGesture Parse(string input)
        {
            Assert.IsTrue(ControllerHotkeyGesture.TryParse(input, out var gesture), input);
            return gesture;
        }
    }
}
