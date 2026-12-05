using HVR.Freehand.Internal;
using NUnit.Framework;

namespace HVR.Freehand.Tests
{
    // The four ways of opening the menu that only Basis' Settings has (FreehandOpenSettings): the defaults, and the text they are saved as.
    public class OpenSettingsTests
    {
        [Test]
        public void Defaults_AreRightStickAndHold()
        {
            var s = new FreehandOpenSettings();
            Assert.IsFalse(s.StickOpens(0));
            Assert.IsTrue(s.StickOpens(1));
            Assert.IsTrue(s.HoldMainMenu);
            Assert.IsFalse(s.RKey);
            Assert.AreEqual("0110", s.Encode());
        }

        [Test]
        public void EverySwitch_SurvivesTheText()
        {
            var a = new FreehandOpenSettings { LeftStick = true, RightStick = false, HoldMainMenu = false, RKey = false };
            var b = new FreehandOpenSettings();
            b.Decode(a.Encode());
            Assert.AreEqual("1000", b.Encode());
        }

        [Test]
        public void ABadOrShortText_LeavesTheRestAsItWas()
        {
            var s = new FreehandOpenSettings();
            s.Decode("1x");   // (the left stick goes ON; the others keep their defaults, the R key's being OFF)
            Assert.AreEqual("1110", s.Encode());
            s.Decode(null);
            s.Decode("");
            Assert.AreEqual("1110", s.Encode());
        }
    }
}
