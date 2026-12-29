using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// Material slots of a renderer. Play mode: reading renderer.materials in edit mode logs a "leaking materials" error.
    public class BasisLayeredControlMaterialTests : LayeredControlFixture
    {
        private Shader _shader;
        private MeshRenderer _renderer;
        private Material[] _shared;
        private Material _green;
        private Material _blue;

        [SetUp]
        public void SetUp()
        {
            _shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.IsNotNull(_shader, "URP Lit shader not found");
            _shared = new[] { NewMaterial("Shared0", Color.white), NewMaterial("Shared1", Color.white), NewMaterial("Shared2", Color.white) };
            _green = NewMaterial("Green", Color.green);
            _blue = NewMaterial("Blue", Color.blue);
            Go.AddComponent<MeshFilter>();
            _renderer = Go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterials = _shared;
        }

        [TearDown]
        public void TearDown()
        {
            // Instances created by renderer.materials and by LayeredControl.
            if (_renderer != null) foreach (var m in _renderer.sharedMaterials) if (m != null) Object.DestroyImmediate(m);
        }

        private Material NewMaterial(string name, Color color)
        {
            var m = new Material(_shader) { name = name, color = color };
            ToDestroy.Add(m);
            return m;
        }

        private void AssertSharedUntouched()
        {
            foreach (var m in _shared) Assert.AreEqual(Color.white, m.color, $"{m.name} must not change");
            Assert.AreEqual(Color.green, _green.color, "source Green must not change");
            Assert.AreEqual(Color.blue, _blue.color, "source Blue must not change");
        }

        // ---------- changing a value of the (non-shared) material of slot 2 ----------

        [Test]
        public void ChangesColorOfThirdMaterialSlot_OnTheRendererInstance_NotTheSharedMaterial()
        {
            var property = Prop(_renderer, Color.red, P("materials"), I(2), P("color"));
            var control = Control(property);

            Assert.AreEqual(1, control.ApplyAndCountWrites(), "first Apply should write");

            var instances = _renderer.materials;
            Assert.AreEqual(Color.red, instances[2].color);
            Assert.AreEqual(Color.red, instances[2].GetColor("_BaseColor"), "URP Lit main color property");
            Assert.AreNotSame(_shared[2], _renderer.sharedMaterials[2], "slot 2 should now be a per-renderer instance");
            Assert.AreEqual(Color.white, instances[0].color);
            Assert.AreEqual(Color.white, instances[1].color);
            AssertSharedUntouched();

            Assert.AreEqual(0, control.ApplyAndCountWrites(), "second Apply should not write");

            property.overrides.Add(O(0.5f, Color.blue));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near((Color)LayeredControlInterpolation.Interpolate(Color.red, Color.blue, 0.5f, ControlledInterpolation.Recommended), _renderer.materials[2].color);
            Assert.AreSame(instances[2], _renderer.materials[2], "should keep writing to the same instance");
            AssertSharedUntouched();
        }

        [Test]
        public void ChangesFloatOfThirdMaterialSlot_ThroughSetFloatStyleProperty()
        {
            var control = Control(Prop(_renderer, new Vector2(2f, 3f), P("materials"), I(2), P("mainTextureScale")));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.AreEqual(new Vector2(2f, 3f), _renderer.materials[2].mainTextureScale);
            Assert.AreEqual(Vector2.one, _shared[2].mainTextureScale);
        }

        // ---------- swapping the material of slot 2 ----------

        [UnityTest]
        public IEnumerator SwapsMaterialOfThirdSlot_ToACopy_AndOtherPropertiesOnThatSlotApplyAgain()
        {
            // Listed first on purpose: it applies before the swap, so it must be applied again afterwards.
            var color = Prop(_renderer, Color.red, P("materials"), I(2), P("color"));
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var otherSlot = Prop(_renderer, Color.yellow, P("materials"), I(0), P("color"));
            var control = Control(color, swap, otherSlot);

            // color, swap, otherSlot, then color again on the new copy.
            Assert.AreEqual(4, control.ApplyAndCountWrites());

            var slot2 = _renderer.sharedMaterials[2];
            Assert.AreSame(swap.MaterialCopy, slot2, "the slot holds this property's copy");
            Assert.AreNotSame(_green, slot2, "the slot must hold a copy, not the source material");
            Assert.AreNotSame(_shared[2], slot2);
            Assert.AreEqual(_green.shader, slot2.shader);
            StringAssert.StartsWith("Green", slot2.name);
            Assert.AreEqual(Color.red, slot2.color, "the color property applied again to the copy");
            Assert.AreSame(slot2, _renderer.materials[2], "renderer.materials must not re-instance our copy");
            Assert.AreSame(slot2, _renderer.sharedMaterials[2]);
            Assert.AreEqual(Color.yellow, _renderer.materials[0].color);
            Assert.AreEqual(Color.white, _renderer.materials[1].color);
            AssertSharedUntouched();

            Assert.AreEqual(0, control.ApplyAndCountWrites());
            Assert.AreSame(slot2, _renderer.sharedMaterials[2]);

            // Swap to another material through an override: a new copy, and the color follows again.
            swap.overrides.Add(O(1f, _blue));
            Assert.AreEqual(2, control.ApplyAndCountWrites(), "swap + color re-applied; the other slot is left alone");
            var slot2b = _renderer.sharedMaterials[2];
            Assert.AreSame(swap.MaterialCopy, slot2b);
            Assert.AreNotSame(_blue, slot2b);
            StringAssert.StartsWith("Blue", slot2b.name);
            Assert.AreEqual(Color.red, slot2b.color);
            Assert.AreEqual(Color.yellow, _renderer.materials[0].color);
            AssertSharedUntouched();
            yield return null; // Object.Destroy happens at the end of the frame
            Assert.IsTrue(slot2 == null, "the previous copy was destroyed");

            color.initialValue = Color.cyan;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.AreEqual(Color.cyan, _renderer.sharedMaterials[2].color);
            AssertSharedUntouched();

            Object.Destroy(control);
            yield return null;
            Assert.IsTrue(slot2b == null, "the copy is released with the component");
        }

        [Test]
        public void Swap_PropertyListedAfter_IsAppliedOnceToTheCopy()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var color = Prop(_renderer, Color.red, P("materials"), I(2), P("color"));
            var control = Control(swap, color);
            Assert.AreEqual(3, control.ApplyAndCountWrites(), "swap, color, color re-applied");
            Assert.AreEqual(Color.red, _renderer.sharedMaterials[2].color);
            AssertSharedUntouched();
        }

        [Test]
        public void Swap_ShaderPropertyOnTheWholeRenderer_ReAppliesToTheNewMaterial()
        {
            var color = Prop(_renderer, Color.white, S("_BaseColor")).With(O(1f, Color.magenta));
            var swap = Prop(_renderer, _shared[2], P("materials"), I(2)).With(O(0f, _green));
            var control = Control(color, swap);
            control.Apply();

            swap.overrides[0].opacity = 1f;
            control.Apply();
            StringAssert.StartsWith("Green", _renderer.sharedMaterials[2].name);
            foreach (var m in _renderer.sharedMaterials) Assert.AreEqual(Color.magenta, m.GetColor("_BaseColor"));

            swap.overrides[0].opacity = 0f;
            control.Apply();
            StringAssert.StartsWith("Shared2", _renderer.sharedMaterials[2].name);
            foreach (var m in _renderer.sharedMaterials) Assert.AreEqual(Color.magenta, m.GetColor("_BaseColor"));
            AssertSharedUntouched();
        }

        [Test]
        public void Swap_ShaderPropertyOnTheWholeRenderer_WithNoLayerThatApplies_LeavesTheNewMaterialAlone()
        {
            var color = Prop(_renderer, Color.white, S("_BaseColor")).With(O(0f, Color.magenta));
            var swap = Prop(_renderer, _shared[2], P("materials"), I(2)).With(O(0f, _green));
            var control = Control(color, swap);
            control.Apply();

            swap.overrides[0].opacity = 1f;
            control.Apply();
            Assert.AreEqual(Color.green, _renderer.sharedMaterials[2].GetColor("_BaseColor"));
        }

        [UnityTest]
        public IEnumerator Swap_AfterAShaderPropertyOnTheWholeRenderer_KeepsTheOtherSlots()
        {
            var color = Prop(_renderer, Color.white, S("_BaseColor")).With(O(1f, Color.magenta));
            var control = Control(color);
            control.Apply();
            var other = _renderer.sharedMaterials[0];

            control.properties.Add(Prop(_renderer, _green, P("materials"), I(2)));
            control.Apply();
            color.overrides[0].value = Color.cyan;
            control.Apply();
            yield return null; // Destroy takes effect at the end of the frame

            Assert.AreSame(other, _renderer.sharedMaterials[0], "slot 0 was not swapped");
            foreach (var m in _renderer.sharedMaterials)
            {
                Assert.IsTrue(m != null, "a material that is still in a slot must not be destroyed");
                Assert.AreEqual(Color.cyan, m.GetColor("_BaseColor"));
            }
        }

        [UnityTest]
        public IEnumerator Swap_EveryInstanceItCaused_IsDestroyedWithTheControl()
        {
            var layered = Go.AddComponent<BasisLayeredControl>();
            var path = new[] { P("materials"), I(2) };
            var layer = layered.Register(_renderer, path); // reads the slot, so Unity instantiates every material
            var before = _renderer.sharedMaterials;
            layer.Set(_green, 1f);
            layered.Apply();
            var after = _renderer.sharedMaterials;

            Object.DestroyImmediate(layered);
            yield return null; // Destroy takes effect at the end of the frame
            foreach (var m in before) Assert.IsTrue(m == null, "an instance made by reading the slots must be destroyed");
            foreach (var m in after) Assert.IsTrue(m == null, "an instance in the slots must be destroyed");
            foreach (var m in _shared) Assert.IsTrue(m != null, "the shared materials must survive");
            Assert.IsTrue(_green != null, "the source material must survive");
        }

        [Test]
        public void Swap_DependentWithOverrides_ReAppliesItsResolvedValue()
        {
            var color = Prop(_renderer, Color.black, P("materials"), I(2), P("color")).With(O(1f, Color.magenta));
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var control = Control(color, swap);
            control.Apply();
            Assert.AreEqual(Color.magenta, _renderer.sharedMaterials[2].color);
        }

        [Test]
        public void Swap_DependentChangingInTheSameApply_GetsItsNewValue()
        {
            var color = Prop(_renderer, Color.red, P("materials"), I(2), P("color"));
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var control = Control(color, swap);
            control.Apply();
            color.initialValue = Color.cyan;
            swap.initialValue = _blue;
            control.Apply();
            Assert.AreEqual(Color.cyan, _renderer.sharedMaterials[2].color);
            StringAssert.StartsWith("Blue", _renderer.sharedMaterials[2].name);
        }

        [Test]
        public void Swap_FirstSlotThroughMaterialProperty()
        {
            var swap = Prop(_renderer, _green, P("material"));
            var color = Prop(_renderer, Color.red, P("material"), P("color"));
            var control = Control(color, swap);
            control.Apply();
            Assert.AreSame(swap.MaterialCopy, _renderer.sharedMaterials[0]);
            Assert.AreNotSame(_green, _renderer.sharedMaterials[0]);
            Assert.AreEqual(Color.red, _renderer.sharedMaterials[0].color);
            Assert.AreSame(_renderer.sharedMaterials[0], _renderer.material);
            AssertSharedUntouched();
        }

        [Test]
        public void Swap_MaterialsIndex0_AndMaterialProperty_AreTheSameSlot()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(0));
            var color = Prop(_renderer, Color.red, P("material"), P("color"));
            var control = Control(color, swap);
            control.Apply();
            Assert.AreEqual(Color.red, _renderer.sharedMaterials[0].color);
            AssertSharedUntouched();
        }

        [Test]
        public void Swap_TwoSlots_Independent()
        {
            var swap0 = Prop(_renderer, _green, P("materials"), I(0));
            var swap2 = Prop(_renderer, _blue, P("materials"), I(2));
            var color0 = Prop(_renderer, Color.red, P("materials"), I(0), P("color"));
            var color2 = Prop(_renderer, Color.yellow, P("materials"), I(2), P("color"));
            var control = Control(swap0, swap2, color0, color2);
            control.Apply();
            StringAssert.StartsWith("Green", _renderer.sharedMaterials[0].name);
            StringAssert.StartsWith("Blue", _renderer.sharedMaterials[2].name);
            Assert.AreEqual(Color.red, _renderer.sharedMaterials[0].color);
            Assert.AreEqual(Color.yellow, _renderer.sharedMaterials[2].color);
            Assert.AreNotSame(swap0.MaterialCopy, swap2.MaterialCopy);
            AssertSharedUntouched();

            // Swapping slot 2 again does not touch slot 0.
            var slot0 = _renderer.sharedMaterials[0];
            swap2.initialValue = _green;
            Assert.AreEqual(2, control.ApplyAndCountWrites(), "swap2 + color2 only");
            Assert.AreSame(slot0, _renderer.sharedMaterials[0]);
            StringAssert.StartsWith("Green", _renderer.sharedMaterials[2].name);
            Assert.AreNotSame(slot0, _renderer.sharedMaterials[2], "two slots with the same source get their own copies");
        }

        [Test]
        public void Swap_ToNull_ReleasesTheCopy()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var control = Control(swap);
            control.Apply();
            var copy = swap.MaterialCopy;
            Assert.IsNotNull(copy);
            swap.initialValue = null;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.IsNull(_renderer.sharedMaterials[2]);
            Assert.IsNull(swap.MaterialCopy);
        }

        [Test]
        public void Swap_BackToTheSameSourceLater_MakesAFreshCopy()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var control = Control(swap);
            control.Apply();
            var first = swap.MaterialCopy;
            swap.initialValue = _blue;
            control.Apply();
            swap.initialValue = _green;
            control.Apply();
            Assert.AreNotSame(_green, _renderer.sharedMaterials[2]);
            StringAssert.StartsWith("Green", _renderer.sharedMaterials[2].name);
            Assert.AreSame(swap.MaterialCopy, _renderer.sharedMaterials[2]);
            Assert.AreNotSame(first, swap.MaterialCopy);
        }

        [Test]
        public void Swap_ForcedApply_ReusesTheCopy()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            swap.Apply();
            var copy = swap.MaterialCopy;
            swap.Apply();
            Assert.AreSame(copy, swap.MaterialCopy);
            Assert.AreSame(copy, _renderer.sharedMaterials[2]);
        }

        [Test]
        public void Swap_FirstRun_EvenIfTheSlotAlreadyHoldsTheSource_UsesACopy()
        {
            _renderer.sharedMaterials = new[] { _shared[0], _shared[1], _green };
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            Assert.AreEqual(1, Control(swap).ApplyAndCountWrites());
            Assert.AreNotSame(_green, _renderer.sharedMaterials[2]);
        }

        [Test]
        public void Swap_ByLayerOpacity_SwitchesAtHalf()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(2)).With(O(0.4f, _blue));
            var control = Control(swap);
            control.Apply();
            StringAssert.StartsWith("Green", _renderer.sharedMaterials[2].name);
            swap.overrides[0].opacity = 0.6f;
            control.Apply();
            StringAssert.StartsWith("Blue", _renderer.sharedMaterials[2].name);
        }

        [Test]
        public void Swap_ByMix_HeaviestWins()
        {
            var swap = Prop(_renderer, _shared[2], P("materials"), I(2)).With(M(1f, O(0.3f, _green), O(0.7f, _blue)));
            Control(swap).Apply();
            StringAssert.StartsWith("Blue", _renderer.sharedMaterials[2].name);
        }

        [Test]
        public void Swap_DoesNotReApplyPropertiesOfOtherRenderers()
        {
            var otherGo = new GameObject("OtherRenderer");
            ToDestroy.Add(otherGo);
            otherGo.AddComponent<MeshFilter>();
            var other = otherGo.AddComponent<MeshRenderer>();
            other.sharedMaterials = new[] { _shared[0], _shared[1], _shared[2] };
            var otherColor = Prop(other, Color.red, P("materials"), I(2), P("color"));
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var control = Control(otherColor, swap);
            Assert.AreEqual(2, control.ApplyAndCountWrites(), "no re-apply on another renderer");
            foreach (var m in other.sharedMaterials) ToDestroy.Add(m);
        }
    
        // ---------- sharedMaterials / sharedMaterial are not allowed ----------

        private static void ExpectRefused(string member)
        {
            LogAssert.Expect(LogType.Log, new Regex($@"\[BasisLayeredControl\] Apply failed.*Renderer\.{member} is not allowed"));
        }

        [Test]
        public void Refused_SharedMaterialsColor()
        {
            ExpectRefused("sharedMaterials");
            var control = Control(Prop(_renderer, Color.red, P("sharedMaterials"), I(2), P("color")));
            Assert.AreEqual(0, control.ApplyAndCountWrites());
            AssertSharedUntouched();
            Assert.AreSame(_shared[2], _renderer.sharedMaterials[2]);
        }

        [Test]
        public void Refused_SwapThroughSharedMaterials()
        {
            ExpectRefused("sharedMaterials");
            var swap = Prop(_renderer, _green, P("sharedMaterials"), I(2));
            Assert.AreEqual(0, Control(swap).ApplyAndCountWrites());
            Assert.AreSame(_shared[2], _renderer.sharedMaterials[2]);
            Assert.IsNull(swap.MaterialCopy);
        }

        [Test]
        public void Refused_WholeSharedMaterialsArray()
        {
            ExpectRefused("sharedMaterials");
            Assert.IsFalse(Prop(_renderer, _green, P("sharedMaterials")).TryApply());
            Assert.AreSame(_shared[0], _renderer.sharedMaterials[0]);
        }

        [Test]
        public void Refused_SharedMaterialSwap()
        {
            ExpectRefused("sharedMaterial");
            Assert.IsFalse(Prop(_renderer, _green, P("sharedMaterial")).TryApply());
            Assert.AreSame(_shared[0], _renderer.sharedMaterials[0]);
        }

        [Test]
        public void Refused_SharedMaterialColor()
        {
            ExpectRefused("sharedMaterial");
            Assert.IsFalse(Prop(_renderer, Color.red, P("sharedMaterial"), P("color")).TryApply());
            AssertSharedUntouched();
        }

        [Test]
        public void Refused_SharedMaterials_ReachedThroughAnotherComponent()
        {
            T.obj = _renderer;
            ExpectRefused("sharedMaterials");
            Assert.IsFalse(Prop(T, Color.red, F("obj"), P("sharedMaterials"), I(2), P("color")).TryApply());
            AssertSharedUntouched();
        }

        [Test]
        public void Refused_IncrementalApply_WarnsAndLeavesOthersWorking()
        {
            ExpectRefused("sharedMaterials");
            var refused = Prop(_renderer, Color.red, P("sharedMaterials"), I(2), P("color"));
            var allowed = Prop(_renderer, Color.blue, P("materials"), I(2), P("color"));
            var control = Control(refused, allowed);
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.AreEqual(Color.blue, _renderer.materials[2].color);
            AssertSharedUntouched();
        }

        [Test]
        public void Allowed_MaterialsThroughAnotherComponent()
        {
            T.obj = _renderer;
            Assert.IsTrue(Prop(T, Color.red, F("obj"), P("materials"), I(2), P("color")).TryApply());
            Assert.AreEqual(Color.red, _renderer.materials[2].color);
            AssertSharedUntouched();
        }

        [UnityTest]
        public IEnumerator Swap_EachSwapDestroysThePreviousInstance()
        {
            var swap = Prop(_renderer, _green, P("materials"), I(2));
            var control = Control(swap);
            var seen = new System.Collections.Generic.List<Material>();
            for (var k = 0; k < 5; k++)
            {
                swap.initialValue = k % 2 == 0 ? _green : _blue;
                control.Apply();
                seen.Add(swap.MaterialCopy);
            }
            yield return null;
            for (var k = 0; k < seen.Count - 1; k++) Assert.IsTrue(seen[k] == null, $"instance {k} should be destroyed");
            Assert.IsTrue(seen[seen.Count - 1] != null);
            Assert.AreSame(seen[seen.Count - 1], _renderer.sharedMaterials[2]);
            AssertSharedUntouched();
        }
    }
}
