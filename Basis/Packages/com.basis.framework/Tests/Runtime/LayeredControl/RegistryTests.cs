using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk;
using NUnit.Framework;
using UnityEngine;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// BasisLayeredControl.GetOrCreate / Register / ControlLayer: several controls layering over the same property.
    public class RegistryTests : LayeredControlFixture
    {
        private BasisLayeredControl _layered;

        [SetUp]
        public void SetUp()
        {
            _layered = BasisLayeredControl.GetOrCreate(T);
        }

        private ControlLayer Layer(int priority, string field = "f") => _layered.Register(T, new[] { F(field) }, priority);

        // ---------- GetOrCreate ----------

        [Test]
        public void GetOrCreate_WithoutAvatar_UsesTheCallersGameObject_AndIsShared()
        {
            Assert.AreSame(Go, _layered.gameObject);
            Assert.AreSame(_layered, BasisLayeredControl.GetOrCreate(T));
            Assert.AreSame(_layered, BasisLayeredControl.GetOrCreate(Go.transform));
            Assert.AreEqual(1, Go.GetComponents<BasisLayeredControl>().Length);
        }

        [Test]
        public void GetOrCreate_ReturnsTheAuthoredOneOnThatObject()
        {
            var go = new GameObject("Authored");
            ToDestroy.Add(go);
            var authored = go.AddComponent<BasisLayeredControl>();
            Assert.AreSame(authored, BasisLayeredControl.GetOrCreate(go.transform));
        }

        [Test]
        public void GetOrCreate_InsideAnAvatar_UsesTheAvatarRoot()
        {
            var avatarGo = new GameObject("Avatar");
            ToDestroy.Add(avatarGo);
            avatarGo.SetActive(false); // keep BasisAvatar from running its own setup
            avatarGo.AddComponent<BasisAvatar>();
            var child = new GameObject("Child");
            child.transform.SetParent(avatarGo.transform);
            var deep = new GameObject("Deep");
            deep.transform.SetParent(child.transform);

            var fromDeep = BasisLayeredControl.GetOrCreate(deep.transform);
            Assert.AreSame(avatarGo, fromDeep.gameObject);
            Assert.AreSame(fromDeep, BasisLayeredControl.GetOrCreate(child.transform));
        }

        // ---------- Register / Set / Release ----------

        [Test]
        public void Register_DoesNothingUntilSet_AndRemembersTheBaseValue()
        {
            T.f = 5f;
            var layer = Layer(0);
            _layered.Apply();
            Near(5f, T.f);
            layer.Set(9f, 1f);
            _layered.Apply();
            Near(9f, T.f);
            layer.Release();
            _layered.Apply();
            Near(5f, T.f, message: "releasing the last layer restores the base value");
        }

        [Test]
        public void LowerPriorityNumber_Wins_WhenBothAreOpaque()
        {
            var low = Layer(5);
            var high = Layer(1);
            low.Set(10f, 1f);
            high.Set(20f, 1f);
            _layered.Apply();
            Near(20f, T.f);
            high.Release();
            _layered.Apply();
            Near(10f, T.f);
        }

        [Test]
        public void EqualPriority_FirstRegisteredWins()
        {
            var first = Layer(3);
            var second = Layer(3);
            first.Set(1f, 1f);
            second.Set(2f, 1f);
            _layered.Apply();
            Near(1f, T.f);
        }

        [Test]
        public void TransparentTopLayer_LetsLowerThrough()
        {
            var top = Layer(0);
            var below = Layer(1);
            top.Set(7f, 0f);
            below.Set(3f, 1f);
            _layered.Apply();
            Near(3f, T.f);
            top.SetOpacity(1f);
            _layered.Apply();
            Near(7f, T.f);
        }

        [Test]
        public void HalfOpaqueTopLayer_BlendsWithTheLayerBelow()
        {
            T.f = 0f;
            var top = Layer(0);
            var below = Layer(1);
            below.Set(10f, 1f);
            top.Set(20f, 0.5f);
            _layered.Apply();
            Near(15f, T.f);
        }

        [Test]
        public void ChangeBelowAnOpaqueLayer_DoesNotWrite()
        {
            var top = Layer(0);
            var below = Layer(1);
            top.Set(7f, 1f);
            below.Set(3f, 1f);
            Assert.AreEqual(1, _layered.ApplyAndCountWrites());
            below.Set(4f, 1f);
            Assert.AreEqual(0, _layered.ApplyAndCountWrites());
            Near(7f, T.f);
        }

        [Test]
        public void SamePath_SharesOneProperty_DifferentPathsDoNot()
        {
            var a = Layer(0, "f");
            var b = Layer(1, "f");
            var c = Layer(0, "i");
            a.Set(1f, 1f);
            b.Set(2f, 1f);
            c.Set(5, 1f);
            Assert.AreEqual(2, _layered.ApplyAndCountWrites(), "one write for f (both layers), one for i");
            Near(1f, T.f);
            Assert.AreEqual(5, T.i);
        }

        [Test]
        public void SettingTheSameValueAgain_DoesNotMarkDirty()
        {
            var layer = Layer(0);
            layer.Set(4f, 1f);
            _layered.Apply();
            T.f = 99f; // changed behind its back
            layer.Set(4f, 1f);
            BasisLayeredControl.SimulateAll();
            Near(99f, T.f, message: "nothing was marked dirty, so nothing was applied");
        }

        [Test]
        public void SimulateAll_ChecksOnlyThePropertyWhoseLayerChanged()
        {
            var authored = Prop(T, 0f, F("i")).With(O(0f, 1));
            _layered.properties.Add(authored); // the registry shares it: layers for "i" go on top of it
            var layerF = Layer(0);
            var layerI = Layer(0, "i");
            layerF.Set(1f, 1f);
            layerI.Set(1, 1f);
            BasisLayeredControl.SimulateAll();

            var evaluations = authored.LayerEvaluations;
            layerF.Set(3f, 1f);
            BasisLayeredControl.SimulateAll();
            Near(3f, T.f);
            Assert.AreEqual(evaluations, authored.LayerEvaluations, "the property of f was the only one checked");

            layerI.Set(2, 1f);
            BasisLayeredControl.SimulateAll();
            Assert.AreEqual(2, T.i);
            Assert.Greater(authored.LayerEvaluations, evaluations, "its own layer changed, so it is checked");
        }

        [Test]
        public void SimulateAll_AfterMarkDirty_ChecksEveryProperty()
        {
            var control = Control(Prop(T, 0f, F("f")).With(O(0f, 7f)));
            control.Apply();
            Near(0f, T.f);

            control.properties[0].overrides[0].opacity = 1f; // edited by hand: no layer told the property
            BasisLayeredControl.SimulateAll();
            Near(0f, T.f, message: "nothing was marked dirty");

            control.MarkDirty();
            BasisLayeredControl.SimulateAll();
            Near(7f, T.f);
        }

        [Test]
        public void ALayerSetTwiceBetweenTicks_QueuesItsPropertyOnce()
        {
            var layer = Layer(0);
            layer.Set(1f, 1f);
            layer.Set(2f, 1f);
            layer.Set(3f, 1f);
            Assert.AreEqual(1, _layered.ApplyAndCountWrites(), "one write, not one per Set");
            Near(3f, T.f);
        }

        [Test]
        public void SimulateAll_AppliesOnlyDirtyComponents()
        {
            var layer = Layer(0);
            layer.Set(4f, 1f);
            BasisLayeredControl.SimulateAll();
            Near(4f, T.f);
            T.f = 50f;
            BasisLayeredControl.SimulateAll();
            Near(50f, T.f, message: "second run: not dirty");
            layer.Set(6f, 1f);
            BasisLayeredControl.SimulateAll();
            Near(6f, T.f);
        }

        [Test]
        public void SetAfterRelease_IsIgnored()
        {
            var layer = Layer(0);
            layer.Set(4f, 1f);
            layer.Release();
            layer.Set(8f, 1f);
            layer.Release();
            Assert.IsTrue(layer.IsReleased);
            _layered.Apply();
            Near(0f, T.f);
        }

        [Test]
        public void RuntimeLayers_SitAboveTheOverridesOfAnAuthoredProperty_OnTheSamePath()
        {
            _layered.properties.Add(Prop(T, 0f, F("f")).With(O(1f, 100f)));
            var layer = Layer(0);
            layer.Set(1f, 1f);
            _layered.Apply();
            Near(1f, T.f);
            layer.SetOpacity(0f);
            _layered.Apply();
            Near(100f, T.f, message: "transparent runtime layer lets the authored override through");
            layer.Release();
            _layered.Apply();
            Near(100f, T.f);
            Assert.AreEqual(1, _layered.properties.Count, "no second property was made");
        }

        [Test]
        public void Toggle_WorksThroughALayer()
        {
            var child = new GameObject("Child");
            child.transform.SetParent(Go.transform);
            var layer = _layered.Register(child.transform, new[] { Tg() }, 0);
            Assert.IsTrue(child.activeSelf);
            layer.Set(false, 1f);
            _layered.Apply();
            Assert.IsFalse(child.activeSelf);
            layer.Release();
            _layered.Apply();
            Assert.IsTrue(child.activeSelf);
        }

        [Test]
        public void Register_NullTargetOrEmptyPath_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => _layered.Register(null, new[] { F("f") }));
            Assert.Throws<ArgumentException>(() => _layered.Register(T, new List<ControlledAccessor>()));
        }
    }
}
