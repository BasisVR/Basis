using Basis.BasisUI;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.UI
{
    public class BasisReadableTextTests
    {
        private static readonly Color Button = new Color(0.426f, 0.412f, 0.572f);

        [Test]
        public void EveryHueIsReadableOnAButton()
        {
            for (int Hue = 0; Hue < 360; Hue += 5)
            {
                foreach (float saturation in new[] { 0.3f, 0.8f, 1f })
                {
                    foreach (float value in new[] { 0f, 0.4f, 1f })
                    {
                        Color text = SettingsProviderTrackerSettings.ReadableOn(Color.HSVToRGB(Hue / 360f, saturation, value), Button);
                        Assert.GreaterOrEqual(SettingsProviderTrackerSettings.Contrast(text, Button), SettingsProviderTrackerSettings.ReadableContrast);
                    }
                }
            }
        }

        [Test]
        public void AReadableColourStaysAsItIs()
        {
            Color yellow = new Color(1f, 1f, 0.6f);
            Assert.AreEqual(yellow, SettingsProviderTrackerSettings.ReadableOn(yellow, Button));
            Color blue = new Color(0.2f, 0.25f, 1f);
            Assert.AreEqual(blue, SettingsProviderTrackerSettings.ReadableOn(blue, Color.white));
        }

        [Test]
        public void OnALightButtonTheTextGetsDarker()
        {
            Color text = SettingsProviderTrackerSettings.ReadableOn(Color.yellow, Color.white);
            Assert.Less(text.r, 1f);
            Assert.GreaterOrEqual(SettingsProviderTrackerSettings.Contrast(text, Color.white), SettingsProviderTrackerSettings.ReadableContrast);
        }
    }
}
