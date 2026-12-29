using System.Net;
using Basis.Network.Core;
using Xunit;

namespace BasisServerTests;

public class ReceiveObjectReuseTests
{
    [Fact]
    public void RecyclingAReaderTwice_LeavesTheNextMessageAlone()
    {
        LiteNetLib.NetManager manager = new LiteNetLib.NetManager(new LiteNetLib.EventBasedNetListener());
        LiteNetLib.NetEvent pooled = new LiteNetLib.NetEvent(manager);
        pooled.DataReader.SetSource(new LiteNetLib.NetPacket(8), 0);
        NetPacketReader first = new NetPacketReader(pooled.DataReader);
        first.Recycle(true);
        Assert.True(pooled.DataReader.IsNull);

        pooled.DataReader.SetSource(new LiteNetLib.NetPacket(8), 0);
        NetPacketReader next = new NetPacketReader(pooled.DataReader);
        first.Recycle(true);
        Assert.False(pooled.DataReader.IsNull);
        Assert.Equal(8, next.AvailableBytes);
        next.Recycle(true);
        Assert.True(pooled.DataReader.IsNull);
    }

    [Fact]
    public void APeerIsHandedOutAsOneObject()
    {
        LiteNetLib.NetManager manager = new LiteNetLib.NetManager(new LiteNetLib.EventBasedNetListener());
        LiteNetLib.NetPeer peer = new LiteNetLib.NetPeer(manager, new IPEndPoint(IPAddress.Loopback, 9), 3);
        EventBasedNetListener listener = new EventBasedNetListener();
        List<NetPeer> seen = new List<NetPeer>();
        listener.PeerConnectedEvent += seen.Add;
        listener.PeerDisconnectedEvent += (disconnected, info) => seen.Add(disconnected);
        LiteNetLib.INetEventListener events = listener;
        LiteNetLib.NetEvent pooled = new LiteNetLib.NetEvent(manager);
        events.OnPeerConnected(peer);
        events.OnPeerDisconnected(peer, new LiteNetLib.DisconnectInfo { AdditionalData = pooled.DataReader });
        Assert.Equal(2, seen.Count);
        Assert.Same(seen[0], seen[1]);
        Assert.Equal(3, seen[0].Id);
        Assert.Equal(seen[0], new LNLNetPeer(peer));
    }

    [Fact]
    public void AReceivedMessageCostsOneSmallObject()
    {
        LiteNetLib.NetManager manager = new LiteNetLib.NetManager(new LiteNetLib.EventBasedNetListener());
        LiteNetLib.NetPeer peer = new LiteNetLib.NetPeer(manager, new IPEndPoint(IPAddress.Loopback, 9), 3);
        EventBasedNetListener listener = new EventBasedNetListener();
        listener.NetworkReceiveEvent += static (sender, reader, channel, method) => { };
        LiteNetLib.INetEventListener events = listener;
        LiteNetLib.NetEvent pooled = new LiteNetLib.NetEvent(manager);
        pooled.DataReader.SetSource(new LiteNetLib.NetPacket(8), 0);
        events.OnNetworkReceive(peer, pooled.DataReader, 0, LiteNetLib.DeliveryMethod.Unreliable);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            events.OnNetworkReceive(peer, pooled.DataReader, 0, LiteNetLib.DeliveryMethod.Unreliable);
        }
        long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000;
        Assert.True(each <= 72, $"{each} bytes for each message");
    }
}
