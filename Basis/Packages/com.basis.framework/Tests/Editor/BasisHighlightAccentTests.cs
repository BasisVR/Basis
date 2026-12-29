using Basis.Scripts.BasisSdk.Highlight;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Interactions
{
    /// <summary>Whatever accent the player picks, the kinds of target have to stay apart from each other.</summary>
    public class BasisHighlightAccentTests
    {
        [Test]
        public void KindsStayApart_ForAnyAccent([Values(0f, 0.15f, 0.33f, 0.5f, 0.65f, 0.85f)] float hue, [Values(0f, 0.42f, 1f)] float saturation, [Values(0.2f, 1f)] float value)
        {
            Color accent = Color.HSVToRGB(hue, saturation, value);
            Color take = BasisHighlightAccent.For(BasisTargetKind.Take, accent);
            Color press = BasisHighlightAccent.For(BasisTargetKind.Press, accent);
            Color go = BasisHighlightAccent.For(BasisTargetKind.Go, accent);

            Assert.That(Difference(take, press), Is.GreaterThan(0.3f));
            Assert.That(Difference(take, go), Is.GreaterThan(0.3f));
            Assert.That(Difference(press, go), Is.GreaterThan(0.3f));
        }

        [Test]
        public void Take_IsTheAccentAtFullBrightness()
        {
            Color take = BasisHighlightAccent.For(BasisTargetKind.Take, new Color(0.25f, 0.3f, 0.5f));
            Assert.That(Difference(take, new Color(0.5f, 0.6f, 1f)), Is.LessThan(0.01f));
        }

        private static float Difference(Color a, Color b) => Vector3.Distance(new Vector3(a.r, a.g, a.b), new Vector3(b.r, b.g, b.b));
    }
}
