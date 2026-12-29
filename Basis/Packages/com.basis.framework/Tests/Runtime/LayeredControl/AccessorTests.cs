using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static Basis.Scripts.LayeredControl.Tests.MC;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// ControlledProperty.Apply(): writing initialValue at the end of the accessor path.
    public class AccessorTests : LayeredControlFixture
    {
        private static void ExpectFailure(string pattern)
        {
            // BasisDebug.LogWarning emits at LogType.Log (the warning colour is in the message).
            LogAssert.Expect(LogType.Log, new Regex(@"\[BasisLayeredControl\] Apply failed.*" + pattern));
        }

        [Test] public void Field_Float() { Assert.IsTrue(Prop(T, 3f, F("f")).TryApply()); Near(3f, T.f); }
        [Test] public void Field_Int() { Assert.IsTrue(Prop(T, 7, F("i")).TryApply()); Assert.AreEqual(7, T.i); }
        [Test] public void Field_Bool() { Assert.IsTrue(Prop(T, true, F("b")).TryApply()); Assert.IsTrue(T.b); }
        [Test] public void Field_String() { Assert.IsTrue(Prop(T, "hello", F("s")).TryApply()); Assert.AreEqual("hello", T.s); }
        [Test] public void Field_StringToNull() { Assert.IsTrue(Prop(T, null, F("s")).TryApply()); Assert.IsNull(T.s); }
        [Test] public void Field_Vector3() { Assert.IsTrue(Prop(T, new Vector3(1, 2, 3), F("v3")).TryApply()); Assert.AreEqual(new Vector3(1, 2, 3), T.v3); }
        [Test] public void Field_Color() { Assert.IsTrue(Prop(T, Color.magenta, F("c")).TryApply()); Assert.AreEqual(Color.magenta, T.c); }

        [Test]
        public void Field_Quaternion()
        {
            var rotation = Quaternion.Euler(10, 20, 30);
            Assert.IsTrue(Prop(T, rotation, F("q")).TryApply());
            Assert.AreEqual(rotation, T.q);
        }

        [Test]
        public void Field_UnityObjectReference()
        {
            var other = new GameObject("Other");
            ToDestroy.Add(other);
            Assert.IsTrue(Prop(T, other, F("obj")).TryApply());
            Assert.AreSame(other, T.obj);
        }

        [Test]
        public void Field_PrivateOnBaseClass()
        {
            Assert.IsTrue(Prop(T, 42, F("secret")).TryApply());
            Assert.AreEqual(42, T.Secret);
        }

        [Test]
        public void Field_PrivateOnOwnClass()
        {
            Assert.IsTrue(Prop(T, 1.5f, F("hidden")).TryApply());
            Near(1.5f, T.Hidden);
        }

        [Test]
        public void Field_Nullable()
        {
            Assert.IsTrue(Prop(T, 5, F("nullableInt")).TryApply());
            Assert.AreEqual(5, T.nullableInt);
            Assert.IsTrue(Prop(T, null, F("nullableInt")).TryApply());
            Assert.IsNull(T.nullableInt);
        }

        [Test]
        public void Property_SetterRunsOnce()
        {
            Assert.IsTrue(Prop(T, 2f, P("Prop")).TryApply());
            Near(2f, T.Prop);
            Assert.AreEqual(1, T.PropSets);
        }

        [Test]
        public void Property_StructComponent_WritesBackOnce()
        {
            T.VProp = new Vector3(1, 1, 1);
            T.VPropSets = 0;
            Assert.IsTrue(Prop(T, 5f, P("VProp"), F("y")).TryApply());
            Assert.AreEqual(new Vector3(1, 5, 1), T.VProp);
            Assert.AreEqual(1, T.VPropSets);
        }

        [Test]
        public void Field_StructInStruct_WritesBack()
        {
            Assert.IsTrue(Prop(T, 4f, F("st"), F("inner"), F("y")).TryApply());
            Near(4f, T.st.inner.y);
            Assert.IsTrue(Prop(T, 6f, F("st"), F("v"), F("z")).TryApply());
            Near(6f, T.st.v.z);
        }

        [Test]
        public void Field_StructInsideClass()
        {
            Assert.IsTrue(Prop(T, 8f, F("cls"), F("st"), F("x")).TryApply());
            Near(8f, T.cls.st.x);
        }

        [Test]
        public void Field_ClassMember()
        {
            Assert.IsTrue(Prop(T, 9f, F("cls"), F("z")).TryApply());
            Near(9f, T.cls.z);
        }

        [Test]
        public void Index_List()
        {
            Assert.IsTrue(Prop(T, 3f, F("list"), I(2)).TryApply());
            Assert.AreEqual(new List<float> { 0, 0, 3 }, T.list);
        }

        [Test]
        public void Index_ListInsideClass()
        {
            Assert.IsTrue(Prop(T, 3f, F("cls"), F("values"), I(1)).TryApply());
            Near(3f, T.cls.values[1]);
        }

        [Test]
        public void Index_Array()
        {
            Assert.IsTrue(Prop(T, 5f, F("array"), I(0)).TryApply());
            Near(5f, T.array[0]);
        }

        [Test]
        public void Index_ArrayOfStructs_FieldOfElement()
        {
            Assert.IsTrue(Prop(T, 7f, F("vectors"), I(1), F("x")).TryApply());
            Near(7f, T.vectors[1].x);
            Near(0f, T.vectors[0].x);
        }

        [Test]
        public void Index_ListOfStructs_FieldOfElement()
        {
            Assert.IsTrue(Prop(T, 7f, F("vectorList"), I(1), F("y")).TryApply());
            Near(7f, T.vectorList[1].y);
        }

        [Test]
        public void Index_CustomIndexer()
        {
            Assert.IsTrue(Prop(T, 2.5f, F("indexed"), I(3)).TryApply());
            Near(2.5f, T.indexed[3]);
        }

        [Test]
        public void Index_ArrayReturnedByPropertyGetter_IsWrittenBack()
        {
            Assert.IsTrue(Prop(T, 6f, P("ArrayProp"), I(1)).TryApply());
            Near(6f, T.ArrayPropAt(1));
            Assert.AreEqual(1, T.ArrayPropSets);
        }

        [Test] public void Coerce_DoubleToFloat() { Assert.IsTrue(Prop(T, 2.5, F("f")).TryApply()); Near(2.5f, T.f); }
        [Test] public void Coerce_IntToFloat() { Assert.IsTrue(Prop(T, 3, F("f")).TryApply()); Near(3f, T.f); }
        [Test] public void Coerce_FloatToInt() { Assert.IsTrue(Prop(T, 3f, F("i")).TryApply()); Assert.AreEqual(3, T.i); }
        [Test] public void Coerce_IntToDouble() { Assert.IsTrue(Prop(T, 3, F("d")).TryApply()); Assert.AreEqual(3.0, T.d); }
        [Test] public void Coerce_IntToLong() { Assert.IsTrue(Prop(T, 3, F("l")).TryApply()); Assert.AreEqual(3L, T.l); }
        [Test] public void Coerce_IntToByte() { Assert.IsTrue(Prop(T, 200, F("by")).TryApply()); Assert.AreEqual((byte)200, T.by); }
        [Test] public void Coerce_StringToEnum() { Assert.IsTrue(Prop(T, "C", F("mode")).TryApply()); Assert.AreEqual(TestMode.C, T.mode); }
        [Test] public void Coerce_IntToEnum() { Assert.IsTrue(Prop(T, 1, F("mode")).TryApply()); Assert.AreEqual(TestMode.B, T.mode); }

        [Test]
        public void Fails_ReadOnlyProperty()
        {
            ExpectFailure("read-only");
            Assert.IsFalse(Prop(T, 5f, P("ReadOnly")).TryApply());
        }

        [Test]
        public void Fails_MissingField()
        {
            ExpectFailure("nope");
            Assert.IsFalse(Prop(T, 5f, F("nope")).TryApply());
        }

        [Test]
        public void Fails_MissingProperty()
        {
            ExpectFailure("Nope");
            Assert.IsFalse(Prop(T, 5f, P("Nope")).TryApply());
        }

        [Test]
        public void Fails_FieldAccessorOnProperty()
        {
            ExpectFailure("Prop");
            Assert.IsFalse(Prop(T, 5f, F("Prop")).TryApply());
        }

        [Test]
        public void Fails_IndexOutOfRange()
        {
            ExpectFailure("");
            Assert.IsFalse(Prop(T, 5f, F("list"), I(10)).TryApply());
            Assert.AreEqual(3, T.list.Count);
        }

        [Test]
        public void Fails_NegativeIndex()
        {
            ExpectFailure("");
            Assert.IsFalse(Prop(T, 5f, F("array"), I(-1)).TryApply());
        }

        [Test]
        public void Fails_NullInPath()
        {
            ExpectFailure("null reached");
            Assert.IsFalse(Prop(T, 5f, F("nullCls"), F("z")).TryApply());
        }

        [Test]
        public void Fails_NullTarget()
        {
            ExpectFailure("target is null");
            Assert.IsFalse(Prop(null, 5f, F("f")).TryApply());
        }

        [Test]
        public void Fails_EmptyPath()
        {
            ExpectFailure("accessor is empty");
            Assert.IsFalse(Prop(T, 5f).TryApply());
        }

        [Test]
        public void Fails_NullIntoValueType()
        {
            ExpectFailure("cannot assign null");
            Assert.IsFalse(Prop(T, null, F("f")).TryApply());
        }

        [Test]
        public void Fails_WrongType()
        {
            ExpectFailure("cannot assign");
            Assert.IsFalse(Prop(T, new Vector3(1, 2, 3), F("f")).TryApply());
            Near(0f, T.f);
        }

        [Test]
        public void Fails_UnknownEnumName()
        {
            ExpectFailure("");
            Assert.IsFalse(Prop(T, "Z", F("mode")).TryApply());
        }

        [Test]
        public void Unity_TransformLocalPositionAxis()
        {
            Go.transform.localPosition = new Vector3(1, 2, 3);
            Assert.IsTrue(Prop(Go.transform, 9f, P("localPosition"), F("y")).TryApply());
            Assert.AreEqual(new Vector3(1, 9, 3), Go.transform.localPosition);
        }

        [Test]
        public void Unity_TransformLocalRotation()
        {
            var rotation = Quaternion.Euler(0, 90, 0);
            Assert.IsTrue(Prop(Go.transform, rotation, P("localRotation")).TryApply());
            Near(rotation, Go.transform.localRotation);
        }

        [Test]
        public void Unity_TransformLocalScale()
        {
            Assert.IsTrue(Prop(Go.transform, new Vector3(2, 2, 2), P("localScale")).TryApply());
            Assert.AreEqual(new Vector3(2, 2, 2), Go.transform.localScale);
        }

        [Test]
        public void Unity_BehaviourEnabled()
        {
            Assert.IsTrue(Prop(T, false, P("enabled")).TryApply());
            Assert.IsFalse(T.enabled);
        }

        [Test]
        public void Unity_LightColorAndIntensity()
        {
            var light = Go.AddComponent<Light>();
            Assert.IsTrue(Prop(light, Color.red, P("color")).TryApply());
            Assert.IsTrue(Prop(light, 3f, P("intensity")).TryApply());
            Assert.AreEqual(Color.red, light.color);
            Near(3f, light.intensity);
        }

        [Test]
        public void ApplyTwice_WritesTwice()
        {
            var p = Prop(T, 2f, P("Prop"));
            Assert.IsTrue(p.TryApply());
            Assert.IsTrue(p.TryApply());
            Assert.AreEqual(2, T.PropSets);
        }
    }
}
