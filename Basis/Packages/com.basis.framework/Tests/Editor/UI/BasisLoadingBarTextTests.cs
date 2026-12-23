using Basis.BasisUI;
using Basis.Scripts.UI.UI_Panels;
using NUnit.Framework;

namespace Basis.Tests.UI
{
    public class BasisLoadingBarTextTests
    {
        [SetUp]
        public void SetUp()
        {
            BasisLoadStage.SetTranslations(null);
        }

        [TearDown]
        public void TearDown()
        {
            BasisLoadStage.SetTranslations(key => BasisLocalization.TryGet(key, out string text) ? text : null);
        }

        [Test]
        public void TextHoldsStageCountPercentageElapsedAndRemaining()
        {
            Assert.AreEqual("Loading textures 142/310 \u00B7 38% \u00B7 12 s \u00B7 ~20 s left", BasisUILoadingBar.FormatDisplay(38f, "Loading textures 142/310", 12.3d, 19.6d));
            Assert.AreEqual("38%", BasisUILoadingBar.FormatDisplay(38f, string.Empty));
            Assert.AreEqual("1:05", BasisUILoadingBar.FormatDuration(65.9d));
        }

        [Test]
        public void RemainingTimeWaitsForASettledEstimate()
        {
            LoadingOperationData operation = new LoadingOperationData("x", 20f, "a") { StartedAt = 0d };
            Assert.Less(operation.Remaining(4d), 0d);
            operation.Percentage = 25f;
            Assert.Less(operation.Remaining(5d), 0d);
            operation.Percentage = 30f;
            Assert.AreEqual(14d, operation.Remaining(6d), 0.01d);
            operation.Percentage = 99f;
            Assert.Less(operation.Remaining(20d), 0d);
        }
    }
}
