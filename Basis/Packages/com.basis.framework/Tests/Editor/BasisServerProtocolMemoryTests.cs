using Basis.Scripts.Networking;
using NUnit.Framework;
using System.Collections.Generic;

namespace Basis.Tests
{
    public class BasisServerProtocolMemoryTests
    {
        [Test]
        public void RememberedServersTooOldToJoinAreDroppedOnReading()
        {
            Dictionary<string, ushort> entries = BasisServerProtocolMemory.Parse("a.invalid:4296=55\nb.invalid:4296=57\nc.invalid:4296=58\n");
            Assert.AreEqual(1, entries.Count);
            Assert.AreEqual(58, entries["c.invalid:4296"]);
        }
    }
}
