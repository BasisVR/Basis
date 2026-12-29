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
        public void TextHoldsStageCountPercentageAndElapsed()
        {
            Assert.AreEqual("Loading textures 142/310 \u00B7 38% \u00B7 12 s", BasisUILoadingBar.FormatDisplay(38f, "Loading textures 142/310", 12.3d));
            Assert.AreEqual("38%", BasisUILoadingBar.FormatDisplay(38f, string.Empty));
            Assert.AreEqual("1:05", BasisUILoadingBar.FormatDuration(65.9d));
        }

        [Test]
        public void PercentageOnlyGoesBackForANewStart()
        {
            Assert.AreEqual(60f, LoadingOperationData.Hold(60f, 41f));
            Assert.AreEqual(61f, LoadingOperationData.Hold(60f, 61f));
            Assert.AreEqual(0f, LoadingOperationData.Hold(60f, 0f));
        }
    }
}
