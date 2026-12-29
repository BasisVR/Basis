using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// Mix overrides: a weighted average of a list of overrides (opacity = weight), possibly nested.
    public class MixTests : LayeredControlFixture
    {
        private float Resolve(float initial, params ControlledOverride[] overrides)
        {
            Assert.IsTrue(Prop(T, initial, F("f")).With(overrides).TryApply());
            return T.f;
        }

        [Test] public void EqualWeights_Average() => Near(15f, Resolve(0f, M(1f, O(1f, 10f), O(1f, 20f))));
        [Test] public void UnequalWeights_Normalized() => Near(40f / 3f, Resolve(0f, M(1f, O(1f, 10f), O(0.5f, 20f))));
        [Test] public void WeightsSummingBelow1_Normalized() => Near(15f, Resolve(0f, M(1f, O(0.25f, 10f), O(0.25f, 20f))));
        [Test] public void WeightsSummingAbove1_Normalized() => Near(20f, Resolve(0f, M(1f, O(1f, 10f), O(1f, 20f), O(1f, 30f))));
        [Test] public void WeightsClampedBeforeAveraging() => Near(15f, Resolve(0f, M(1f, O(3f, 10f), O(1f, 20f))));
        [Test] public void NegativeWeight_Clamped() => Near(20f, Resolve(0f, M(1f, O(-5f, 10f), O(1f, 20f))));
        [Test] public void AllWeightsZero_FirstWins() => Near(10f, Resolve(0f, M(1f, O(0f, 10f), O(0f, 20f))));
        [Test] public void AllWeightsNegative_FirstWins() => Near(10f, Resolve(0f, M(1f, O(-1f, 10f), O(-1f, 20f))));
        [Test] public void SingleItem_IsItsValue() => Near(7f, Resolve(0f, M(1f, O(0.3f, 7f))));
        [Test] public void ZeroWeightItem_Excluded() => Near(10f, Resolve(0f, M(1f, O(1f, 10f), O(0f, 1000f))));
        [Test] public void Empty_LetsBelowThrough() => Near(3f, Resolve(3f, M(1f)));
        [Test] public void NotAList_LetsBelowThrough() => Near(3f, Resolve(3f, new ControlledOverride { opacity = 1f, type = ControlledOverrideType.Mix }));
        [Test] public void NullItem_Ignored() => Near(10f, Resolve(0f, M(1f, null, O(1f, 10f))));
        [Test] public void AsTranslucentLayer() => Near(10f, Resolve(5f, M(0.5f, O(1f, 10f), O(1f, 20f))));
        [Test] public void AsIgnoredLayer() => Near(5f, Resolve(5f, M(0f, O(1f, 10f))));
        [Test] public void UnderOpaqueLayer_Hidden() => Near(1f, Resolve(5f, O(1f, 1f), M(1f, O(1f, 10f))));
        [Test] public void OverOpaqueLayer() => Near(9f, Resolve(0f, M(0.5f, O(1f, 10f), O(1f, 20f)), O(1f, 3f)));
        [Test] public void Nested_Average() => Near(30f, Resolve(0f, M(1f, O(1f, 10f), M(1f, O(1f, 0f), O(1f, 100f)))));
        [Test] public void Nested_WeightedByOuterOpacity() => Near(35f / 1.5f, Resolve(0f, M(1f, O(1f, 10f), M(0.5f, O(1f, 0f), O(1f, 100f)))));
        [Test] public void Nested_EmptyInner_ContributesNothing() => Near(10f, Resolve(0f, M(1f, O(1f, 10f), M(1f))));
        [Test] public void Nested_FirstItemWins_IsItselfAMix() => Near(50f, Resolve(0f, M(1f, M(0f, O(1f, 0f), O(1f, 100f)), O(0f, 7f))));
        [Test] public void Nested_ThreeLevels() => Near(1f, Resolve(0f, M(1f, M(1f, M(1f, O(1f, 1f))))));
        [Test] public void Nested_InnerWeightsIndependentOfOuter() => Near(25f, Resolve(0f, M(1f, M(1f, O(3f, 0f), O(1f, 50f)))));

        [Test]
        public void Int_Rounded()
        {
            Assert.IsTrue(Prop(T, 0, F("i")).With(M(1f, O(1f, 1), O(1f, 2))).TryApply());
            Assert.AreEqual(2, T.i);
        }

        [Test]
        public void IntAndFloat_FloatResult()
        {
            Assert.IsTrue(Prop(T, 0f, F("f")).With(M(1f, O(1f, 1), O(1f, 2f))).TryApply());
            Near(1.5f, T.f);
        }

        [Test]
        public void Double_Average()
        {
            Assert.IsTrue(Prop(T, 0.0, F("d")).With(M(1f, O(1f, 1.0), O(3f, 2.0), O(0.5f, 4.0))).TryApply());
            Assert.AreEqual((1.0 + 2.0 + 0.5 * 4.0) / 2.5, T.d, 1e-9);
        }

        [Test]
        public void Vector3_Unity_Average()
        {
            var p = Prop(T, Vector3.zero, F("v3")).With(M(1f, O(1f, Vector3.zero), O(1f, new Vector3(3, 6, 9)), O(1f, Vector3.zero)));
            p.interpolation = ControlledInterpolation.Unity;
            Assert.IsTrue(p.TryApply());
            Near(new Vector3(1, 2, 3), T.v3);
        }

        [Test]
        public void Vector3_Unity_WeightedAverage()
        {
            var p = Prop(T, Vector3.zero, F("v3")).With(M(1f, O(0.25f, new Vector3(4, 0, 0)), O(0.75f, new Vector3(0, 4, 0))));
            p.interpolation = ControlledInterpolation.Unity;
            Assert.IsTrue(p.TryApply());
            Near(new Vector3(1, 3, 0), T.v3);
        }

        [Test]
        public void Strings_HeaviestWins()
        {
            Assert.IsTrue(Prop(T, "x", F("s")).With(M(1f, O(0.3f, "a"), O(0.6f, "b"), O(0.1f, "c"))).TryApply());
            Assert.AreEqual("b", T.s);
        }

        [Test]
        public void Strings_TieGoesToFirst()
        {
            Assert.IsTrue(Prop(T, "x", F("s")).With(M(1f, O(0.5f, "a"), O(0.5f, "b"))).TryApply());
            Assert.AreEqual("a", T.s);
        }

        [Test]
        public void MixedTypes_HeaviestWins()
        {
            Assert.IsTrue(Prop(T, "x", F("s")).With(M(1f, O(0.2f, "a"), O(0.8f, "b"))).TryApply());
            Assert.AreEqual("b", T.s);
        }

        [Test]
        public void SelfContaining_WarnsWithoutCrashing()
        {
            var cycle = new ControlledOverride { opacity = 1f, type = ControlledOverrideType.Mix };
            cycle.items = new List<ControlledOverride> { cycle };
            LogAssert.Expect(LogType.Log, new Regex("Mix nested deeper"));
            var control = Control(Prop(T, 0f, F("f")).With(cycle));
            Assert.AreEqual(0, control.ApplyAndCountWrites());
        }

        [Test]
        public void ChangingItemsInPlace_IsPickedUp()
        {
            var mix = M(1f, O(1f, 10f), O(1f, 20f));
            var control = Control(Prop(T, 0f, F("f")).With(mix));
            control.Apply();
            Items(mix)[1].value = 30f;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(20f, T.f);
        }

        [Test]
        public void AddingAnItem_IsPickedUp()
        {
            var mix = M(1f, O(1f, 10f));
            var control = Control(Prop(T, 0f, F("f")).With(mix));
            control.Apply();
            Items(mix).Add(O(1f, 30f));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(20f, T.f);
        }

        [Test]
        public void RemovingAnItem_IsPickedUp()
        {
            var mix = M(1f, O(1f, 10f), O(1f, 30f));
            var control = Control(Prop(T, 0f, F("f")).With(mix));
            control.Apply();
            Items(mix).RemoveAt(1);
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(10f, T.f);
        }

        [Test]
        public void ReplacingTheList_IsPickedUp()
        {
            var mix = M(1f, O(1f, 2f));
            var control = Control(Prop(T, 0f, F("f")).With(mix));
            control.Apply();
            mix.items = new List<ControlledOverride> { O(1f, 4f), O(1f, 8f) };
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(6f, T.f);
        }

        [Test]
        public void SwitchingMixToSingle_AndBack()
        {
            var mix = M(1f, O(1f, 4f), O(1f, 8f));
            var control = Control(Prop(T, 0f, F("f")).With(mix));
            control.Apply();
            mix.type = ControlledOverrideType.Single;
            mix.value = 1f;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(1f, T.f);
            mix.type = ControlledOverrideType.Mix;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(6f, T.f);
        }
    }
}
