using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// A layer whose value changes every frame is set and applied without allocating (under IL2CPP, fields and
    /// properties that are not in LayeredControlReflection.DirectMembers are written through reflection, which boxes).
    public class AllocationTests : LayeredControlFixture
    {
        private void AssertChangesDoNotAllocate(ControlledAccessorType type, string name, LayeredValue first, LayeredValue second, Component target = null)
        {
            var layered = BasisLayeredControl.GetOrCreate(T);
            var path = new[] { new ControlledAccessor { type = type, name = name } };
            var below = layered.Register(target != null ? target : T, path, 1);
            var above = layered.Register(target != null ? target : T, path, 0);
            below.SetValue(first, 1f);

            var frame = 0;
            TestDelegate tick = () =>
            {
                frame++;
                above.SetValue((frame & 1) == 0 ? first : second, (frame & 1) == 0 ? 0.25f : 0.75f);
                BasisLayeredControl.SimulateAll();
            };
            for (var i = 0; i < 8; i++) tick();

            Assert.That(tick, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void FloatField() => AssertChangesDoNotAllocate(ControlledAccessorType.Field, "f", LayeredValue.Of(1f), LayeredValue.Of(5f));

        [Test]
        public void FloatProperty() => AssertChangesDoNotAllocate(ControlledAccessorType.Property, "Prop", LayeredValue.Of(1f), LayeredValue.Of(5f));

        [Test]
        public void ColorField() => AssertChangesDoNotAllocate(ControlledAccessorType.Field, "c", LayeredValue.Of(Color.red), LayeredValue.Of(Color.blue));

        [Test]
        public void Vector3Property() => AssertChangesDoNotAllocate(ControlledAccessorType.Property, "VProp", LayeredValue.Of(Vector3.zero), LayeredValue.Of(Vector3.one));

        [Test]
        public void BoolField() => AssertChangesDoNotAllocate(ControlledAccessorType.Field, "b", LayeredValue.Of(false), LayeredValue.Of(true));

        [TestCase("position")]
        [TestCase("localPosition")]
        [TestCase("localScale")]
        public void TransformVector3(string name) => AssertChangesDoNotAllocate(ControlledAccessorType.Property, name, LayeredValue.Of(Vector3.one), LayeredValue.Of(new Vector3(2f, 3f, 4f)), Go.transform);

        [TestCase("rotation")]
        [TestCase("localRotation")]
        public void TransformQuaternion(string name) => AssertChangesDoNotAllocate(ControlledAccessorType.Property, name, LayeredValue.Of(Quaternion.identity), LayeredValue.Of(Quaternion.Euler(10f, 20f, 30f)), Go.transform);

        [Test]
        public void Toggle()
        {
            var child = new GameObject("child");
            child.transform.SetParent(Go.transform);
            AssertChangesDoNotAllocate(ControlledAccessorType.Toggle, "", LayeredValue.Of(false), LayeredValue.Of(true), child.transform);
        }

        [Test]
        public void ShaderPropertyOnRenderer()
        {
            var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
            child.transform.SetParent(Go.transform);
            var renderer = child.GetComponent<MeshRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.IsNotNull(shader);
            var material = new Material(shader);
            ToDestroy.Add(material);
            renderer.sharedMaterial = material;

            AssertChangesDoNotAllocate(ControlledAccessorType.ShaderProperty, "_BaseColor", LayeredValue.Of(Color.red), LayeredValue.Of(Color.blue), renderer);
        }

        [Test]
        public void TheConstraintSeesBoxing()
        {
            object kept = null;
            var value = 1f;
            TestDelegate box = () => kept = value;
            box();

            Assert.That(box, Is.AllocatingGCMemory());
            Assert.IsNotNull(kept);
        }
    }
}
