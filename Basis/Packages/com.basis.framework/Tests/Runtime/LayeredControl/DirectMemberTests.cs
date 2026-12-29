using System;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Scripts.LayeredControl.Tests
{
    /// The members of LayeredControlReflection.DirectMembers: found for Transform and the types derived from it, and each one
    /// reads and writes the member it is named after (a copy and paste mistake in the table would write another one).
    public class DirectMemberTests : LayeredControlFixture
    {
        private static readonly string[] Names = { "position", "localPosition", "rotation", "localRotation", "localScale" };

        private static readonly Vector3 V = new Vector3(2f, 3f, 4f);
        private static readonly Quaternion Q = Quaternion.Euler(10f, 20f, 30f);

        /// A child of a moved, rotated and scaled parent, so that local and world values differ.
        private Transform Child(bool rect)
        {
            Go.transform.SetPositionAndRotation(new Vector3(5f, 6f, 7f), Quaternion.Euler(0f, 90f, 0f));
            Go.transform.localScale = new Vector3(2f, 2f, 2f);
            var child = rect ? new GameObject("Child", typeof(RectTransform)) : new GameObject("Child");
            child.transform.SetParent(Go.transform, false);
            return child.transform;
        }

        private static LayeredControlReflection.IMemberAccess AccessOf(Transform t, string name)
        {
            return LayeredControlReflection.AccessFor(t.GetType(), LayeredControlReflection.FindProperty(t.GetType(), name));
        }

        private static void AssertClose(object expected, object actual)
        {
            if (expected is Quaternion q) Assert.Less(Quaternion.Angle(q, (Quaternion)actual), 0.1f, $"expected {expected}, was {actual}");
            else Assert.Less(Vector3.Distance((Vector3)expected, (Vector3)actual), 1e-3f, $"expected {expected}, was {actual}");
        }

        [Test]
        public void TheTableIsUsed([ValueSource(nameof(Names))] string name, [Values] bool rect)
        {
            Assert.AreSame(LayeredControlReflection.DirectMembers[(typeof(Transform), name)], AccessOf(Child(rect), name));
        }

        [Test]
        public void EveryMemberOfTheTable_IsTested()
        {
            Assert.AreEqual(Names.Length, LayeredControlReflection.DirectMembers.Count);
        }

        [Test]
        public void WritesAndReadsTheMemberItIsNamedAfter([ValueSource(nameof(Names))] string name, [Values] bool rect)
        {
            var property = typeof(Transform).GetProperty(name);
            var isRotation = property.PropertyType == typeof(Quaternion);
            var written = Child(rect);
            var expected = Child(rect);
            var access = AccessOf(written, name);

            access.SetValue(written, isRotation ? LayeredValue.Of(Q) : LayeredValue.Of(V));
            property.SetValue(expected, isRotation ? (object)Q : V);

            AssertClose(property.GetValue(expected), access.Get(written));
            foreach (var other in Names)
            {
                var p = typeof(Transform).GetProperty(other);
                AssertClose(p.GetValue(expected), p.GetValue(written));
            }
        }

        [Test]
        public void AnotherValueType_IsRefused_LikeTheOtherMembers()
        {
            var t = Child(false);
            Assert.Catch<Exception>(() => AccessOf(t, "localScale").SetValue(t, LayeredValue.Of("text")));
            Assert.AreEqual(Vector3.one, t.localScale);
        }

        [Test]
        public void ALayer_DrivesTheTransform_AndGivesTheBaseValueBack()
        {
            var t = Child(false);
            var layered = BasisLayeredControl.GetOrCreate(T);
            var layer = layered.Register(t, new[] { new ControlledAccessor { type = ControlledAccessorType.Property, name = "localRotation" } });
            layer.SetValue(LayeredValue.Of(Q), 1f);
            BasisLayeredControl.SimulateAll();
            AssertClose(Q, t.localRotation);

            layer.SetValue(LayeredValue.Of(Q), 0f);
            BasisLayeredControl.SimulateAll();
            AssertClose(Quaternion.identity, t.localRotation);
        }
    }
}
