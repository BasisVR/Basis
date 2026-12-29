using NUnit.Framework;
using UnityEngine;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// ControlValue.EqualsBoxed must agree with Equals(Get(), other), without boxing the stored value.
    public class ControlValueEqualityTests
    {
        private static void Agrees(object stored, object other)
        {
            var value = ControlValue.From(stored);
            Assert.AreEqual(Equals(value.Get(), other), value.EqualsBoxed(other), $"{stored ?? "null"} vs {other ?? "null"}");
        }

        [Test]
        public void SameAndDifferentValues_AgreeWithBoxedEquals()
        {
            object[] samples =
            {
                null, 1f, 2f, float.NaN, 1.0, 2.0, 1, 2, true, false, "a", "b", Vector2.one, Vector2.zero, Vector3.one, Vector3.zero,
                new Vector4(1, 2, 3, 4), Vector4.zero, Color.red, Color.blue, Quaternion.identity, Quaternion.Euler(10, 0, 0)
            };
            foreach (var stored in samples)
            {
                foreach (var other in samples) Agrees(stored, other);
            }
        }

        [Test]
        public void DifferentTypes_AreNotEqual()
        {
            Assert.IsFalse(ControlValue.From(1f).EqualsBoxed(1));
            Assert.IsFalse(ControlValue.From(1).EqualsBoxed(1f));
            Assert.IsFalse(ControlValue.From(1.0).EqualsBoxed(1f));
        }

        [Test]
        public void NaN_EqualsNaN_LikeBoxedEquals()
        {
            Assert.IsTrue(ControlValue.From(float.NaN).EqualsBoxed(float.NaN));
        }

        [Test]
        public void UnityObjects_CompareByReference_AndDestroyedIsNull()
        {
            var go = new GameObject("X");
            var value = ControlValue.From(go);
            Assert.IsTrue(value.EqualsBoxed(go));
            Assert.IsFalse(value.EqualsBoxed(null));
            Object.DestroyImmediate(go);
            Assert.IsTrue(value.EqualsBoxed(null), "a destroyed object reads as null, like Get()");
        }

        [Test]
        public void NullValue_EqualsOnlyNull()
        {
            var value = ControlValue.From(null);
            Assert.IsTrue(value.EqualsBoxed(null));
            Assert.IsFalse(value.EqualsBoxed(1f));
        }
    }
}
