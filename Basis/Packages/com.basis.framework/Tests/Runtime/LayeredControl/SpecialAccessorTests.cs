using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// The accessor kinds that are not plain members: Toggle, BlendShape and ShaderProperty.
    /// Play mode: reading renderer.materials in edit mode logs a "leaking materials" error.
    public class SpecialAccessorTests : LayeredControlFixture
    {
        // ---------- Toggle ----------

        [Test]
        public void Toggle_Transform_SetsGameObjectActive()
        {
            var child = new GameObject("Child");
            child.transform.SetParent(Go.transform);
            var control = Control(Prop(child.transform, true, Tg()).With(O(1f, false)));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.IsFalse(child.activeSelf);
            control.properties[0].overrides[0].value = true;
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Assert.IsTrue(child.activeSelf);
        }

        [Test]
        public void Toggle_Behaviour_SetsEnabled()
        {
            var control = Control(Prop(T, true, Tg()).With(O(1f, false)));
            control.Apply();
            Assert.IsFalse(T.enabled);
        }

        [Test]
        public void Toggle_Renderer_SetsEnabled()
        {
            Go.AddComponent<MeshFilter>();
            var renderer = Go.AddComponent<MeshRenderer>();
            Control(Prop(renderer, true, Tg()).With(O(1f, false))).Apply();
            Assert.IsFalse(renderer.enabled);
        }

        [Test]
        public void Toggle_Collider_SetsEnabled()
        {
            var collider = Go.AddComponent<BoxCollider>();
            Control(Prop(collider, true, Tg()).With(O(1f, false))).Apply();
            Assert.IsFalse(collider.enabled);
        }

        [Test]
        public void Toggle_BelowHalfOpacity_KeepsBase_AboveSwitches()
        {
            var control = Control(Prop(T, true, Tg()).With(O(0.3f, false)));
            control.Apply();
            Assert.IsTrue(T.enabled);
            control.properties[0].overrides[0].opacity = 0.7f;
            control.Apply();
            Assert.IsFalse(T.enabled);
        }

        // ---------- BlendShape ----------

        private SkinnedMeshRenderer NewSkinned()
        {
            var mesh = new Mesh { name = "BlendMesh" };
            ToDestroy.Add(mesh);
            mesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2 };
            var delta = new[] { Vector3.up, Vector3.up, Vector3.up };
            mesh.AddBlendShapeFrame("Smile", 100f, delta, null, null);
            mesh.AddBlendShapeFrame("Blink", 100f, delta, null, null);
            var smr = Go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            return smr;
        }

        [Test]
        public void BlendShape_SetsWeightByName()
        {
            var smr = NewSkinned();
            var control = Control(Prop(smr, 0f, B("Blink")).With(O(1f, 60f)));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            Near(60f, smr.GetBlendShapeWeight(1));
            Near(0f, smr.GetBlendShapeWeight(0));
            Assert.AreEqual(0, control.ApplyAndCountWrites());
        }

        [Test]
        public void BlendShape_InterpolatesBetweenLayers()
        {
            var smr = NewSkinned();
            Control(Prop(smr, 20f, B("Smile")).With(O(0.5f, 100f))).Apply();
            Near(60f, smr.GetBlendShapeWeight(0));
        }

        [Test]
        public void BlendShape_UnknownName_Warns()
        {
            var smr = NewSkinned();
            LogAssert.Expect(LogType.Log, new Regex(@"\[BasisLayeredControl\] Apply failed.*no blend shape 'Nope'"));
            Assert.AreEqual(0, Control(Prop(smr, 1f, B("Nope"))).ApplyAndCountWrites());
        }

        [Test]
        public void BlendShape_OnAnotherComponent_Warns()
        {
            LogAssert.Expect(LogType.Log, new Regex(@"\[BasisLayeredControl\] Apply failed.*needs a SkinnedMeshRenderer"));
            Assert.AreEqual(0, Control(Prop(T, 1f, B("Smile"))).ApplyAndCountWrites());
        }

        // ---------- Baked accessors (the resolved step is reused, and re-resolved when it no longer applies) ----------

        [Test]
        public void Baked_BlendShapeIndex_FollowsAMeshSwap()
        {
            var smr = NewSkinned();
            var control = Control(Prop(smr, 0f, B("Blink")).With(O(1f, 60f)));
            control.Apply();
            Near(60f, smr.GetBlendShapeWeight(1));

            // Another mesh where "Blink" is the first blend shape: the baked index 1 must not be reused.
            var other = new Mesh { name = "OtherMesh" };
            ToDestroy.Add(other);
            other.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            other.triangles = new[] { 0, 1, 2 };
            other.AddBlendShapeFrame("Blink", 100f, new[] { Vector3.up, Vector3.up, Vector3.up }, null, null);
            smr.sharedMesh = other;
            control.properties[0].overrides[0].value = 30f;
            control.Apply();
            Near(30f, smr.GetBlendShapeWeight(0));
        }

        [Test]
        public void Baked_BlendShapeIndex_FollowsAMeshSwappedByAnotherPropertyOfTheSamePass()
        {
            var smr = NewSkinned();
            var before = smr.sharedMesh;
            var after = new Mesh { name = "OtherMesh" };
            ToDestroy.Add(after);
            after.vertices = before.vertices;
            after.triangles = before.triangles;
            foreach (var name in new[] { "Other", "Blink", "Smile" }) after.AddBlendShapeFrame(name, 100f, new[] { Vector3.up, Vector3.up, Vector3.up }, null, null);

            var control = Control(
                Prop(smr, 0f, B("Smile")).With(O(1f, 10f)),
                Prop(smr, before, P("sharedMesh")).With(O(0f, after)),
                Prop(smr, 0f, B("Blink")).With(O(1f, 20f)));
            control.Apply();
            Near(10f, smr.GetBlendShapeWeight(0));
            Near(20f, smr.GetBlendShapeWeight(1));

            control.properties[0].overrides[0].value = 30f; // still on the first mesh
            control.properties[1].overrides[0].opacity = 1f;
            control.properties[2].overrides[0].value = 40f;
            control.Apply();
            Assert.AreSame(after, smr.sharedMesh);
            Near(40f, smr.GetBlendShapeWeight(1));

            control.properties[0].overrides[0].value = 50f;
            control.Apply();
            Near(50f, smr.GetBlendShapeWeight(2));
        }

        [Test]
        public void BlendShapes_OfTwoRenderers_KeepTheirOwnMesh()
        {
            var first = NewSkinned();
            var go = new GameObject("Second");
            go.transform.SetParent(Go.transform);
            var second = go.AddComponent<SkinnedMeshRenderer>();
            var mesh = new Mesh { name = "SecondMesh", vertices = first.sharedMesh.vertices, triangles = first.sharedMesh.triangles };
            ToDestroy.Add(mesh);
            foreach (var name in new[] { "Blink", "Smile" }) mesh.AddBlendShapeFrame(name, 100f, new[] { Vector3.up, Vector3.up, Vector3.up }, null, null);
            second.sharedMesh = mesh;

            Control(
                Prop(first, 0f, B("Smile")).With(O(1f, 10f)),
                Prop(second, 0f, B("Smile")).With(O(1f, 20f)),
                Prop(first, 0f, B("Blink")).With(O(1f, 30f)),
                Prop(second, 0f, B("Blink")).With(O(1f, 40f))).Apply();
            Assert.AreEqual((10f, 30f), (first.GetBlendShapeWeight(0), first.GetBlendShapeWeight(1)));
            Assert.AreEqual((40f, 20f), (second.GetBlendShapeWeight(0), second.GetBlendShapeWeight(1)));
        }

        [Test]
        public void Baked_EditedAccessor_IsResolvedAgain()
        {
            var control = Control(Prop(T, 0f, F("f")).With(O(1f, 5f)));
            control.Apply();
            Near(5f, T.f);

            control.properties[0].accessor[0].name = "d";
            T.f = 0f;
            control.properties[0].Apply(); // unconditional: the result is the same, only the accessor changed
            Near(0f, T.f);
            Assert.AreEqual(5.0, T.d, 1e-6);
        }

        [Test]
        public void Baked_BlendShapeRename_IsResolvedAgain()
        {
            var smr = NewSkinned();
            var control = Control(Prop(smr, 0f, B("Smile")).With(O(1f, 40f)));
            control.Apply();
            control.properties[0].accessor[0].name = "Blink";
            control.properties[0].Apply(); // unconditional: the result is the same, only the accessor changed
            Near(40f, smr.GetBlendShapeWeight(1));
        }

        // ---------- ShaderProperty ----------

        private Shader _shader;
        private MeshRenderer _renderer;
        private Material[] _shared;

        private void SetUpRenderer()
        {
            _shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.IsNotNull(_shader, "URP Lit shader not found");
            _shared = new Material[3];
            for (var i = 0; i < 3; i++)
            {
                _shared[i] = new Material(_shader) { name = "Shared" + i };
                ToDestroy.Add(_shared[i]);
            }
            Go.AddComponent<MeshFilter>();
            _renderer = Go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterials = _shared;
        }

        [TearDown]
        public void TearDown()
        {
            if (_renderer != null) foreach (var m in _renderer.sharedMaterials) if (m != null) Object.DestroyImmediate(m);
        }

        private void AssertSharedUntouched()
        {
            foreach (var m in _shared) Assert.AreEqual(Color.white, m.GetColor("_BaseColor"), $"{m.name} must not change");
        }

        [Test]
        public void ShaderProperty_OnRenderer_SetsEverySlot_OnInstances()
        {
            SetUpRenderer();
            var control = Control(Prop(_renderer, Color.white, S("_BaseColor")).With(O(1f, Color.red)));
            Assert.AreEqual(1, control.ApplyAndCountWrites());
            foreach (var m in _renderer.materials) Assert.AreEqual(Color.red, m.GetColor("_BaseColor"));
            AssertSharedUntouched();
            Assert.AreEqual(0, control.ApplyAndCountWrites());
        }

        [Test]
        public void ShaderProperty_OnRenderer_KeepsTheSameInstances()
        {
            SetUpRenderer();
            var property = Prop(_renderer, Color.white, S("_BaseColor")).With(O(1f, Color.red));
            var control = Control(property);
            control.Apply();
            var first = _renderer.sharedMaterials;
            property.overrides[0].value = Color.blue;
            control.Apply();
            var second = _renderer.sharedMaterials;
            for (var i = 0; i < 3; i++) Assert.AreSame(first[i], second[i], "instances must be made once");
            Assert.AreEqual(Color.blue, second[0].GetColor("_BaseColor"));
        }

        [Test]
        public void ShaderProperty_InSlot_OnlyChangesThatSlot()
        {
            SetUpRenderer();
            Control(Prop(_renderer, Color.white, P("materials"), I(1), S("_BaseColor")).With(O(1f, Color.green))).Apply();
            var instances = _renderer.materials;
            Assert.AreEqual(Color.white, instances[0].GetColor("_BaseColor"));
            Assert.AreEqual(Color.green, instances[1].GetColor("_BaseColor"));
            Assert.AreEqual(Color.white, instances[2].GetColor("_BaseColor"));
            AssertSharedUntouched();
        }

        [Test]
        public void ShaderProperty_Float_Vector_AndInteger()
        {
            SetUpRenderer();
            Control(
                Prop(_renderer, 0f, S("_Smoothness")).With(O(1f, 0.25f)),
                Prop(_renderer, Vector4.zero, S("_BaseMap_ST")).With(O(1f, new Vector4(2f, 3f, 0f, 0f))),
                Prop(_renderer, 0f, S("_Cull")).With(O(1f, 1))).Apply();
            foreach (var m in _renderer.materials)
            {
                Near(0.25f, m.GetFloat("_Smoothness"));
                Assert.AreEqual(new Vector4(2f, 3f, 0f, 0f), m.GetVector("_BaseMap_ST"));
                Near(1f, m.GetFloat("_Cull"));
            }
        }

        [Test]
        public void ShaderProperty_Texture_SetsAndClears()
        {
            SetUpRenderer();
            var texture = new Texture2D(2, 2);
            ToDestroy.Add(texture);
            var property = Prop(_renderer, null, S("_BaseMap")).With(O(1f, texture));
            var control = Control(property);
            control.Apply();
            foreach (var m in _renderer.materials) Assert.AreSame(texture, m.GetTexture("_BaseMap"));
            property.overrides[0].value = ControlValue.From(null);
            control.Apply();
            foreach (var m in _renderer.materials) Assert.IsNull(m.GetTexture("_BaseMap"));
        }

        [Test]
        public void ShaderProperty_InterpolatesColors_InTheLayerStack()
        {
            SetUpRenderer();
            var control = Control(Prop(_renderer, Color.red, S("_BaseColor")).With(O(0.5f, Color.blue)));
            control.Apply();
            var expected = (Color)LayeredControlInterpolation.Interpolate(Color.red, Color.blue, 0.5f, ControlledInterpolation.Recommended);
            Near(expected, _renderer.materials[0].GetColor("_BaseColor"));
        }

        [Test]
        public void ShaderProperty_SlotsWithoutThatProperty_AreSkipped()
        {
            SetUpRenderer();
            var plain = new Material(Shader.Find("Hidden/InternalErrorShader") ?? _shader) { name = "NoProp" };
            ToDestroy.Add(plain);
            if (plain.HasProperty("_BaseColor")) Assert.Ignore("fallback shader has _BaseColor");
            _renderer.sharedMaterials = new[] { _shared[0], plain, _shared[2] };
            Control(Prop(_renderer, Color.white, S("_BaseColor")).With(O(1f, Color.red))).Apply();
            var instances = _renderer.materials;
            Assert.AreEqual(Color.red, instances[0].GetColor("_BaseColor"));
            Assert.AreEqual(Color.red, instances[2].GetColor("_BaseColor"));
        }

        [Test]
        public void ShaderProperty_Missing_Warns()
        {
            SetUpRenderer();
            LogAssert.Expect(LogType.Log, new Regex(@"\[BasisLayeredControl\] Apply failed.*no material of renderer .* has shader property '_Nope'"));
            Assert.AreEqual(0, Control(Prop(_renderer, 1f, S("_Nope"))).ApplyAndCountWrites());
        }

        [UnityTest]
        public IEnumerator ShaderProperty_RendererInstances_AreDestroyedWithTheControl()
        {
            SetUpRenderer();
            var control = Control(Prop(_renderer, Color.white, S("_BaseColor")).With(O(1f, Color.red)));
            control.Apply();
            var instance = _renderer.sharedMaterials[0];
            Object.DestroyImmediate(control);
            yield return null; // Destroy takes effect at the end of the frame
            Assert.IsTrue(instance == null, "the instance made for the property must be destroyed");
            Assert.IsNotNull(_shared[0], "the shared material must survive");
        }
    }
}
