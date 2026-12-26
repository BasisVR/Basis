using System.Collections.Generic;
using Basis.Scripts.Networking;
using NUnit.Framework;

public class BasisP2PUndeliveredTests
{
    private static List<byte> Relayed(BasisP2PUndelivered undelivered)
    {
        List<byte> relayed = new List<byte>();
        undelivered.Relay((data, length) => relayed.Add(data[length - 1]));
        return relayed;
    }

    [Test]
    public void WhatMayNotHaveBeenHandedOverIsRelayedInTheOrderSent()
    {
        BasisP2PUndelivered undelivered = new BasisP2PUndelivered();
        List<BasisP2PUndelivered.Entry> sent = new List<BasisP2PUndelivered.Entry>();
        for (byte i = 0; i < 6; i++)
        {
            sent.Add(undelivered.Add(new byte[] { 9, i }, 2));
        }
        BasisP2PUndelivered.Delivered(sent[0]);
        BasisP2PUndelivered.Delivered(sent[3]);
        BasisP2PUndelivered.Delivered(sent[5]);
        Assert.That(undelivered.Count, Is.EqualTo(5), "3 and 5 are held back on the other side until 1, 2 and 4 come");

        BasisP2PUndelivered.Delivered(sent[1]);
        Assert.That(Relayed(undelivered), Is.EqualTo(new byte[] { 2, 3, 4, 5 }));
        Assert.That(undelivered.Count, Is.Zero);
        Assert.That(undelivered.Bytes, Is.Zero);
    }

    [Test]
    public void WhatWaitsBehindAMessageWithoutACopyIsKept()
    {
        BasisP2PUndelivered undelivered = new BasisP2PUndelivered(100);
        BasisP2PUndelivered.Entry withoutCopy = undelivered.Add(null, 500);
        BasisP2PUndelivered.Delivered(undelivered.Add(new byte[60], 60));
        BasisP2PUndelivered.Entry pastTheLimit = undelivered.Add(new byte[60], 60);
        byte[] last = new byte[40];
        last[39] = 3;
        BasisP2PUndelivered.Delivered(undelivered.Add(last, 40));
        Assert.That(undelivered.Count, Is.EqualTo(4));
        Assert.That(undelivered.Bytes, Is.EqualTo(100));
        BasisP2PUndelivered.Delivered(withoutCopy);
        Assert.That(undelivered.Count, Is.EqualTo(2));
        Assert.That(Relayed(undelivered), Is.EqualTo(new byte[] { 3 }));
        BasisP2PUndelivered.Delivered(pastTheLimit);
        Assert.That(undelivered.Count, Is.Zero);
    }

    [Test]
    public void AReportAfterTheRelayOrTwiceChangesNothing()
    {
        BasisP2PUndelivered undelivered = new BasisP2PUndelivered();
        BasisP2PUndelivered.Entry first = undelivered.Add(new byte[] { 1 }, 1);
        Relayed(undelivered);
        undelivered.Add(new byte[] { 2 }, 1);
        BasisP2PUndelivered.Delivered(first);
        BasisP2PUndelivered.Delivered(first);
        BasisP2PUndelivered.Delivered(null);
        Assert.That(Relayed(undelivered), Is.EqualTo(new byte[] { 2 }));
    }

    [Test]
    public void TheCopiesAreBounded()
    {
        BasisP2PUndelivered undelivered = new BasisP2PUndelivered(100);
        BasisP2PUndelivered.Entry first = undelivered.Add(new byte[60], 60);
        undelivered.Add(new byte[60], 60);
        Assert.That(undelivered.Count, Is.EqualTo(2));
        Assert.That(undelivered.Bytes, Is.EqualTo(60));
        BasisP2PUndelivered.Delivered(first);
        undelivered.Add(new byte[60], 60);
        Assert.That(Relayed(undelivered), Has.Count.EqualTo(1));
        undelivered.Add(new byte[60], 60);
        undelivered.Clear();
        Assert.That(undelivered.Bytes, Is.Zero);
        Assert.That(Relayed(undelivered), Is.Empty);
    }

    [Test]
    public void TheCallersBufferCanBeReused()
    {
        BasisP2PUndelivered undelivered = new BasisP2PUndelivered();
        byte[] buffer = { 5 };
        undelivered.Add(buffer, 1);
        buffer[0] = 6;
        undelivered.Add(buffer, 1);
        Assert.That(Relayed(undelivered), Is.EqualTo(new byte[] { 5, 6 }));
    }
}
