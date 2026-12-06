using HVR.Freehand.Internal;
using NUnit.Framework;

namespace HVR.Freehand.Tests
{
    // FreehandPeers: who gets our menu (the players that said they want it, until they leave).
    public class PeersTests
    {
        [Test]
        public void Nobody_HasAnswered_NobodyGetsTheMenu()
        {
            FreehandPeers peers = new FreehandPeers();
            Assert.IsFalse(peers.AnyoneListening);
            Assert.AreEqual(0, peers.Listeners().Length);
        }

        [Test]
        public void OnlyThePlayersThatSaidYes_GetTheMenu_UntilTheyChangeOrLeave()
        {
            FreehandPeers peers = new FreehandPeers();
            Assert.IsTrue(peers.Heard(3, 1), "a new listener: the menu is sent again at once");
            Assert.IsFalse(peers.Heard(5, 0));
            Assert.IsTrue(peers.Heard(7, 1));
            CollectionAssert.AreEquivalent(new ushort[] { 3, 7 }, peers.Listeners());
            Assert.IsFalse(peers.Heard(3, 1), "the same answer again is not news");
            peers.Heard(7, 0);
            CollectionAssert.AreEquivalent(new ushort[] { 3 }, peers.Listeners());
            Assert.IsTrue(peers.Heard(5, 1));
            peers.Forget(3);
            CollectionAssert.AreEquivalent(new ushort[] { 5 }, peers.Listeners());
            peers.Clear();
            Assert.IsFalse(peers.AnyoneListening);
        }

        [Test]
        public void Listeners_IsTheSameArray_UntilTheAnswersChange()
        {
            FreehandPeers peers = new FreehandPeers();
            peers.Heard(1, 1);
            ushort[] a = peers.Listeners();
            peers.Heard(1, 1);
            Assert.AreSame(a, peers.Listeners());
            peers.Heard(2, 1);
            Assert.AreNotSame(a, peers.Listeners());
        }

        [Test]
        public void ManyPlayers_AreAllKept()
        {
            FreehandPeers peers = new FreehandPeers();
            for (int id = 1; id <= 100; id++) peers.Heard(id, id % 2);
            Assert.AreEqual(50, peers.Listeners().Length);
        }
    }
}
