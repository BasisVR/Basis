using Basis.BasisUI;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.UI
{
    public class BasisKeyboardRoomTests
    {
        private const float Highest = 540f, Gap = 14f, Least = 420f;

        private static Rect Around(BasisMenuPanel.PanelData data) => new Rect((Vector2)data.PanelPosition - data.PanelSize * 0.5f, data.PanelSize);

        private static Rect Keyboard => Around(BasisMenuVirtualKeyboardPanel.KeyboardPanelData);

        [Test]
        public void SearchEndsAboveTheKeyboardAndStaysOnThePage()
        {
            Rect place = BasisPanelSearchPopup.PlaceAbove(Around(BasisPanelSearchPopup.SearchPanelData), Keyboard, Highest, Gap, Least);
            Assert.AreEqual(Keyboard.yMax + Gap, place.yMin, 0.01f);
            Assert.LessOrEqual(place.yMax, Highest + 0.01f);
            Assert.GreaterOrEqual(place.height, Least);
            Assert.AreEqual(Around(BasisPanelSearchPopup.SearchPanelData).width, place.width, 0.01f);
        }

        [Test]
        public void KeyboardCoversTheBarAndNothingBelowIt()
        {
            Rect bar = Around(BasisMenuPanel.PanelData.Toolbar(string.Empty));
            Assert.AreEqual(bar.yMin, Keyboard.yMin, 0.01f);
            Assert.Greater((int)BasisMenuPanel.PanelLayer.Keyboard, (int)BasisMenuPanel.PanelLayer.MainMenu);
        }

        [Test]
        public void WindowBesideTheKeyboardStays()
        {
            Rect beside = new Rect(Keyboard.xMax + 10f, -400f, 500f, 800f), above = new Rect(-200f, Keyboard.yMax + Gap, 400f, 300f);
            Assert.AreEqual(beside, BasisPanelSearchPopup.PlaceAbove(beside, Keyboard, Highest, Gap, Least));
            Assert.AreEqual(above, BasisPanelSearchPopup.PlaceAbove(above, Keyboard, Highest, Gap, Least));
        }

        [Test]
        public void ListKeepsItsLeastHeightUnderAKeyboardMovedUp()
        {
            Rect high = Keyboard;
            high.y += 500f;
            Rect place = BasisPanelSearchPopup.PlaceAbove(Around(BasisPanelSearchPopup.SearchPanelData), high, Highest, Gap, Least);
            Assert.GreaterOrEqual(place.height, Least - 0.01f);
        }

        [Test]
        public void SmallWindowDoesNotGrow()
        {
            Rect small = new Rect(-100f, -200f, 200f, 440f);
            Assert.LessOrEqual(BasisPanelSearchPopup.PlaceAbove(small, Keyboard, Highest, Gap, Least).height, small.height + 0.01f);
        }
    }
}
