using NUnit.Framework;
using UnityEngine;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// BasisLayeredControl.Apply() / ControlledProperty.ApplyIfChanged(): only what can change is recalculated,
    /// and the component is written only when the value differs.
    public class ChangeDetectionTests : LayeredControlFixture
    {
        private ControlledProperty FloatProp(float initial, params ControlledOverride[] overrides) => Prop(T, initial, P("Prop")).With(overrides);

        [Test]
        public void FirstRun_Writes()
        {
            var p = FloatProp(3f);
            Assert.IsTrue(p.ApplyIfChanged());
            Near(3f, T.Prop);
            Assert.AreEqual(1, T.PropSets);
        }

        [Test]
        public void FirstRun_ComponentAlreadyEqual_DoesNotWrite()
        {
            T.Prop = 3f;
            T.PropSets = 0;
            Assert.IsFalse(FloatProp(3f).ApplyIfChanged());
            Assert.AreEqual(0, T.PropSets);
        }

        [Test]
        public void NoChange_NoEvaluation_NoWrite()
        {
            var p = FloatProp(0f, O(0.5f, 10f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(e, p.LayerEvaluations);
            Assert.AreEqual(1, T.PropSets);
        }

        [Test]
        public void SameValueReassigned_NoEvaluation()
        {
            var p = FloatProp(0f, O(0.5f, 10f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            p.overrides[0].value = 10f; // a new box, equal value
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(e, p.LayerEvaluations);
        }

        [Test]
        public void ValueChange_OnOpacity0Layer_NoEvaluation()
        {
            var p = FloatProp(0f, O(0f, 10f), O(0.5f, 4f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            p.overrides[0].value = 77f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(e, p.LayerEvaluations);
        }

        [Test]
        public void ValueChange_UnderOpaqueLayer_NoEvaluation_NoWrite()
        {
            var p = FloatProp(0f, O(0.5f, 10f), O(1f, 4f), O(0.5f, 20f), O(0.5f, 30f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            var sets = T.PropSets;
            p.overrides[3].value = 50f;
            p.overrides[2].opacity = 0.25f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(e, p.LayerEvaluations);
            Assert.AreEqual(sets, T.PropSets);
        }

        [Test]
        public void InitialValueChange_UnderOpaqueLayer_NoEvaluation()
        {
            var p = FloatProp(0f, O(1f, 4f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            p.initialValue = 9f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(e, p.LayerEvaluations);
        }

        [Test]
        public void Unmasking_RecomputesStaleLayers()
        {
            var p = FloatProp(0f, O(0.5f, 10f), O(1f, 4f), O(0.5f, 20f), O(0.5f, 30f));
            p.ApplyIfChanged();
            p.overrides[3].value = 50f;      // masked
            p.overrides[2].opacity = 0.25f;  // masked
            p.ApplyIfChanged();
            p.overrides[1].opacity = 0f;     // unmask: 0.5 of 10 over (0.25 of 20 over (0.5 of 50 over 0))
            Assert.IsTrue(p.ApplyIfChanged());
            Near(16.875f, T.Prop);
        }

        [Test]
        public void Unmasking_InitialValueChangedWhileMasked()
        {
            var p = FloatProp(0f, O(1f, 4f));
            p.ApplyIfChanged();
            p.initialValue = 9f;
            p.ApplyIfChanged();
            p.overrides[0].opacity = 0f;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(9f, T.Prop);
        }

        [Test]
        public void OpaqueTopLayer_ChangesFollowedByUnmasking()
        {
            var p = FloatProp(0f, O(1f, 1f), O(0.5f, 10f), O(0.5f, 20f));
            p.ApplyIfChanged();
            for (var i = 2; i < 6; i++)
            {
                p.overrides[0].value = (float)i;
                p.overrides[2].value = i * 10f; // masked, together with a visible change
                var e = p.LayerEvaluations;
                Assert.IsTrue(p.ApplyIfChanged());
                Assert.AreEqual(1, p.LayerEvaluations - e);
                Near(i, T.Prop);
            }
            p.overrides[0].opacity = 0f; // 0.5 of 10 over (0.5 of 50 over 0)
            Assert.IsTrue(p.ApplyIfChanged());
            Near(17.5f, T.Prop);
            p.overrides[0].opacity = 1f;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(5f, T.Prop);
        }

        /// Whatever changed, and whenever it was hidden, the result is the same as for a property that never remembers anything.
        [Test]
        public void RandomChanges_GiveTheSameAsAFreshEvaluation([NUnit.Framework.Range(1, 20)] int seed)
        {
            var random = new System.Random(seed);
            var fresh = Go.AddComponent<LayeredControlTestTarget>();
            float Opacity() => random.Next(3) == 0 ? 0f : random.Next(2) == 0 ? 1f : (float)random.NextDouble();
            float Value() => random.Next(4);
            ControlledOverride Layer() => random.Next(5) == 0 ? M(Opacity(), O(Opacity(), Value()), O(Opacity(), Value())) : O(Opacity(), Value());

            var p = FloatProp(0f, Layer(), Layer(), Layer(), Layer());
            for (var step = 0; step < 1000; step++)
            {
                for (var changes = random.Next(3); changes >= 0; changes--)
                {
                    var i = random.Next(p.overrides.Count);
                    switch (random.Next(12))
                    {
                        case 0: p.initialValue = Value(); break;
                        case 1: p.overrides[i] = Layer(); break;
                        case 2: if (p.overrides.Count < 6) p.overrides.Insert(i, Layer()); break;
                        case 3: if (p.overrides.Count > 2) p.overrides.RemoveAt(i); break;
                        case 4: p.overrides.Reverse(); break;
                        case 5: case 6: case 7: p.overrides[i].opacity = Opacity(); break;
                        case 8: case 9: if (p.overrides[0].type == ControlledOverrideType.Single) p.overrides[0].value = Value(); break;
                        default: if (p.overrides[i].type == ControlledOverrideType.Single) p.overrides[i].value = Value(); break;
                    }
                }
                p.ApplyIfChanged();
                var other = Prop(fresh, 0f, P("Prop")).With(p.overrides.ToArray());
                other.initialValue = p.initialValue;
                other.Apply();
                Near(fresh.Prop, T.Prop, 1e-4f, $"step {step}");
            }
        }

        [Test]
        public void TopLayerChange_EvaluatesOneLayer()
        {
            var p = FloatProp(0f, O(0.5f, 1f), O(0.5f, 2f), O(0.5f, 3f), O(0.5f, 4f), O(0.5f, 5f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            p.overrides[0].value = 9f;
            Assert.IsTrue(p.ApplyIfChanged());
            Assert.AreEqual(1, p.LayerEvaluations - e);
        }

        [Test]
        public void DeepLayerChange_EvaluatesItAndAbove()
        {
            var p = FloatProp(0f, O(0.5f, 1f), O(0.5f, 2f), O(0.5f, 3f), O(0.5f, 4f), O(0.5f, 5f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            p.overrides[4].value = 6f;
            Assert.IsTrue(p.ApplyIfChanged());
            Assert.AreEqual(5, p.LayerEvaluations - e);
        }

        [Test]
        public void ChangeUnderOpaqueMiddleLayer_NoEvaluation()
        {
            var p = FloatProp(0f, O(0.5f, 1f), O(1f, 2f), O(0.5f, 3f), O(0.5f, 4f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            p.overrides[1].opacity = 1f; // unchanged
            p.overrides[2].value = 7f;   // below the opaque layer 1: masked
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(e, p.LayerEvaluations);
        }

        [Test]
        public void LayerResolvingTheSame_StopsRecomputation()
        {
            // Layer 1 changes form (Single 4 -> Mix of 4) but resolves to the same value: layer 0 is not recomputed.
            var p = FloatProp(0f, O(0.5f, 10f), O(1f, 4f));
            p.ApplyIfChanged();
            var e = p.LayerEvaluations;
            var sets = T.PropSets;
            p.overrides[1] = M(1f, O(1f, 4f));
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(1, p.LayerEvaluations - e);
            Assert.AreEqual(sets, T.PropSets);
        }

        [Test]
        public void ReEvaluated_ButSameResult_NoWrite()
        {
            var p = FloatProp(0f, O(0.5f, 4f), O(0.5f, 2f)); // 0.5 of 4 over 1 = 2.5
            p.ApplyIfChanged();
            var sets = T.PropSets;
            p.overrides[0].value = 6f;
            p.overrides[1].value = -2f; // 0.5 of 6 over -1 = 2.5
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(sets, T.PropSets);
            Near(2.5f, T.Prop);
        }

        [Test]
        public void AddingALayer_ReEvaluates()
        {
            var p = FloatProp(0f);
            p.ApplyIfChanged();
            p.overrides.Add(O(1f, 5f));
            Assert.IsTrue(p.ApplyIfChanged());
            Near(5f, T.Prop);
        }

        [Test]
        public void RemovingALayer_ReEvaluates()
        {
            var p = FloatProp(0f, O(1f, 5f));
            p.ApplyIfChanged();
            p.overrides.RemoveAt(0);
            Assert.IsTrue(p.ApplyIfChanged());
            Near(0f, T.Prop);
        }

        [Test]
        public void ExternalWrite_NotOverwrittenWithoutChange()
        {
            // Writes happen on change only: if something else changes the member, it stays until our value changes.
            var p = FloatProp(1f);
            p.ApplyIfChanged();
            T.Prop = 42f;
            Assert.IsFalse(p.ApplyIfChanged());
            Near(42f, T.Prop);
            p.initialValue = 2f;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(2f, T.Prop);
        }

        [Test]
        public void Invalidate_ForcesComparisonWithComponent()
        {
            var p = FloatProp(1f);
            p.ApplyIfChanged();
            T.Prop = 42f;
            p.Invalidate();
            Assert.IsTrue(p.ApplyIfChanged());
            Near(1f, T.Prop);
        }

        [Test]
        public void Apply_AlwaysWrites()
        {
            var p = FloatProp(1f, O(1f, 1f));
            p.Apply();
            var sets = T.PropSets;
            p.Apply();
            Assert.AreEqual(sets + 1, T.PropSets);
        }

        [Test]
        public void Mix_WeightZeroItem_ValueChange_NoAveraging()
        {
            var mix = M(1f, O(1f, 10f), O(0f, 99f));
            var p = FloatProp(0f, mix);
            p.ApplyIfChanged();
            var m = p.MixEvaluations;
            Items(mix)[1].value = 55f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(m, p.MixEvaluations);
        }

        [Test]
        public void Mix_WeightZeroFirstItem_ValueChange_IsRelevant()
        {
            // The first item wins when all weights are 0, so a change to it matters.
            var mix = M(1f, O(0f, 10f), O(0f, 20f));
            var p = FloatProp(0f, mix);
            p.ApplyIfChanged();
            Items(mix)[0].value = 11f;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(11f, T.Prop);
        }

        [Test]
        public void Mix_NestedWeightZero_NotAveraged_ThenPickedUp()
        {
            var inner = M(0f, O(1f, 1f));
            var mix = M(1f, O(1f, 10f), O(0f, 99f), inner);
            var p = FloatProp(0f, mix);
            p.ApplyIfChanged();
            Assert.AreEqual(1, p.MixEvaluations, "the weight-0 nested Mix is never averaged");
            Items(inner)[0].value = 7f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(1, p.MixEvaluations);
            inner.opacity = 1f;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(8.5f, T.Prop);
        }

        [Test]
        public void Mix_UnderOpaqueLayer_NotAveraged_UntilUnmasked()
        {
            var mix = M(1f, O(1f, 1f), O(1f, 3f));
            var p = FloatProp(0f, O(1f, 50f), mix);
            p.ApplyIfChanged();
            var m = p.MixEvaluations;
            Items(mix)[0].value = 9f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(m, p.MixEvaluations);
            p.overrides[0].opacity = 0f;
            Assert.IsTrue(p.ApplyIfChanged());
            Near(6f, T.Prop);
            Assert.AreEqual(m + 1, p.MixEvaluations);
        }

        [Test]
        public void Mix_LayerAtOpacity0_ContentsChange_Ignored()
        {
            var mix = M(0f, O(1f, 1f));
            var p = FloatProp(2f, mix);
            p.ApplyIfChanged();
            var m = p.MixEvaluations;
            Items(mix)[0].value = 4f;
            Assert.IsFalse(p.ApplyIfChanged());
            Assert.AreEqual(m, p.MixEvaluations);
        }

        [Test]
        public void Mix_UnchangedNestedMix_NotReAveraged()
        {
            var a = M(1f, O(1f, 0f), O(1f, 10f));
            var b = M(1f, O(1f, 20f), O(1f, 30f));
            var mix = M(1f, a, b);
            var p = FloatProp(0f, mix);
            p.ApplyIfChanged();
            var m = p.MixEvaluations;
            Items(b)[0].value = 40f; // only b and the outer Mix change
            Assert.IsTrue(p.ApplyIfChanged());
            Assert.AreEqual(2, p.MixEvaluations - m);
            Near((5f + 35f) / 2f, T.Prop);
        }

        [Test]
        public void ManyProperties_OnlyChangedOnesWritten()
        {
            var a = Prop(T, 1f, F("f"));
            var b = Prop(T, 1, F("i"));
            var c = Prop(T, 1.0, F("d"));
            var control = Control(a, b, c);
            Assert.AreEqual(3, control.ApplyAndCountWrites());
            b.initialValue = 2;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.AreEqual(2, T.i);
            Assert.AreEqual(0, control.ApplyAndCountWrites());
        }
    }
}
