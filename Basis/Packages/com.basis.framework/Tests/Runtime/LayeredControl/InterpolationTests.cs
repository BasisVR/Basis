using System;
using NUnit.Framework;
using UnityEngine;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// ControlledInterpolation: Recommended / OkLab / Unity / Spherical / Euler.
    public class InterpolationTests : LayeredControlFixture
    {
        private static object Lerp(object a, object b, float t, ControlledInterpolation mode) => LayeredControlInterpolation.Interpolate(a, b, t, mode);

        // ---------- Independent OkLab reference (double precision, https://bottosson.github.io/posts/oklab/) ----------

        private static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        private static double LinearToSrgb(double c) => c <= 0 ? 0 : c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;

        private static double[] ToLab(Color c)
        {
            double r = SrgbToLinear(c.r), g = SrgbToLinear(c.g), b = SrgbToLinear(c.b);
            var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
            var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
            var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
            return new[]
            {
                0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s,
            };
        }

        private static Color FromLab(double[] lab, float alpha)
        {
            var l = lab[0] + 0.3963377774 * lab[1] + 0.2158037573 * lab[2];
            var m = lab[0] - 0.1055613458 * lab[1] - 0.0638541728 * lab[2];
            var s = lab[0] - 0.0894841775 * lab[1] - 1.2914855480 * lab[2];
            l = l * l * l; m = m * m * m; s = s * s * s;
            var r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
            var g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
            var b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
            return new Color((float)LinearToSrgb(r), (float)LinearToSrgb(g), (float)LinearToSrgb(b), alpha);
        }

        private static Color RefOkLab(Color a, Color b, float t)
        {
            var la = ToLab(a);
            var lb = ToLab(b);
            var lab = new double[3];
            for (var k = 0; k < 3; k++) lab[k] = la[k] + (lb[k] - la[k]) * t;
            return FromLab(lab, a.a + (b.a - a.a) * t);
        }

        private static Color RefOkLabMean(Color[] colors, float[] weights)
        {
            var lab = new double[3];
            double alpha = 0, total = 0;
            for (var i = 0; i < colors.Length; i++)
            {
                var l = ToLab(colors[i]);
                for (var k = 0; k < 3; k++) lab[k] += l[k] * weights[i];
                alpha += colors[i].a * weights[i];
                total += weights[i];
            }
            for (var k = 0; k < 3; k++) lab[k] /= total;
            return FromLab(lab, (float)(alpha / total));
        }

        private const float ColorEps = 2e-3f;

        // ---------- defaults ----------

        [Test]
        public void Default_IsRecommended()
        {
            Assert.AreEqual(ControlledInterpolation.Recommended, new ControlledProperty().interpolation);
            Assert.AreEqual(ControlledInterpolation.Recommended, default(ControlledInterpolation));
        }

        [TestCase(ControlledInterpolation.Recommended)]
        [TestCase(ControlledInterpolation.OkLab)]
        [TestCase(ControlledInterpolation.Unity)]
        [TestCase(ControlledInterpolation.Spherical)]
        [TestCase(ControlledInterpolation.Euler)]
        public void Numbers_IgnoreMode(ControlledInterpolation mode)
        {
            Assert.AreEqual(2.5f, (float)Lerp(0f, 10f, 0.25f, mode), 1e-5f);
            Assert.AreEqual(5.0, (double)Lerp(0.0, 10.0, 0.5f, mode), 1e-9);
            Assert.AreEqual(3, (int)Lerp(0, 10, 0.25f, mode)); // 2.5 rounds to 3
        }

        // ---------- OkLab on colors ----------

        [TestCase(0f)]
        [TestCase(1f)]
        public void OkLab_Endpoints_GiveBackTheInputs(float t)
        {
            var a = new Color(0.9f, 0.2f, 0.1f, 0.3f);
            var b = new Color(0.1f, 0.4f, 0.8f, 0.9f);
            Near(t == 0f ? a : b, (Color)Lerp(a, b, t, ControlledInterpolation.OkLab), ColorEps);
        }

        [TestCase(0.25f)]
        [TestCase(0.5f)]
        [TestCase(0.75f)]
        public void OkLab_RedToBlue_MatchesReference(float t)
        {
            Near(RefOkLab(Color.red, Color.blue, t), (Color)Lerp(Color.red, Color.blue, t, ControlledInterpolation.OkLab), ColorEps);
        }

        [Test] public void OkLab_BlackToWhite_MatchesReference() => Near(RefOkLab(Color.black, Color.white, 0.5f), (Color)Lerp(Color.black, Color.white, 0.5f, ControlledInterpolation.OkLab), ColorEps);
        [Test] public void OkLab_GreenToMagenta_MatchesReference() => Near(RefOkLab(Color.green, Color.magenta, 0.5f), (Color)Lerp(Color.green, Color.magenta, 0.5f, ControlledInterpolation.OkLab), ColorEps);
        [Test] public void OkLab_YellowToCyan_MatchesReference() => Near(RefOkLab(Color.yellow, Color.cyan, 0.3f), (Color)Lerp(Color.yellow, Color.cyan, 0.3f, ControlledInterpolation.OkLab), ColorEps);

        [Test]
        public void OkLab_SameColor_StaysTheSame()
        {
            var c = new Color(0.3f, 0.6f, 0.2f, 1f);
            Near(c, (Color)Lerp(c, c, 0.5f, ControlledInterpolation.OkLab), ColorEps);
        }

        [Test]
        public void OkLab_DiffersFromUnityLerp()
        {
            var oklab = (Color)Lerp(Color.red, Color.blue, 0.5f, ControlledInterpolation.OkLab);
            var unity = Color.Lerp(Color.red, Color.blue, 0.5f);
            Assert.That(((Vector4)oklab - (Vector4)unity).magnitude, Is.GreaterThan(0.05f));
        }

        [Test]
        public void OkLab_Alpha_IsLinear()
        {
            var a = new Color(1, 0, 0, 0f);
            var b = new Color(0, 0, 1, 1f);
            Assert.AreEqual(0.25f, ((Color)Lerp(a, b, 0.25f, ControlledInterpolation.OkLab)).a, 1e-5f);
        }

        [Test]
        public void OkLab_HDR_WhenForced_IsFinite()
        {
            var c = (Color)Lerp(new Color(4f, 0.5f, 0f), new Color(0f, 0f, 8f), 0.5f, ControlledInterpolation.OkLab);
            Assert.IsFalse(float.IsNaN(c.r) || float.IsNaN(c.g) || float.IsNaN(c.b), c.ToString());
            Assert.IsFalse(float.IsInfinity(c.r) || float.IsInfinity(c.g) || float.IsInfinity(c.b), c.ToString());
        }

        // ---------- Recommended on colors (HDR special case, like Vixxy's OklabWhenPossible) ----------

        [Test]
        public void Recommended_Color_UsesOkLab()
        {
            Near(RefOkLab(Color.red, Color.blue, 0.5f), (Color)Lerp(Color.red, Color.blue, 0.5f, ControlledInterpolation.Recommended), ColorEps);
        }

        [Test]
        public void Recommended_Color_ComponentExactly1_IsNotHDR()
        {
            var a = new Color(1f, 1f, 1f);
            Near(RefOkLab(a, Color.blue, 0.5f), (Color)Lerp(a, Color.blue, 0.5f, ControlledInterpolation.Recommended), ColorEps);
        }

        [Test]
        public void Recommended_Color_HDRAbove_UsesUnityLerp()
        {
            var hdr = new Color(2f, 0f, 0f);
            Near(Color.LerpUnclamped(hdr, Color.blue, 0.5f), (Color)Lerp(hdr, Color.blue, 0.5f, ControlledInterpolation.Recommended));
        }

        [Test]
        public void Recommended_Color_HDRBelow_UsesUnityLerp()
        {
            var hdr = new Color(0f, 0f, 3f);
            Near(Color.LerpUnclamped(Color.red, hdr, 0.25f), (Color)Lerp(Color.red, hdr, 0.25f, ControlledInterpolation.Recommended));
        }

        [Test]
        public void Recommended_Color_AlphaAbove1_IsNotHDR()
        {
            // Like Vixxy, only RGB decides.
            var a = new Color(1f, 0f, 0f, 2f);
            Near(RefOkLab(a, Color.blue, 0.5f), (Color)Lerp(a, Color.blue, 0.5f, ControlledInterpolation.Recommended), ColorEps);
        }

        [Test]
        public void Unity_Color_IsColorLerp()
        {
            Near(Color.Lerp(Color.red, Color.blue, 0.3f), (Color)Lerp(Color.red, Color.blue, 0.3f, ControlledInterpolation.Unity));
        }

        [TestCase(ControlledInterpolation.Spherical)]
        [TestCase(ControlledInterpolation.Euler)]
        public void NotApplicable_Color_BehavesAsRecommended(ControlledInterpolation mode)
        {
            Near((Color)Lerp(Color.red, Color.blue, 0.4f, ControlledInterpolation.Recommended), (Color)Lerp(Color.red, Color.blue, 0.4f, mode));
            var hdr = new Color(5f, 0f, 0f);
            Near((Color)Lerp(hdr, Color.blue, 0.4f, ControlledInterpolation.Recommended), (Color)Lerp(hdr, Color.blue, 0.4f, mode));
        }

        // ---------- Vector3 ----------

        [Test]
        public void Recommended_Vector3_ColorLike_UsesOkLab()
        {
            var a = new Vector3(1, 0, 0);
            var b = new Vector3(0, 0, 1);
            var expected = RefOkLab(Color.red, Color.blue, 0.5f);
            Near(new Vector3(expected.r, expected.g, expected.b), (Vector3)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended), ColorEps);
        }

        [Test]
        public void Recommended_Vector3_AboveOne_UsesUnityLerp()
        {
            var a = new Vector3(2, 0, 0);
            var b = new Vector3(0, 0, 1);
            Near(Vector3.Lerp(a, b, 0.5f), (Vector3)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended));
        }

        [Test]
        public void Recommended_Vector3_Negative_UsesUnityLerp()
        {
            var a = new Vector3(-1, 0.5f, 0.5f);
            var b = new Vector3(0, 0, 1);
            Near(Vector3.Lerp(a, b, 0.5f), (Vector3)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended));
        }

        [Test] public void Unity_Vector3_IsLerp() => Near(new Vector3(1, 2, 3), (Vector3)Lerp(Vector3.zero, new Vector3(4, 8, 12), 0.25f, ControlledInterpolation.Unity));
        [Test] public void Euler_Vector3_IsPerAxisLerp() => Near(new Vector3(45, 90, 180), (Vector3)Lerp(Vector3.zero, new Vector3(90, 180, 360), 0.5f, ControlledInterpolation.Euler));

        [Test]
        public void Spherical_Vector3_IsSlerp()
        {
            var r = (Vector3)Lerp(Vector3.right, Vector3.forward, 0.5f, ControlledInterpolation.Spherical);
            Near(Vector3.Slerp(Vector3.right, Vector3.forward, 0.5f), r);
            Near(1f, r.magnitude);
        }

        [Test]
        public void Spherical_Vector3_InterpolatesMagnitude()
        {
            var r = (Vector3)Lerp(Vector3.right, Vector3.forward * 3f, 0.5f, ControlledInterpolation.Spherical);
            Near(2f, r.magnitude);
        }

        [Test]
        public void OkLab_Vector3_EvenOutOfRange_IsFinite()
        {
            var r = (Vector3)Lerp(new Vector3(-2, 5, 0), new Vector3(3, -1, 0.5f), 0.5f, ControlledInterpolation.OkLab);
            Assert.IsFalse(float.IsNaN(r.x) || float.IsNaN(r.y) || float.IsNaN(r.z), r.ToString());
        }

        // ---------- Vector4 ----------

        [Test]
        public void Recommended_Vector4_ColorLike_UsesOkLab_WithWAsAlpha()
        {
            var a = new Vector4(1, 0, 0, 0);
            var b = new Vector4(0, 0, 1, 1);
            var expected = RefOkLab(new Color(1, 0, 0, 0), new Color(0, 0, 1, 1), 0.5f);
            Near((Vector4)expected, (Vector4)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended), ColorEps);
        }

        [Test]
        public void Recommended_Vector4_WAbove1_StillColorLike()
        {
            var a = new Vector4(1, 0, 0, 5);
            var b = new Vector4(0, 0, 1, 1);
            var r = (Vector4)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended);
            var expected = RefOkLab(Color.red, Color.blue, 0.5f);
            Near(new Vector3(expected.r, expected.g, expected.b), (Vector3)r, ColorEps);
            Near(3f, r.w);
        }

        [Test]
        public void Recommended_Vector4_HDR_UsesUnityLerp()
        {
            var a = new Vector4(0, 4, 0, 1);
            var b = new Vector4(1, 0, 0, 0);
            Near(Vector4.Lerp(a, b, 0.5f), (Vector4)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended));
        }

        [Test] public void Unity_Vector4_IsLerp() => Near(new Vector4(1, 2, 3, 4), (Vector4)Lerp(Vector4.zero, new Vector4(2, 4, 6, 8), 0.5f, ControlledInterpolation.Unity));

        [Test]
        public void Spherical_Vector4_SlerpsXYZ_LerpsW()
        {
            var a = new Vector4(1, 0, 0, 0);
            var b = new Vector4(0, 0, 1, 10);
            var r = (Vector4)Lerp(a, b, 0.5f, ControlledInterpolation.Spherical);
            Near(Vector3.Slerp(Vector3.right, Vector3.forward, 0.5f), (Vector3)r);
            Near(5f, r.w);
        }

        [Test]
        public void Euler_Vector4_BehavesAsRecommended()
        {
            var a = new Vector4(1, 0, 0, 1);
            var b = new Vector4(0, 0, 1, 1);
            Near((Vector4)Lerp(a, b, 0.5f, ControlledInterpolation.Recommended), (Vector4)Lerp(a, b, 0.5f, ControlledInterpolation.Euler));
        }

        // ---------- Vector2 ----------

        [TestCase(ControlledInterpolation.Recommended)]
        [TestCase(ControlledInterpolation.OkLab)]
        [TestCase(ControlledInterpolation.Unity)]
        [TestCase(ControlledInterpolation.Euler)]
        public void Vector2_IsLerp(ControlledInterpolation mode)
        {
            Near(new Vector2(0.5f, 0.5f), (Vector2)Lerp(Vector2.right, Vector2.up, 0.5f, mode));
        }

        [Test]
        public void Spherical_Vector2_IsSlerp()
        {
            var r = (Vector2)Lerp(Vector2.right, Vector2.up, 0.5f, ControlledInterpolation.Spherical);
            Near(new Vector2(Mathf.Sqrt(0.5f), Mathf.Sqrt(0.5f)), r);
        }

        // ---------- Quaternion ----------

        [TestCase(ControlledInterpolation.Recommended)]
        [TestCase(ControlledInterpolation.Spherical)]
        [TestCase(ControlledInterpolation.OkLab)]
        public void Quaternion_Slerp(ControlledInterpolation mode)
        {
            var a = Quaternion.identity;
            var b = Quaternion.Euler(0, 90, 0);
            Near(Quaternion.Slerp(a, b, 0.3f), (Quaternion)Lerp(a, b, 0.3f, mode));
            Near(Quaternion.Euler(0, 27, 0), (Quaternion)Lerp(a, b, 0.3f, mode));
        }

        [Test]
        public void Unity_Quaternion_IsQuaternionLerp()
        {
            var a = Quaternion.identity;
            var b = Quaternion.Euler(0, 170, 0);
            var r = (Quaternion)Lerp(a, b, 0.3f, ControlledInterpolation.Unity);
            Near(Quaternion.Lerp(a, b, 0.3f), r);
            Assert.That(Quaternion.Angle(r, Quaternion.Slerp(a, b, 0.3f)), Is.GreaterThan(0.5f), "nlerp differs from slerp over a wide angle");
        }

        [Test]
        public void Euler_Quaternion_SingleAxis_ShortestWay()
        {
            var a = Quaternion.Euler(0, 350, 0);
            var b = Quaternion.Euler(0, 10, 0);
            Near(Quaternion.Euler(0, 0, 0), (Quaternion)Lerp(a, b, 0.5f, ControlledInterpolation.Euler));
        }

        [Test]
        public void Euler_Quaternion_PerAxis()
        {
            var a = Quaternion.Euler(10, 20, 30);
            var b = Quaternion.Euler(30, 60, 90);
            Near(Quaternion.Euler(20, 40, 60), (Quaternion)Lerp(a, b, 0.5f, ControlledInterpolation.Euler), 0.05f);
        }

        [Test]
        public void Euler_Quaternion_DiffersFromSlerp_OnMultipleAxes()
        {
            var a = Quaternion.Euler(0, 0, 0);
            var b = Quaternion.Euler(80, 80, 0);
            var euler = (Quaternion)Lerp(a, b, 0.5f, ControlledInterpolation.Euler);
            var slerp = Quaternion.Slerp(a, b, 0.5f);
            Assert.That(Quaternion.Angle(euler, slerp), Is.GreaterThan(1f));
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void Quaternion_AllModes_Endpoints(float t)
        {
            var a = Quaternion.Euler(10, 20, 30);
            var b = Quaternion.Euler(-40, 100, 5);
            foreach (ControlledInterpolation mode in Enum.GetValues(typeof(ControlledInterpolation)))
            {
                Near(t == 0f ? a : b, (Quaternion)Lerp(a, b, t, mode), 0.05f);
            }
        }

        // ---------- through ControlledProperty (layers and Mix) ----------

        [Test]
        public void Property_Layer_UsesItsMode()
        {
            var okLab = Prop(T, Color.red, F("c")).With(O(0.5f, Color.blue));
            okLab.interpolation = ControlledInterpolation.OkLab;
            Assert.IsTrue(okLab.TryApply());
            Near(RefOkLab(Color.red, Color.blue, 0.5f), T.c, ColorEps);

            var unity = Prop(T, Color.red, F("c")).With(O(0.5f, Color.blue));
            unity.interpolation = ControlledInterpolation.Unity;
            Assert.IsTrue(unity.TryApply());
            Near(Color.Lerp(Color.red, Color.blue, 0.5f), T.c);
        }

        [Test]
        public void Property_Default_UsesOkLabForColors()
        {
            Assert.IsTrue(Prop(T, Color.red, F("c")).With(O(0.5f, Color.blue)).TryApply());
            Near(RefOkLab(Color.red, Color.blue, 0.5f), T.c, ColorEps);
        }

        [Test]
        public void Property_Default_UsesSlerpForQuaternions()
        {
            Assert.IsTrue(Prop(T, Quaternion.identity, F("q")).With(O(0.5f, Quaternion.Euler(0, 120, 0))).TryApply());
            Near(Quaternion.Euler(0, 60, 0), T.q);
        }

        [Test]
        public void Property_TranslucentStack_OkLab()
        {
            var p = Prop(T, Color.red, F("c")).With(O(0.5f, Color.green), O(0.5f, Color.blue));
            p.interpolation = ControlledInterpolation.OkLab;
            Assert.IsTrue(p.TryApply());
            Near(RefOkLab(RefOkLab(Color.red, Color.blue, 0.5f), Color.green, 0.5f), T.c, ColorEps);
        }

        [Test]
        public void Mix_TwoColors_OkLab_IsTheMidpoint()
        {
            Assert.IsTrue(Prop(T, Color.black, F("c")).With(M(1f, O(1f, Color.red), O(1f, Color.blue))).TryApply());
            Near(RefOkLab(Color.red, Color.blue, 0.5f), T.c, ColorEps);
        }

        [Test]
        public void Mix_ThreeColors_OkLab_IsTheWeightedMeanInOkLab()
        {
            var colors = new[] { Color.red, Color.green, new Color(0.2f, 0.3f, 0.9f, 0.5f) };
            var weights = new[] { 0.5f, 0.25f, 1f };
            var p = Prop(T, Color.black, F("c")).With(M(1f, O(weights[0], colors[0]), O(weights[1], colors[1]), O(weights[2], colors[2])));
            p.interpolation = ControlledInterpolation.OkLab;
            Assert.IsTrue(p.TryApply());
            Near(RefOkLabMean(colors, weights), T.c, ColorEps);
        }

        [Test]
        public void Mix_HDRColors_Recommended_IsTheLinearWeightedMean()
        {
            var a = new Color(4f, 0f, 0f, 1f);
            var b = new Color(0f, 2f, 0f, 1f);
            Assert.IsTrue(Prop(T, Color.black, F("c")).With(M(1f, O(1f, a), O(0.5f, b))).TryApply());
            Near((a * 1f + b * 0.5f) / 1.5f, T.c);
        }

        [Test]
        public void Mix_Quaternions_Slerp_TwoItems()
        {
            Assert.IsTrue(Prop(T, Quaternion.identity, F("q")).With(M(1f, O(1f, Quaternion.identity), O(1f, Quaternion.Euler(0, 90, 0)))).TryApply());
            Near(Quaternion.Euler(0, 45, 0), T.q);
        }

        [Test]
        public void Mix_Vectors_Spherical()
        {
            var p = Prop(T, Vector3.zero, F("v3")).With(M(1f, O(1f, Vector3.right), O(1f, Vector3.forward)));
            p.interpolation = ControlledInterpolation.Spherical;
            Assert.IsTrue(p.TryApply());
            Near(Vector3.Slerp(Vector3.right, Vector3.forward, 0.5f), T.v3);
        }

        [Test]
        public void ChangingMode_ReEvaluates()
        {
            var p = Prop(T, Color.red, F("c")).With(O(0.5f, Color.blue));
            p.ApplyIfChanged();
            p.interpolation = ControlledInterpolation.Unity;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(Color.Lerp(Color.red, Color.blue, 0.5f), T.c);
            Assert.IsFalse(p.ApplyIfChanged());
        }

        [Test]
        public void ChangingMode_NoEffectOnNumbers_NoWrite()
        {
            var p = Prop(T, 0f, P("Prop")).With(O(0.5f, 10f));
            p.ApplyIfChanged();
            var sets = T.PropSets;
            p.interpolation = ControlledInterpolation.Spherical;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(sets, T.PropSets);
        }
    }
}
