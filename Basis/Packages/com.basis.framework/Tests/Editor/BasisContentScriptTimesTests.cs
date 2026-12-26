using System.Collections.Generic;
using Basis.Scripts.Drivers;
using NUnit.Framework;

namespace Basis.Tests.Rendering
{
    public class BasisContentScriptTimesTests
    {
        private static void Frame(BasisContentScriptTimes times, params (BasisContentScriptKind Kind, string Name, double Ms)[] contents)
        {
            times.BeginFrame();
            foreach ((BasisContentScriptKind kind, string name, double ms) in contents)
            {
                times.Add(kind, name, ms);
            }
            times.EndFrame(0.15f);
        }

        private static List<BasisContentScriptTimes.Entry> Listed(BasisContentScriptTimes times, bool all)
        {
            List<BasisContentScriptTimes.Entry> entries = new List<BasisContentScriptTimes.Entry>();
            times.Costliest(all, entries);
            return entries;
        }

        [Test]
        public void Copies_CountTogether_AndTheCostliestComesFirst()
        {
            BasisContentScriptTimes times = new BasisContentScriptTimes();
            for (int i = 0; i < 200; i++)
            {
                Frame(times, (BasisContentScriptKind.Prop, "Lamp", 0.5), (BasisContentScriptKind.World, "Temple", 4), (BasisContentScriptKind.Prop, "Lamp", 0.75), (BasisContentScriptKind.Avatar, "Lamp", 0.01));
            }
            List<BasisContentScriptTimes.Entry> entries = Listed(times, false);
            Assert.AreEqual(2, entries.Count);
            Assert.AreEqual("Temple", entries[0].Name);
            Assert.AreEqual(4f, entries[0].SmoothedMs, 0.001f);
            Assert.AreEqual("Lamp", entries[1].Name);
            Assert.AreEqual(2, entries[1].Copies);
            Assert.AreEqual(1.25f, entries[1].SmoothedMs, 0.001f);
            Assert.AreEqual(3, Listed(times, true).Count);
        }

        [Test]
        public void ContentThatLeft_IsForgotten_AndAnIdleOneDecays()
        {
            BasisContentScriptTimes times = new BasisContentScriptTimes();
            Frame(times, (BasisContentScriptKind.World, "Temple", 10), (BasisContentScriptKind.Prop, "Lamp", 10));
            Frame(times, (BasisContentScriptKind.World, "Temple", 0));
            List<BasisContentScriptTimes.Entry> entries = Listed(times, true);
            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual("Temple", entries[0].Name);
            Assert.AreEqual(10f * 0.15f * 0.85f, entries[0].SmoothedMs, 0.0001f);
            Frame(times);
            Assert.AreEqual(0, times.Count);
        }

        [Test]
        public void ShortView_IsLimited()
        {
            BasisContentScriptTimes times = new BasisContentScriptTimes();
            times.BeginFrame();
            for (int i = 0; i < 9; i++)
            {
                times.Add(BasisContentScriptKind.Prop, "Prop " + i, 5 + i);
            }
            times.EndFrame(0.15f);
            List<BasisContentScriptTimes.Entry> entries = Listed(times, false);
            Assert.AreEqual(BasisContentScriptTimes.ShortCount, entries.Count);
            Assert.AreEqual("Prop 8", entries[0].Name);
        }
    }
}
