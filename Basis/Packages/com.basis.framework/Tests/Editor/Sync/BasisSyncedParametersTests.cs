using System.Collections.Generic;
using Basis.Scripts.Networking.Sync;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Sync
{
    /// <summary>
    /// Coverage for the Animator-style parameter ids: a name resolves to a stable id once, and the id-based
    /// Set*/Get* overloads drive the same field as the name-based ones without the per-call dictionary lookup.
    /// </summary>
    public class BasisSyncedParametersTests
    {
        [Test]
        public void ParameterId_ResolvesAndDrivesByIdWithoutNameLookup()
        {
            var go = new GameObject("params");
            go.SetActive(false);
            try
            {
                var p = go.AddComponent<BasisSyncedParameters>();
                p.Parameters = new List<BasisSyncedParameter>
                {
                    new BasisSyncedParameter { Name = "Speed", Type = BasisSyncedParameterType.Float },
                    new BasisSyncedParameter { Name = "Aim", Type = BasisSyncedParameterType.Vector3 },
                };
                p.BuildParameterMap();

                int speed = p.GetParameterId("Speed");
                int aim = p.GetParameterId("Aim");
                Assert.AreEqual(0, speed, "first declared parameter -> id 0");
                Assert.AreEqual(1, aim, "second declared parameter -> id 1");
                Assert.AreEqual(-1, p.GetParameterId("Missing"), "unknown name -> -1");
                Assert.IsTrue(p.Has("Speed"));

                // Owner path: LocalSet allocates the local buffer; the id-based reads come straight back.
                p.IsOwnedLocallyOnClient = true;
                p.SetFloat(speed, 4.25f);
                p.SetVector3(aim, new Vector3(1f, 2f, 3f));

                Assert.AreEqual(4.25f, p.GetFloat(speed), 1e-4f, "float by id round-trips");
                Assert.AreEqual(new Vector3(1f, 2f, 3f), p.GetVector3(aim), "vector3 by id round-trips");

                // Id-based and name-based resolve the same field.
                Assert.AreEqual(p.GetFloat("Speed"), p.GetFloat(speed), 1e-4f, "id and name agree");

                // Out-of-range id is a safe no-op / default.
                Assert.DoesNotThrow(() => p.SetFloat(99, 1f));
                Assert.AreEqual(0f, p.GetFloat(99), "out-of-range id returns default");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WritingTheSameValue_IsNoChange()
        {
            var go = new GameObject("params");
            go.SetActive(false);
            try
            {
                var p = go.AddComponent<BasisSyncedParameters>();
                p.Parameters = new List<BasisSyncedParameter>
                {
                    new BasisSyncedParameter { Name = "Speed", Type = BasisSyncedParameterType.Float },
                    new BasisSyncedParameter { Name = "Aim", Type = BasisSyncedParameterType.Vector3 },
                    new BasisSyncedParameter { Name = "Turn", Type = BasisSyncedParameterType.Rotation },
                    new BasisSyncedParameter { Name = "Lit", Type = BasisSyncedParameterType.Bool },
                };
                p.BuildParameterMap();
                p.IsOwnedLocallyOnClient = true;
                void Write(float speed, float z, float turn, bool lit)
                {
                    p.SetFloat("Speed", speed);
                    p.SetVector3("Aim", new Vector3(1f, 2f, z));
                    p.SetRotation("Turn", new Quaternion(turn, 0f, 0f, 1f));
                    p.SetBool("Lit", lit);
                }
                Write(1f, 3f, 0f, true);
                int version = p.LocalVersion;
                Write(1f, 3f, 0f, true);
                Assert.AreEqual(version, p.LocalVersion);
                Write(2f, 3f, 0f, true);
                Assert.AreEqual(++version, p.LocalVersion);
                Write(2f, 4f, 0f, true);
                Assert.AreEqual(++version, p.LocalVersion);
                Write(2f, 4f, 0.1f, true);
                Assert.AreEqual(++version, p.LocalVersion);
                Write(2f, 4f, 0.1f, false);
                Assert.AreEqual(++version, p.LocalVersion);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NewOwner_GoesOnFromTheReceivedValues_AndKeepsItsOwnWrites()
        {
            BasisSyncSchema s = BasisSyncTestSupport.Schema(BasisSyncFieldType.Float, BasisSyncFieldType.Float, BasisSyncFieldType.Int);
            BasisSyncValues local = BasisSyncTestSupport.Values(s), untouched = BasisSyncTestSupport.Values(s), received = BasisSyncTestSupport.Values(s);
            received.Cont[0] = 5f; received.Cont[1] = 6f; received.Disc[0] = 7;
            local.Cont[1] = 9f;

            BasisSyncedObject.AdoptReceived(local, untouched, received);

            Assert.AreEqual(5f, local.Cont[0]);
            Assert.AreEqual(9f, local.Cont[1]);
            Assert.AreEqual(7, local.Disc[0]);
            Assert.DoesNotThrow(() => BasisSyncedObject.AdoptReceived(local, untouched, null));
        }

        [Test]
        public void NewRecipient_IsOnlyOneWhoWasNotThereBefore()
        {
            Assert.IsTrue(BasisSyncedObject.HasNewRecipient(null, new ushort[] { 3 }, 1));
            Assert.IsTrue(BasisSyncedObject.HasNewRecipient(new ushort[] { 3 }, new ushort[] { 4, 3 }, 2));
            Assert.IsFalse(BasisSyncedObject.HasNewRecipient(new ushort[] { 3, 4 }, new ushort[] { 4, 9 }, 1));
            Assert.IsFalse(BasisSyncedObject.HasNewRecipient(null, new ushort[] { 9 }, 0));
        }
    }
}
