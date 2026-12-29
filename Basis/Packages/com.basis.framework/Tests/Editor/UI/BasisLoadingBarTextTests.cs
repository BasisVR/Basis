using Basis.Scripts.UI.UI_Panels;
using NUnit.Framework;

namespace Basis.Tests.UI
{
    public class BasisLoadingBarTextTests
    {
        [Test]
        public void PercentageOnlyGoesBackForANewStart()
        {
            Assert.AreEqual(60f, LoadingOperationData.Hold(60f, 41f));
            Assert.AreEqual(61f, LoadingOperationData.Hold(60f, 61f));
            Assert.AreEqual(0f, LoadingOperationData.Hold(60f, 0f));
        }
    }
}
