using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Basis.Scripts.LayeredControl.Tests
{
    public enum TestMode { A, B, C }

    [Serializable] public struct TestInner { public float y; }
    [Serializable] public struct TestStruct { public float x; public Vector3 v; public TestInner inner; }

    public class TestClass
    {
        public float z;
        public List<float> values = new List<float> { 0f, 0f };
        public TestStruct st;
    }

    public class TestIndexed
    {
        private readonly float[] _data = new float[4];
        public float this[int i] { get => _data[i]; set => _data[i] = value; }
    }

    public class LayeredControlTestBase : MonoBehaviour
    {
        private int secret;
        public int Secret => secret;
    }

    /// A component with one member of each kind the accessor path can reach.
    public class LayeredControlTestTarget : LayeredControlTestBase
    {
        public float f;
        public int i;
        public double d;
        public long l;
        public byte by;
        public bool b;
        public string s = "init";
        public TestMode mode;
        public int? nullableInt;
        public Vector2 v2;
        public Vector3 v3;
        public Vector4 v4;
        public Color c;
        public Quaternion q = Quaternion.identity;
        public Material material;
        public Object obj;
        public List<float> list = new List<float> { 0f, 0f, 0f };
        public float[] array = new float[3];
        public Vector3[] vectors = new Vector3[2];
        public List<Vector3> vectorList = new List<Vector3> { Vector3.zero, Vector3.zero };
        public TestStruct st;
        public TestClass cls = new TestClass();
        public TestClass nullCls;
        public TestIndexed indexed = new TestIndexed();
        private float hidden;
        public float Hidden => hidden;

        private float _prop;
        public int PropSets;
        public float Prop { get => _prop; set { _prop = value; PropSets++; } }

        private Vector3 _vprop;
        public int VPropSets;
        public Vector3 VProp { get => _vprop; set { _vprop = value; VPropSets++; } }

        private Color _cprop;
        public int CPropSets;
        public Color CProp { get => _cprop; set { _cprop = value; CPropSets++; } }

        // Like renderer.materials: the getter returns a copy of the array.
        private float[] _arrayProp = new float[3];
        public int ArrayPropSets;
        public float[] ArrayProp { get => (float[])_arrayProp.Clone(); set { _arrayProp = (float[])value.Clone(); ArrayPropSets++; } }
        public float ArrayPropAt(int index) => _arrayProp[index];

        public float ReadOnly => 1f;
    }

    internal static class MC
    {
        public static ControlledAccessor F(string name) => new ControlledAccessor { type = ControlledAccessorType.Field, name = name };
        public static ControlledAccessor P(string name) => new ControlledAccessor { type = ControlledAccessorType.Property, name = name };
        public static ControlledAccessor I(int index) => new ControlledAccessor { type = ControlledAccessorType.Index, index = index };

        public static ControlledAccessor S(string shaderProperty) => new ControlledAccessor { type = ControlledAccessorType.ShaderProperty, name = shaderProperty };
        public static ControlledAccessor B(string blendShape) => new ControlledAccessor { type = ControlledAccessorType.BlendShape, name = blendShape };
        public static ControlledAccessor Tg() => new ControlledAccessor { type = ControlledAccessorType.Toggle };

        public static ControlledOverride O(float opacity, object value) => new ControlledOverride { opacity = opacity, type = ControlledOverrideType.Single, value = ControlValue.From(value) };

        public static ControlledOverride M(float opacity, params ControlledOverride[] items) =>
            new ControlledOverride { opacity = opacity, type = ControlledOverrideType.Mix, items = new List<ControlledOverride>(items) };

        public static List<ControlledOverride> Items(ControlledOverride mix) => mix.items;

        public static ControlledProperty Prop(Component target, object initialValue, params ControlledAccessor[] path) =>
            new ControlledProperty { target = target, initialValue = ControlValue.From(initialValue), accessor = new List<ControlledAccessor>(path) };

        public static ControlledProperty With(this ControlledProperty p, params ControlledOverride[] overrides)
        {
            p.overrides.AddRange(overrides);
            return p;
        }

        public static void Near(float expected, float actual, float eps = 1e-4f, string message = null) => Assert.AreEqual(expected, actual, eps, message);

        public static void Near(Vector2 expected, Vector2 actual, float eps = 1e-4f)
        {
            Assert.That((expected - actual).magnitude, Is.LessThan(eps), $"expected {expected:F5}, got {actual:F5}");
        }

        public static void Near(Vector3 expected, Vector3 actual, float eps = 1e-4f)
        {
            Assert.That((expected - actual).magnitude, Is.LessThan(eps), $"expected {expected:F5}, got {actual:F5}");
        }

        public static void Near(Vector4 expected, Vector4 actual, float eps = 1e-4f)
        {
            Assert.That((expected - actual).magnitude, Is.LessThan(eps), $"expected {expected:F5}, got {actual:F5}");
        }

        public static void Near(Color expected, Color actual, float eps = 1e-4f)
        {
            Assert.That(((Vector4)expected - (Vector4)actual).magnitude, Is.LessThan(eps), $"expected {expected:F5}, got {actual:F5}");
        }

        public static void Near(Quaternion expected, Quaternion actual, float degrees = 0.01f)
        {
            Assert.That(Quaternion.Angle(expected, actual), Is.LessThan(degrees), $"expected {expected.eulerAngles:F3}, got {actual.eulerAngles:F3}");
        }
    }

    /// Creates a fresh target per test and destroys everything afterwards.
    public abstract class LayeredControlFixture
    {
        protected readonly List<Object> ToDestroy = new List<Object>();
        protected GameObject Go;
        protected LayeredControlTestTarget T;

        [SetUp]
        public void BaseSetUp()
        {
            Go = new GameObject(GetType().Name);
            ToDestroy.Add(Go);
            T = Go.AddComponent<LayeredControlTestTarget>();
        }

        [TearDown]
        public void BaseTearDown()
        {
            foreach (var o in ToDestroy) if (o != null) Object.DestroyImmediate(o);
            ToDestroy.Clear();
        }

        protected BasisLayeredControl Control(params ControlledProperty[] properties)
        {
            var control = Go.AddComponent<BasisLayeredControl>();
            control.properties.AddRange(properties);
            return control;
        }
    }
}
