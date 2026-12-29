using NUnit.Framework;
using UnityEngine;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// Overrides as layers: most priority first, initialValue at the bottom.
    public class LayerTests : LayeredControlFixture
    {
        private float Resolve(float initial, params ControlledOverride[] overrides)
        {
            Assert.IsTrue(Prop(T, initial, F("f")).With(overrides).TryApply());
            return T.f;
        }

        [Test] public void NoOverrides_InitialValue() => Near(5f, Resolve(5f));
        [Test] public void Opacity0_Ignored() => Near(5f, Resolve(5f, O(0f, 100f)));
        [Test] public void Opacity1_Wins() => Near(100f, Resolve(5f, O(1f, 100f)));
        [Test] public void Opacity1_HidesEverythingBelow() => Near(1f, Resolve(5f, O(1f, 1f), O(1f, 2f), O(0.5f, 3f)));
        [Test] public void FirstOpaqueWins_EvenWithOpaqueBelow() => Near(2f, Resolve(5f, O(0f, 1f), O(1f, 2f), O(1f, 3f)));
        [Test] public void Half_InterpolatesWithInitial() => Near(5f, Resolve(0f, O(0.5f, 10f)));
        [Test] public void Quarter_InterpolatesWithInitial() => Near(2.5f, Resolve(0f, O(0.25f, 10f)));
        [Test] public void Translucent_OverOpaque() => Near(7f, Resolve(0f, O(0.5f, 10f), O(1f, 4f)));
        [Test] public void Translucent_OverTranslucent() => Near(6.25f, Resolve(0f, O(0.5f, 10f), O(0.5f, 5f)));          // 2.5 then 6.25
        [Test] public void Translucent_Stack_OfThree() => Near(0.5f * 8 + 0.5f * (0.5f * 4 + 0.5f * (0.5f * 2)), Resolve(0f, O(0.5f, 8f), O(0.5f, 4f), O(0.5f, 2f)));
        [Test] public void Translucent_OverIgnored_OverOpaque() => Near(7f, Resolve(100f, O(0.5f, 10f), O(0f, 99f), O(1f, 4f)));
        [Test] public void OpacityAbove1_Clamped() => Near(100f, Resolve(5f, O(5f, 100f)));
        [Test] public void OpacityBelow0_Clamped() => Near(5f, Resolve(5f, O(-1f, 100f)));
        [Test] public void OpacityNaN_Ignored() => Near(5f, Resolve(5f, O(float.NaN, 100f)));
        [Test] public void NullOverride_Ignored() => Near(10f, Resolve(5f, null, O(0.5f, 15f)));

        [Test]
        public void IntMember_Rounds()
        {
            Assert.IsTrue(Prop(T, 0, F("i")).With(O(0.5f, 3)).TryApply());
            Assert.AreEqual(2, T.i); // 1.5 rounds away from zero
        }

        [Test]
        public void IntInitial_FloatOverride_ToFloatMember()
        {
            Assert.IsTrue(Prop(T, 0, F("f")).With(O(0.5f, 1f)).TryApply());
            Near(0.5f, T.f);
        }

        [Test]
        public void Vector3_Unity_Interpolates()
        {
            var p = Prop(T, Vector3.zero, F("v3")).With(O(0.25f, new Vector3(4, 8, -4)));
            p.interpolation = ControlledInterpolation.Unity;
            Assert.IsTrue(p.TryApply());
            Near(new Vector3(1, 2, -1), T.v3);
        }

        [Test]
        public void String_SwitchesAtHalf()
        {
            Assert.IsTrue(Prop(T, "base", F("s")).With(O(0.49f, "top")).TryApply());
            Assert.AreEqual("base", T.s);
            Assert.IsTrue(Prop(T, "base", F("s")).With(O(0.5f, "top")).TryApply());
            Assert.AreEqual("top", T.s);
        }

        [Test]
        public void Bool_SwitchesAtHalf()
        {
            Assert.IsTrue(Prop(T, false, F("b")).With(O(0.4f, true)).TryApply());
            Assert.IsFalse(T.b);
            Assert.IsTrue(Prop(T, false, F("b")).With(O(0.6f, true)).TryApply());
            Assert.IsTrue(T.b);
        }

        [Test]
        public void EnumByName_SwitchesAtHalf()
        {
            Assert.IsTrue(Prop(T, "A", F("mode")).With(O(0.7f, "C")).TryApply());
            Assert.AreEqual(TestMode.C, T.mode);
        }

        [Test]
        public void NullBelow_SwitchesAtHalf()
        {
            Assert.IsTrue(Prop(T, null, F("s")).With(O(0.5f, "x")).TryApply());
            Assert.AreEqual("x", T.s);
            Assert.IsTrue(Prop(T, "y", F("s")).With(O(0.5f, null)).TryApply());
            Assert.IsNull(T.s);
        }

        [Test]
        public void UnityObject_SwitchesAtHalf()
        {
            var a = new GameObject("A");
            var b = new GameObject("B");
            ToDestroy.Add(a);
            ToDestroy.Add(b);
            Assert.IsTrue(Prop(T, a, F("obj")).With(O(0.3f, b)).TryApply());
            Assert.AreSame(a, T.obj);
            Assert.IsTrue(Prop(T, a, F("obj")).With(O(0.8f, b)).TryApply());
            Assert.AreSame(b, T.obj);
        }

        [Test]
        public void ControlApply_CountsWrittenProperties()
        {
            var control = Control(Prop(T, 1f, F("f")), Prop(T, 2, F("i")), Prop(T, "x", F("s")));
            Assert.AreEqual(3, control.ApplyAndCountWrites());
            Assert.AreEqual(0, control.ApplyAndCountWrites());
        }

        [Test]
        public void ControlApply_SkipsNullProperties()
        {
            var control = Control(null, Prop(T, 1f, F("f")));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
        }
    }
}
