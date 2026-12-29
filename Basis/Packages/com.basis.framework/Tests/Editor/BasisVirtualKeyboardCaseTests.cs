using Basis.BasisUI;
using NUnit.Framework;

namespace Basis.Tests
{
    public class BasisVirtualKeyboardCaseTests
    {
        [TestCase("a", false, false, "a")]
        [TestCase("a", true, false, "A")]
        [TestCase("a", false, true, "A")]
        [TestCase("a", true, true, "a")]
        [TestCase("1", true, false, "1")]
        [TestCase("1", false, true, "!")]
        [TestCase("1", true, true, "!")]
        public void CapsTurnsLettersOnly_ShiftTurnsSymbolsToo(string key, bool caps, bool shift, string typed)
        {
            Assert.That(BasisMenuVirtualKeyboardPanel.GetDisplayChar(key, caps, shift), Is.EqualTo(typed));
        }
    }
}
