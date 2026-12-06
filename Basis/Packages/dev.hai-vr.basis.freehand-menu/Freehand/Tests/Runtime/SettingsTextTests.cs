using HVR.Freehand.Internal;
using NUnit.Framework;

namespace HVR.Freehand.Tests
{
    // The settings text is what players have on disk: these tests pin its exact form (see FreehandMenuSettings.cs).
    public class SettingsTextTests
    {
        private const string Defaults = "00110110130013221501183f1001320";   // language 0, every option at its default

        [Test]
        public void Defaults_AreWrittenAsBefore()
        {
            Assert.AreEqual(Defaults, new FreehandMenuSettings().Encode(0));
        }

        [Test]
        public void EveryOption_SurvivesTheText()
        {
            var a = new FreehandMenuSettings
            {
                Sound = 0, Share = 0, SeeOthers = 0, CenterVr = 0, RootTitle = 0, StickSelect = 1, HoldClick = 0, CloseButton = 0,
                LockBookmarks = 2, Snap = 5, Background = 64, Brightness = 37, TextChroma = 200, TextHue = 359, Shadow = 100, TextSize = 3, TextSizeDesktop = 0, MenuBackground = 35,
                ContentLanguage = 2,
            };
            a.ApplyShare();
            string text = a.Encode(7);
            var b = new FreehandMenuSettings();
            int bookmarkAt;
            Assert.AreEqual(7, b.Decode(text + "|0041", out bookmarkAt));
            Assert.AreEqual(text.Length, bookmarkAt);
            Assert.AreEqual(text, b.Encode(7));
            Assert.AreEqual(35, b.MenuBackground);
            Assert.AreEqual(2, b.ContentLanguage);
            Assert.AreEqual(1, b.AvatarVisible);
            Assert.AreEqual(1, b.Visible);
        }

        [Test]
        public void TheFourOldCentringChoices_BecomeTheVrSwitch()
        {
            string[] saved = { "0", "1", "2", "3" };   // OFF, Desktop only, VR only, Desktop and VR
            int[] vr = { 0, 0, 1, 1 };
            for (int i = 0; i < saved.Length; i++)
            {
                var s = new FreehandMenuSettings { CenterVr = (byte)(1 - vr[i]) };
                int bookmarkAt;
                s.Decode(Defaults.Substring(0, 9) + saved[i] + Defaults.Substring(10), out bookmarkAt);
                Assert.AreEqual(vr[i], s.CenterVr, "saved " + saved[i]);
            }
        }

        [Test]
        public void OldShortTexts_AreAccepted()
        {
            var s = new FreehandMenuSettings();
            int bookmarkAt;
            Assert.AreEqual(2, s.Decode("210", out bookmarkAt));   // (the 1 was "Mirror left hand": no longer read)
            Assert.AreEqual(0, s.Sound);
            Assert.AreEqual(-1, bookmarkAt);
            Assert.AreEqual(1, s.TextSize);   // untouched: the default
        }

        [Test]
        public void ATextWithoutTheNonVrSize_GivesBothSizesTheOneItHad()
        {
            var a = new FreehandMenuSettings { TextSize = 3, TextSizeDesktop = 0 };
            string text = a.Encode(0);
            string old = text.Substring(0, text.Length - 4);   // as written before Text size (Non-VR), Background opacity and User-content language existed
            var s = new FreehandMenuSettings();
            int bookmarkAt;
            s.Decode(old + "|0041", out bookmarkAt);
            Assert.AreEqual(3, s.TextSize);
            Assert.AreEqual(3, s.TextSizeDesktop);
        }

        [Test]
        public void ATextWithoutTheBackgroundOpacity_HasTheDefault()
        {
            var a = new FreehandMenuSettings { MenuBackground = 0 };
            string text = a.Encode(0);
            string old = text.Substring(0, text.Length - 3);   // as written before Background opacity and User-content language existed
            var s = new FreehandMenuSettings { MenuBackground = 20 };
            int bookmarkAt;
            s.Decode(old + "|0041", out bookmarkAt);
            Assert.AreEqual(50, s.MenuBackground, "the digits of the bookmarks are not read as the opacity");
            Assert.AreEqual(old.Length, bookmarkAt);
            s.Decode(text + "|0041", out bookmarkAt);
            Assert.AreEqual(0, s.MenuBackground);
        }

        [Test]
        public void ATextWithoutTheUserContentLanguage_HasTheDefault()
        {
            string text = new FreehandMenuSettings { MenuBackground = 35 }.Encode(0);
            string old = text.Substring(0, text.Length - 1);
            var s = new FreehandMenuSettings { ContentLanguage = 3 };
            int bookmarkAt;
            s.Decode(old + "|0031", out bookmarkAt);
            Assert.AreEqual(0, s.ContentLanguage, "the digits of the bookmarks are not read as the choice");
            Assert.AreEqual(35, s.MenuBackground);
            Assert.AreEqual(old.Length, bookmarkAt);
        }

        [Test]
        public void ALanguageOfTwoDigits_DoesNotShiftTheOptions()
        {
            var a = new FreehandMenuSettings { Sound = 0, MenuBackground = 35, ContentLanguage = 1 };
            var b = new FreehandMenuSettings();
            int bookmarkAt;
            b.Decode(a.Encode(17), out bookmarkAt);
            Assert.AreEqual(a.Encode(0), b.Encode(0));
        }

        [Test]
        public void SavedHoldClickOn_IsForcedOff()
        {
            var a = new FreehandMenuSettings { HoldClick = 1 };
            string saved = a.Encode(0);
            var s = new FreehandMenuSettings { HoldClick = 1 };
            int bookmarkAt;
            s.Decode(saved, out bookmarkAt);
            Assert.AreEqual(0, s.HoldClick);
            Assert.AreEqual(0, new FreehandMenuSettings().HoldClick, "OFF by default");
        }

        [Test]
        public void Hex_RoundTrips()
        {
            string k = "prop|uuid|menu|0 é日";
            string h = FreehandMenuSettings.HexEncode(k);
            Assert.AreEqual(k, FreehandMenuSettings.HexDecode(h, 0, h.Length));
        }
    }
}
